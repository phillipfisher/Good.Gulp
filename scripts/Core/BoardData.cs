using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;

namespace GoodGulp.Core;

/// <param name="BodyRadius">Half the width, used between toys; FitRadius decides what the opening accepts.</param>
/// <param name="SupportReach">How far off-center another toy can stand on this one, as a fraction of BodyRadius. Low for round tops.</param>
public sealed record ToyType(string Id, string Scene, float FitRadius, int Weight, float BodyRadius, float Height,
    float SupportReach);

/// <param name="Elevation">Height of the toy's base above the floor; above 0 only inside a stack.</param>
/// <param name="Layer">Position within its stack, counted from the floor.</param>
public sealed record ToyPlacement(string Id, ToyType Type, Vector2 Position, float Elevation = 0, int Layer = 0);

/// <summary>Parsed, validated board file. Vector2 is (world X, world Z) throughout Core.</summary>
public sealed class BoardData
{
    public required float Width { get; init; }
    public required float Depth { get; init; }
    public required Vector2 Start { get; init; }
    public required float InitialRadius { get; init; }
    public required float MaxRadius { get; init; }
    public required float GrowthPerWeight { get; init; }
    public required float CameraTilt { get; init; }
    public required IReadOnlyDictionary<string, string> Palette { get; init; }
    public required IReadOnlyList<ToyPlacement> Toys { get; init; }

    // Read by hand rather than by reflection, so trimmed/AOT mobile builds need no serializer metadata.
    public static BoardData Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.GetProperty("schemaVersion").GetInt32() != 1)
            throw new FormatException("Unsupported board schemaVersion");

        var palette = new Dictionary<string, string>();
        foreach (var color in root.GetProperty("palette").EnumerateObject())
            palette[color.Name] = color.Value.GetString()!;

        var types = new Dictionary<string, ToyType>();
        foreach (var t in root.GetProperty("catalog").EnumerateArray())
        {
            var type = new ToyType(t.GetProperty("id").GetString()!, t.GetProperty("scene").GetString()!,
                Float(t, "fitRadius"), t.GetProperty("weight").GetInt32(),
                t.GetProperty("dimensions")[0].GetSingle() / 2, t.GetProperty("dimensions")[1].GetSingle(),
                t.TryGetProperty("supportReach", out var reach) ? reach.GetSingle() : 0.65f);
            if (!types.TryAdd(type.Id, type))
                throw new FormatException($"Duplicate toy type '{type.Id}'");
        }

        ToyType FindType(JsonElement name) => types.TryGetValue(name.GetString()!, out var type)
            ? type
            : throw new FormatException($"Unknown toy type '{name}'");

        var toys = new List<ToyPlacement>();
        foreach (var o in root.GetProperty("objects").EnumerateArray())
        {
            var id = o.GetProperty("id").GetString()!;
            if (!o.TryGetProperty("stack", out var stack))
            {
                toys.Add(new ToyPlacement(id, FindType(o.GetProperty("type")), Point(o)));
                continue;
            }

            // A stack lists its toys from the floor up.
            var elevation = 0f;
            var layer = 0;
            foreach (var item in stack.EnumerateArray())
            {
                var type = FindType(item);
                toys.Add(new ToyPlacement($"{id}/{toys.Count}", type, Point(o), elevation, layer++));
                elevation += type.Height;
            }
        }

        var board = root.GetProperty("board");
        var data = new BoardData
        {
            Width = Float(board, "width"),
            Depth = Float(board, "depth"),
            Start = Point(board.GetProperty("start")),
            InitialRadius = Float(board, "initialRadius"),
            MaxRadius = Float(board, "maxRadius"),
            GrowthPerWeight = Float(board, "growthPerWeight"),
            CameraTilt = board.TryGetProperty("cameraTilt", out var tilt) ? tilt.GetSingle() : 65,
            Palette = palette,
            Toys = toys,
        };
        data.Validate();
        return data;
    }

    private void Validate()
    {
        if (InitialRadius <= 0 || MaxRadius < InitialRadius || GrowthPerWeight <= 0)
            throw new FormatException("Invalid opening or growth settings");
        if (Rules.ClampToTray(Start, InitialRadius, Width, Depth) != Start)
            throw new FormatException("Start is outside the tray");

        var ids = new HashSet<string>();
        foreach (var toy in Toys)
        {
            if (!ids.Add(toy.Id))
                throw new FormatException($"Duplicate toy id '{toy.Id}'");
            if (toy.Type.FitRadius <= 0 || toy.Type.Weight <= 0 || toy.Type.Height <= 0 || toy.Type.BodyRadius <= 0)
                throw new FormatException($"Invalid type for '{toy.Id}'");
            if (MathF.Abs(toy.Position.X) + toy.Type.FitRadius > Width / 2 ||
                MathF.Abs(toy.Position.Y) + toy.Type.FitRadius > Depth / 2)
                throw new FormatException($"Toy '{toy.Id}' is outside the tray");
        }
    }

    private static float Float(JsonElement e, string name) => e.GetProperty(name).GetSingle();
    private static Vector2 Point(JsonElement e) => new(Float(e, "x"), Float(e, "z"));
}
