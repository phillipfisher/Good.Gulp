using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Good.Family.Client;
using Good.Family.Core;

namespace GoodGulp.Family;

/// <summary>Round avatar inside an optional Good Gulp frame. A missing photo falls back to the illustration.</summary>
public partial class AvatarView : Control
{
    private static readonly Dictionary<string, Texture2D> Illustrations = new();
    private static readonly Color[] Toys = [new("#E8705C"), new("#F2B84B"), new("#5B9BD5"), new("#81D9BC")];
    private readonly string? _frame;
    private Texture2D? _picture;

    public AvatarView() : this(100, null) { }

    public AvatarView(float size, string? frame)
    {
        _frame = frame;
        CustomMinimumSize = new Vector2(size, size);
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public async Task ShowAsync(AvatarRef avatar, Func<Task<byte[]?>> photo)
    {
        _picture = Illustration(AvatarCatalog.Resolve(avatar.AssetId));
        QueueRedraw();
        if (avatar.Kind == AvatarKind.Photo && avatar.PhotoRevision > 0 && await photo() is { Length: > 3 } bytes && IsInstanceValid(this))
        {
            var image = new Image();
            var error = bytes[0] == 0xFF ? image.LoadJpgFromBuffer(bytes) : bytes[0] == 0x89 ? image.LoadPngFromBuffer(bytes) : image.LoadWebpFromBuffer(bytes);
            if (error == Error.Ok)
                _picture = ImageTexture.CreateFromImage(image);
            QueueRedraw();
        }
    }

    // The pictures ship inside the client package.
    private static Texture2D? Illustration(string id)
    {
        if (Illustrations.TryGetValue(id, out var known))
            return known;
        using var stream = typeof(FamilyClient).Assembly.GetManifestResourceStream($"avatars/{id}.png");
        if (stream is null)
            return null;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        var image = new Image();
        image.LoadPngFromBuffer(bytes);
        image.GenerateMipmaps();
        return Illustrations[id] = ImageTexture.CreateFromImage(image);
    }

    public override void _Draw()
    {
        var center = Size / 2;
        var outer = Mathf.Min(Size.X, Size.Y) / 2;
        var radius = outer * 0.8f; // the frame surrounds the picture
        if (_picture is not null)
        {
            const int points = 48;
            var shape = new Vector2[points];
            var uv = new Vector2[points];
            var aspect = _picture.GetSize() / Mathf.Min(_picture.GetWidth(), _picture.GetHeight());
            for (var i = 0; i < points; i++)
            {
                var spoke = Vector2.FromAngle(Mathf.Tau * i / points);
                shape[i] = center + spoke * radius;
                uv[i] = Vector2.One / 2 + spoke / 2 / aspect;
            }
            DrawColoredPolygon(shape, Colors.White, uv, _picture);
        }
        if (_frame is not null)
            DrawFrame(center, radius, outer);
    }

    private void DrawFrame(Vector2 center, float inner, float outer)
    {
        var middle = (inner + outer) / 2;
        var width = outer - inner;
        void Ring(Color color, float thickness) => DrawArc(center, middle, 0, Mathf.Tau, 64, color, thickness, true);
        void Around(int count, Action<int, Vector2, float> draw)
        {
            for (var i = 0; i < count; i++)
            {
                var angle = Mathf.Tau * i / count - Mathf.Pi / 2;
                draw(i, center + Vector2.FromAngle(angle) * middle, angle);
            }
        }
        void Square(Vector2 at, float angle, Vector2 size, Color color)
        {
            DrawSetTransform(at, angle);
            DrawRect(new Rect2(-size / 2, size), color);
            DrawSetTransform(Vector2.Zero);
        }

        var ink = new Color("#24314D");
        switch (_frame)
        {
            case "beads":
                Ring(ink, width * 0.2f);
                Around(16, (i, at, _) => DrawCircle(at, width * 0.48f, Toys[i % 4], true, -1, true));
                break;
            case "blocks":
                Ring(ink, width * 0.3f);
                Around(12, (i, at, angle) => Square(at, angle, new Vector2(width * 0.8f, width * 0.8f), Toys[i % 4]));
                break;
            case "trail":
                Ring(new Color("#4E9A6B"), width * 0.75f);
                Around(20, (i, at, _) => DrawCircle(at, width * (i % 5 == 0 ? 0.3f : 0.14f), i % 5 == 0 ? Toys[1] : Colors.White, true, -1, true));
                break;
            case "castle":
                Ring(new Color("#C9922E"), width * 0.6f);
                Around(14, (_, at, angle) => Square(at + Vector2.FromAngle(angle) * width * 0.22f, angle, new Vector2(width * 0.5f, width * 0.55f), new Color("#F2C35B")));
                break;
        }
    }
}
