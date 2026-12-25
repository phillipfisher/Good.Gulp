namespace GoodGulp.Players;

/// <summary>Colors of the menus and family screens, derived from the toy tray. Tests check them against WCAG AA.</summary>
public sealed record UiPalette(string Background, string Surface, string Text, string Muted, string Accent, string OnAccent, string Outline, string Danger)
{
    public static UiPalette Light { get; } = new("#F5E9D5", "#FFFAF0", "#24314D", "#525C74", "#1F6552", "#FFFFFF", "#85724F", "#9C2F27");
    public static UiPalette Dark { get; } = new("#172226", "#22323A", "#F3EFE6", "#B4C0C4", "#81D9BC", "#10261F", "#7E939B", "#FFB4AB");
}
