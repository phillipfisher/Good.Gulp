using System.Globalization;

namespace GoodGulp.Players;

/// <summary>English text of Good Gulp's own screens, kept in one place for localization. The family screens use FamilyStrings.</summary>
public static class Strings
{
    public const string Title = "Good Gulp";
    public const string Slogan = "Good games. No ads. No strings attached.";
    public const string Play = "Play";
    public const string Continue = "Continue";
    public const string ChooseTray = "Choose a tray";
    public const string Awards = "Achievements and frames";
    public const string Settings = "Settings";
    public const string About = "About";
    public const string Back = "Back";
    public const string Playing = "Playing now";
    public const string NotCleared = "Not cleared yet";
    public const string InProgress = "In progress";
    public const string Audio = "Audio and haptics";
    public const string Sound = "Sound effects";
    public const string Haptics = "Vibration";
    public const string Look = "Appearance and accessibility";
    public const string Theme = "Theme";
    public const string ReducedMotion = "Reduce motion";
    public const string LargeText = "Larger text";
    public const string Players = "Players";
    public const string ManagePlayers = "Players, PINs and playtime are managed in the free Good Family app.";
    public const string PlayersNotHere = "Good Family isn't available on this system, so Good Gulp has one local player.";
    public const string On = "On";
    public const string Off = "Off";
    public const string Earned = "Earned";
    public const string NotEarned = "Not earned yet";
    public const string Frames = "Avatar frames";
    public const string AboutBody = "Steer the hole, swallow the toys that fit, and grow until the tray is clear.\n\nGood Gulp is free. It has no ads, purchases, accounts or tracking, and it works offline. Saves stay on this device.";
    public const string Licenses = "Free software under the GNU AGPL 3.0. Made with Godot Engine, Good.Frame, Good Family, .NET and SQLite.";
    public const string NotSaved = "Your game could not be saved. Free up some storage, then close again. Closing twice quits anyway.";

    public static string TraysCleared(int cleared, int total) => Text($"{cleared} of {total} trays cleared");
    public static string Best(float seconds) => Text($"Best time {seconds:0.0} s");
    public static string Achieved(string name) => $"Achievement: {name}";
    public static string Version(string version) => $"Version {version}";

    private static string Text(System.FormattableString text) => text.ToString(CultureInfo.CurrentCulture);
}
