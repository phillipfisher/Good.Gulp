using System.Collections.Generic;
using Godot;

namespace GoodGulp;

/// <summary>Aids for boards larger than the screen: a hold-and-pull stick, an arrow to the next toy, and short messages.</summary>
public partial class Guide : Control
{
    public const float StickLength = 150;
    private const float MessageTime = 2.2f;
    private const float FadeTime = 0.3f;

    private readonly Label _message = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Queue<string> _messages = new();
    private readonly Color _color;
    private Vector2? _finger;
    private Vector2 _pull;
    private Vector2? _arrow;
    private float _angle;
    private float _shown;

    public Guide() : this(Colors.Black, new StyleBoxEmpty()) { }

    public Guide(Color color, StyleBox backing)
    {
        _color = color;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        _message.AddThemeFontSizeOverride("font_size", 30);
        _message.AddThemeStyleboxOverride("normal", backing);
        _message.Modulate = Colors.Transparent;
        AddChild(_message);
    }

    public string MessageText => _message.Text;
    public bool ReducedMotion { get; set; }
    public bool IsArrowShown => _arrow is not null;

    /// <summary>Screen area that messages and the arrow stay inside.</summary>
    public Rect2 Area { get; set; }

    public void Say(string text) => _messages.Enqueue(text);

    public void Clear()
    {
        _messages.Clear();
        _message.Text = "";
        _shown = 0;
        PointAt(null);
        ShowStick(null, Vector2.Zero);
    }

    public void ShowStick(Vector2? finger, Vector2 pull)
    {
        (_finger, _pull) = (finger, pull);
        QueueRedraw();
    }

    /// <summary>Shows an arrow at the edge of the area toward an off-screen point, or hides it.</summary>
    public void PointAt(Vector2? target)
    {
        _arrow = null;
        if (target is { } point)
        {
            var inner = Area.Grow(-44);
            var direction = point - inner.GetCenter();
            var reach = inner.Size / 2 / direction.Abs().Max(Vector2.One * 0.001f);
            _arrow = inner.GetCenter() + direction * Mathf.Min(1, Mathf.Min(reach.X, reach.Y));
            _angle = direction.Angle();
        }
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_shown <= 0 && _messages.TryDequeue(out var next))
        {
            _message.Text = next;
            _shown = MessageTime;
        }
        _shown = Mathf.Max(0, _shown - (float)delta);
        var alpha = ReducedMotion ? Mathf.Ceil(_shown) : Mathf.Min(_shown, MessageTime - _shown) / FadeTime;
        _message.Modulate = new Color(Colors.White, Mathf.Clamp(alpha, 0, 1));
        _message.Size = _message.GetMinimumSize();
        _message.Position = Area.Position + new Vector2((Area.Size.X - _message.Size.X) / 2, 8);
    }

    public override void _Draw()
    {
        if (_finger is { } finger)
        {
            DrawArc(finger - _pull, StickLength, 0, Mathf.Tau, 48, new Color(_color, 0.25f), 4, true);
            DrawCircle(finger, 26, new Color(_color, 0.25f), true, -1, true);
        }
        if (_arrow is { } arrow)
        {
            DrawCircle(arrow, 30, new Color(Colors.White, 0.85f), true, -1, true);
            DrawSetTransform(arrow, _angle);
            DrawColoredPolygon(new Vector2[] { new(18, 0), new(-10, 14), new(-4, 0), new(-10, -14) }, _color);
        }
    }
}
