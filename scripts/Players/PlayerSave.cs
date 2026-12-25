using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using GoodGulp.Core;

namespace GoodGulp.Players;

public enum Appearance { System, Light, Dark }

public sealed record PlayerSettings
{
    public bool Sound { get; init; } = true;
    public bool Haptics { get; init; } = true;
    public bool ReducedMotion { get; init; }
    public bool LargeText { get; init; }
    public Appearance Appearance { get; init; }
}

public sealed record SavedRound(RoundSnapshot Toys, IReadOnlyList<string> PlacesFound);

public sealed record TrayRecord(int Clears, float BestSeconds);

/// <summary>Everything one player has in Good Gulp. Stored per profile ID and never shared between players.</summary>
public sealed record PlayerSave
{
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;
    public PlayerSettings Settings { get; init; } = new();
    public string Tray { get; init; } = Trays.All[0].Id;
    public SortedDictionary<string, TrayRecord> Records { get; init; } = new();
    public SortedDictionary<string, SavedRound> Rounds { get; init; } = new(); // unfinished, by tray
    public IReadOnlyList<string> Achievements { get; init; } = [];
    public IReadOnlyList<string> Frames { get; init; } = [];
    public string? EquippedFrame { get; init; }
}

/// <summary>Generated at build time, so AOT mobile builds need no reflection.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PlayerSave))]
internal sealed partial class SaveJson : JsonSerializerContext;

/// <param name="Id">Permanent; used in saves.</param>
public sealed record TrayInfo(string Id, string Name, string Path);

public static class Trays
{
    public static IReadOnlyList<TrayInfo> All { get; } =
    [
        new("toy-tray", "Toy Tray", "res://assets/poc/toy-tray.json"),
        new("stack-tray", "Towers", "res://assets/poc/stack-tray.json"),
        new("explore-tray", "Big Map", "res://assets/poc/explore-tray.json"),
    ];

    public static int IndexOf(string id)
    {
        for (var i = 0; i < All.Count; i++)
            if (All[i].Id == id)
                return i;
        return 0;
    }
}
