using System;
using Godot;
using GoodGulp.Players;

namespace GoodGulp.Family;

/// <summary>A full-screen, scrolling page with one centered column. All menus and family screens are built from it.</summary>
public partial class Screen : PanelContainer
{
    public const float TouchSize = 64; // 48 dp on a phone, see Hud
    private const float ColumnWidth = 460;
    private readonly MarginContainer _margin = new();
    private readonly VBoxContainer _body = new() { Alignment = BoxContainer.AlignmentMode.Center };

    /// <summary>How much of the window the on-screen keyboard covers, in pixels. Tests replace it.</summary>
    public static Func<int> KeyboardHeight { get; set; } =
        DisplayServer.HasFeature(DisplayServer.Feature.VirtualKeyboard) ? DisplayServer.VirtualKeyboardGetHeight : () => 0;

    private readonly ScrollContainer _scroll = new() { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
    private Rect2 _safe;
    private int _keyboard;

    /// <summary>What Escape and the Android back button do.</summary>
    public Action? Back { get; init; }

    public VBoxContainer Body => _body;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _body.CustomMinimumSize = new Vector2(ColumnWidth, 0);
        _body.SizeFlagsHorizontal = SizeFlags.ExpandFill & ~SizeFlags.Fill | SizeFlags.ShrinkCenter;
        _body.SizeFlagsVertical = SizeFlags.ExpandFill;
        _body.AddThemeConstantOverride("separation", 14);
        _scroll.AddChild(_body);
        _margin.AddChild(_scroll);
        AddChild(_margin);
    }

    public override void _Process(double delta)
    {
        var keyboard = KeyboardHeight();
        if (keyboard == _keyboard)
            return;
        _keyboard = keyboard;
        Fit(_safe);
        KeepFocusVisible();
    }

    // The new size reaches the scroll area a frame later.
    private async void KeepFocusVisible()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (IsInsideTree() && GetViewport().GuiGetFocusOwner() is { } focused && _body.IsAncestorOf(focused))
            _scroll.EnsureControlVisible(focused);
    }

    public void Fit(Rect2 safe)
    {
        _safe = safe;
        var all = GetViewport().GetVisibleRect();
        var covered = _keyboard * all.Size.Y / Math.Max(1, GetWindow().Size.Y);
        const int gap = 20;
        _margin.AddThemeConstantOverride("margin_left", (int)(safe.Position.X - all.Position.X) + gap);
        _margin.AddThemeConstantOverride("margin_top", (int)(safe.Position.Y - all.Position.Y) + gap);
        _margin.AddThemeConstantOverride("margin_right", (int)(all.End.X - safe.End.X) + gap);
        _margin.AddThemeConstantOverride("margin_bottom", (int)Math.Max(all.End.Y - safe.End.Y, covered) + gap);
    }

    /// <summary>Keyboard users start at the first control.</summary>
    public void FocusFirst() => (FindFocusable(_body) ?? this).GrabFocus();

    public Label Title(string text) => Add(Text(text, "TitleLabel"));
    public Label Heading(string text) => Add(Text(text, "HeadingLabel"));
    public Label Note(string text) => Add(Text(text, "NoteLabel"));
    public Label Paragraph(string text) => Add(Text(text, ""));

    /// <summary>A message that screen readers announce when it appears or changes.</summary>
    public Label Alert(string text)
    {
        var label = Add(Text(text, "AlertLabel"));
        label.AccessibilityLive = AccessibilityServer.AccessibilityLiveMode.Assertive;
        return label;
    }

    public Button Primary(string text, Action action) => Add(MakeButton(text, action, "PrimaryButton"));
    public Button Secondary(string text, Action action) => Add(MakeButton(text, action, ""));

    /// <summary>The state is written out, so it does not depend on color.</summary>
    public Button Switch(string name, bool value, Action<bool> changed)
    {
        var button = MakeButton("", () => { }, "");
        button.ToggleMode = true;
        button.SetPressedNoSignal(value);
        button.Alignment = HorizontalAlignment.Left;
        void Show(bool on)
        {
            button.Text = $"{name}: {(on ? Strings.On : Strings.Off)}";
            button.AccessibilityName = button.Text;
        }
        Show(value);
        button.Toggled += on => { Show(on); changed(on); };
        return Add(button);
    }

    public LineEdit Pin(string placeholder, Action submit)
    {
        var entry = new LineEdit
        {
            Secret = true, MaxLength = 64, KeepEditingOnTextSubmit = true, PlaceholderText = placeholder, AccessibilityName = placeholder,
            Alignment = HorizontalAlignment.Center, VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Number,
            CustomMinimumSize = new Vector2(0, TouchSize), ContextMenuEnabled = false,
        };
        entry.TextSubmitted += _ => submit();
        return Add(entry);
    }

    public T Add<T>(T control) where T : Control
    {
        _body.AddChild(control);
        return control;
    }

    public static Label Text(string text, string variation) => new()
    {
        Text = text, ThemeTypeVariation = variation, HorizontalAlignment = HorizontalAlignment.Center,
        AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore,
    };

    public static Button MakeButton(string text, Action action, string variation)
    {
        var button = new Button
        {
            Text = text, ThemeTypeVariation = variation, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(0, TouchSize), AccessibilityName = text,
        };
        button.Pressed += action;
        return button;
    }

    private static Control? FindFocusable(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is Control { FocusMode: FocusModeEnum.All, Visible: true } control && control is not BaseButton { Disabled: true })
                return control;
            if (FindFocusable(child) is { } found)
                return found;
        }
        return null;
    }

    public static Theme MakeTheme(UiPalette palette, bool large)
    {
        var text = new Color(palette.Text);
        var surface = new Color(palette.Surface);
        var accent = new Color(palette.Accent);
        var onAccent = new Color(palette.OnAccent);
        var outline = new Color(palette.Outline);
        int Px(int size) => large ? size * 13 / 10 : size;

        StyleBoxFlat Box(Color color, Color? border = null, int thickness = 2)
        {
            var box = new StyleBoxFlat { BgColor = color, BorderColor = border ?? color };
            box.SetCornerRadiusAll(18);
            box.SetContentMarginAll(14);
            box.SetBorderWidthAll(thickness);
            return box;
        }

        var theme = new Theme { DefaultFontSize = Px(24) };
        theme.SetStylebox("panel", "PanelContainer", new StyleBoxFlat { BgColor = new Color(palette.Background) });
        theme.SetTypeVariation("CardPanel", "PanelContainer");
        theme.SetStylebox("panel", "CardPanel", Box(surface, outline));

        theme.SetColor("font_color", "Label", text);
        foreach (var (name, size, color) in new[]
            { ("TitleLabel", 42, text), ("HeadingLabel", 28, text), ("NoteLabel", 20, new Color(palette.Muted)), ("AlertLabel", 22, new Color(palette.Danger)) })
        {
            theme.SetTypeVariation(name, "Label");
            theme.SetFontSize("font_size", name, Px(size));
            theme.SetColor("font_color", name, color);
        }

        var focus = Box(Colors.Transparent, text, 4);
        focus.DrawCenter = false;
        focus.SetExpandMarginAll(4);
        void Button(string name, Color fill, Color ink, Color border)
        {
            foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
                theme.SetColor(state, name, ink);
            theme.SetColor("font_disabled_color", name, new Color(palette.Muted));
            theme.SetStylebox("normal", name, Box(fill, border));
            theme.SetStylebox("hover", name, Box(fill.Lerp(ink, 0.08f), border));
            theme.SetStylebox("pressed", name, Box(fill.Lerp(ink, 0.12f), border));
            theme.SetStylebox("hover_pressed", name, Box(fill.Lerp(ink, 0.12f), border));
            theme.SetStylebox("disabled", name, Box(surface, new Color(outline, 0.5f)));
            theme.SetStylebox("focus", name, focus);
        }
        Button("Button", surface, text, outline);
        theme.SetTypeVariation("PrimaryButton", "Button");
        Button("PrimaryButton", accent, onAccent, accent);

        theme.SetStylebox("normal", "LineEdit", Box(surface, outline));
        theme.SetStylebox("focus", "LineEdit", focus);
        theme.SetColor("font_color", "LineEdit", text);
        theme.SetColor("caret_color", "LineEdit", text);
        theme.SetColor("font_placeholder_color", "LineEdit", new Color(palette.Muted));
        theme.SetFontSize("font_size", "LineEdit", Px(30));
        return theme;
    }
}
