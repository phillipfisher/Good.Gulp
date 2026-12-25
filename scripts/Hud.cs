using System;
using Godot;

namespace GoodGulp;

/// <summary>Counter; Menu, Tray, Sound and Restart buttons, and the completion panel.</summary>
public partial class Hud : CanvasLayer
{
    private const float ButtonHeight = 64;
    private const float Padding = 14;
    private static readonly Vector2I PortraitBase = new(540, 960);
    private static readonly Vector2I LandscapeBase = new(960, 540);

    private readonly Control _root = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly HBoxContainer _bar = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly PanelContainer _panel = new();
    private readonly Label _count = new();
    private readonly Label _time = new();

    public event Action? MenuPressed;
    public event Action? RestartPressed;
    public event Action? NextTrayPressed;
    public event Action<bool>? SoundToggled;

    public Button MenuButton { get; private set; } = null!;
    public Button RestartButton { get; private set; } = null!;
    public Button SoundButton { get; private set; } = null!;
    public Button TrayButton { get; private set; } = null!;
    public Button NextTrayButton { get; private set; } = null!;
    public Button PlayAgainButton { get; private set; } = null!;
    public Guide Guide { get; private set; } = null!;
    public bool IsClearedShown => _panel.Visible;
    public string CountText => _count.AccessibilityName;

    /// <summary>The window without notches and system bars.</summary>
    public Rect2 Safe { get; private set; }

    /// <summary>Screen area left for the tray, inside safe areas and below the bar.</summary>
    public Rect2 PlayArea { get; private set; }

    public void Build(Color text, Color surface, Color accent)
    {
        _root.Theme = MakeTheme(text, surface, accent);
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        Guide = new Guide(text, Backing(surface));
        _root.AddChild(Guide);
        _count.SizeFlagsHorizontal = Control.SizeFlags.Expand;
        _count.VerticalAlignment = VerticalAlignment.Center;
        _count.AddThemeStyleboxOverride("normal", Backing(surface));
        SoundButton = MakeButton("Sound", 88);
        SoundButton.ToggleMode = true;
        SoundButton.ButtonPressed = true;
        SoundButton.Toggled += on =>
        {
            ShowSound(on);
            SoundToggled?.Invoke(on);
        };
        MenuButton = MakeButton("Menu", 80);
        MenuButton.Pressed += () => MenuPressed?.Invoke();
        TrayButton = MakeButton("Tray 1", 84);
        TrayButton.Pressed += () => NextTrayPressed?.Invoke();
        RestartButton = MakeButton("Restart", 100);
        RestartButton.Pressed += () => RestartPressed?.Invoke();
        _bar.AddThemeConstantOverride("separation", 8);
        _bar.AddChild(_count);
        _bar.AddChild(MenuButton);
        _bar.AddChild(TrayButton);
        _bar.AddChild(SoundButton);
        _bar.AddChild(RestartButton);
        _root.AddChild(_bar);

        var title = new Label { Text = "Tray cleared!", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 40);
        _time.HorizontalAlignment = HorizontalAlignment.Center;
        PlayAgainButton = MakeButton("Play again", 200);
        PlayAgainButton.Pressed += () => RestartPressed?.Invoke();
        NextTrayButton = MakeButton("Next tray", 200);
        NextTrayButton.Pressed += () => NextTrayPressed?.Invoke();
        foreach (var button in new[] { PlayAgainButton, NextTrayButton })
        {
            button.AddThemeStyleboxOverride("normal", _root.Theme.GetStylebox("pressed", "Button"));
            button.AddThemeStyleboxOverride("hover", _root.Theme.GetStylebox("hover_pressed", "Button"));
        }
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 16);
        column.AddChild(title);
        column.AddChild(_time);
        column.AddChild(NextTrayButton);
        column.AddChild(PlayAgainButton);
        _panel.AddChild(column);
        _panel.Visible = false;
        _root.AddChild(_panel);
        _panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        _panel.GrowHorizontal = _panel.GrowVertical = Control.GrowDirection.Both;
    }

    public void ShowCount(int collected, int total)
    {
        _count.Text = $"{collected} / {total}";
        _count.AccessibilityName = $"Collected {collected} / {total}";
    }

    public void ShowSound(bool on)
    {
        SoundButton.SetPressedNoSignal(on);
        SoundButton.Text = on ? "Sound" : "Muted";
    }

    public void ShowTray(int number) => TrayButton.Text = $"Tray {number}";

    public void ShowCleared(float seconds)
    {
        _time.Text = $"Time: {seconds:0.0} s";
        _panel.Visible = true;
    }

    public void HideCleared() => _panel.Visible = false;

    public bool IsOverControl(Vector2 position) =>
        MenuButton.GetGlobalRect().HasPoint(position) || TrayButton.GetGlobalRect().HasPoint(position) || SoundButton.GetGlobalRect().HasPoint(position) ||
        RestartButton.GetGlobalRect().HasPoint(position) ||
        (_panel.Visible && _panel.GetGlobalRect().HasPoint(position));

    public void Fit()
    {
        // Scale the UI by the short side, so buttons stay finger-sized in landscape too.
        var window = GetWindow();
        var wanted = window.Size.X > window.Size.Y ? LandscapeBase : PortraitBase;
        if (window.ContentScaleSize != wanted)
            window.ContentScaleSize = wanted;

        var safe = Safe = SafeRect(window);
        _bar.Position = safe.Position + Vector2.One * Padding;
        _bar.Size = new Vector2(safe.Size.X - 2 * Padding, ButtonHeight);

        var top = ButtonHeight + 2 * Padding;
        PlayArea = new Rect2(safe.Position + new Vector2(0, top), safe.Size - new Vector2(0, top));
        Guide.Area = PlayArea;
    }

    private Rect2 SafeRect(Window window)
    {
        var visible = GetViewport().GetVisibleRect();
        if (!OS.HasFeature("mobile"))
            return visible; // on desktop the "safe area" describes the monitor, not this window
        var safe = DisplayServer.GetDisplaySafeArea();
        var scale = visible.Size / window.Size;
        return visible.Intersection(new Rect2(safe.Position * scale, safe.Size * scale));
    }

    // Keeps text readable over toys, without taking up layout space.
    private static StyleBoxFlat Backing(Color color)
    {
        var box = new StyleBoxFlat { BgColor = new Color(color, 0.85f) };
        box.SetCornerRadiusAll(14);
        box.SetExpandMarginAll(8);
        return box;
    }

    private static Button MakeButton(string text, float width) => new()
    {
        Text = text,
        CustomMinimumSize = new Vector2(width, ButtonHeight),
        FocusMode = Control.FocusModeEnum.None, // arrow keys steer the hole, not the UI
    };

    private static Theme MakeTheme(Color text, Color surface, Color accent)
    {
        static StyleBoxFlat Box(Color color, int margin)
        {
            var box = new StyleBoxFlat { BgColor = color };
            box.SetCornerRadiusAll(18);
            box.SetContentMarginAll(margin);
            return box;
        }

        var theme = new Theme { DefaultFontSize = 24 };
        theme.SetColor("font_color", "Label", text);
        foreach (var name in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" })
            theme.SetColor(name, "Button", text);
        theme.SetStylebox("normal", "Button", Box(surface, 8));
        theme.SetStylebox("hover", "Button", Box(surface.Lightened(0.4f), 8));
        theme.SetStylebox("pressed", "Button", Box(accent, 8));
        theme.SetStylebox("hover_pressed", "Button", Box(accent.Lightened(0.2f), 8));
        theme.SetStylebox("panel", "PanelContainer", Box(surface, 32));
        return theme;
    }
}
