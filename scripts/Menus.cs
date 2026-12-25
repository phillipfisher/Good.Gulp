using System;
using System.Linq;
using Godot;
using GoodGulp.Family;
using GoodGulp.Players;

namespace GoodGulp;

/// <summary>Good Gulp's own pages for the current player: main menu, settings, achievements and frames, about.</summary>
public sealed class Menus(App app)
{
    public void Main()
    {
        var screen = Show(null);
        screen.Title(Strings.Title);
        var player = app.Client.CurrentProfile;
        if (player is not null)
        {
            screen.Add(Avatar(130, app.Save.EquippedFrame));
            screen.Note($"{Strings.Playing}: {player.Name}");
        }
        screen.Primary(app.HasRound(app.Save.Tray) ? Strings.Continue : Strings.Play, () => app.PlayTray(app.Save.Tray));

        screen.Heading(Strings.ChooseTray);
        foreach (var tray in Trays.All)
        {
            var status = app.HasRound(tray.Id) ? Strings.InProgress
                : app.Save.Records.TryGetValue(tray.Id, out var record) ? Strings.Best(record.BestSeconds) : Strings.NotCleared;
            screen.Secondary($"{tray.Name}\n{status}", () => app.PlayTray(tray.Id)).Name = tray.Id;
        }

        screen.Body.AddChild(new HSeparator());
        screen.Secondary(app.FamilyText.SwitchPlayer, app.SwitchPlayer).Name = "switch";
        screen.Secondary(Strings.Awards, Awards).Name = "awards";
        screen.Secondary(Strings.Settings, Settings).Name = "settings";
        screen.Secondary(Strings.About, About).Name = "about";
        screen.FocusFirst();
    }

    private void Settings()
    {
        var screen = Show(Main);
        var settings = app.Save.Settings;
        screen.Title(Strings.Settings);
        screen.Heading(Strings.Audio);
        screen.Switch(Strings.Sound, settings.Sound, on => app.Change(s => s with { Sound = on })).Name = "sound";
        if (OS.HasFeature("mobile"))
            screen.Switch(Strings.Haptics, settings.Haptics, on => app.Change(s => s with { Haptics = on })).Name = "haptics";

        screen.Heading(Strings.Look);
        // These restyle the page, so it is built again.
        void Restyle(Func<PlayerSettings, PlayerSettings> change, string focus)
        {
            app.Change(change);
            Settings();
            (app.Screen!.Body.FindChild(focus, true, false) as Control)?.GrabFocus();
        }
        var next = (Appearance)(((int)settings.Appearance + 1) % 3);
        screen.Secondary($"{Strings.Theme}: {settings.Appearance}", () => Restyle(s => s with { Appearance = next }, "theme")).Name = "theme";
        screen.Switch(Strings.LargeText, settings.LargeText, on => Restyle(s => s with { LargeText = on }, "large")).Name = "large";
        screen.Switch(Strings.ReducedMotion, settings.ReducedMotion, on => app.Change(s => s with { ReducedMotion = on })).Name = "motion";

        screen.Heading(Strings.Players);
        screen.Note(FamilyPlatforms.HasFamilyApp ? Strings.ManagePlayers : Strings.PlayersNotHere);
        if (FamilyPlatforms.HasFamilyApp)
        {
            var missing = Screen.Text(app.FamilyText.FamilyMissing, "NoteLabel");
            missing.Visible = false;
            screen.Secondary(app.FamilyText.OpenFamily, () => missing.Visible = !app.OpenFamilyApp());
            screen.Add(missing);
        }
        screen.Primary(Strings.Back, Main);
        screen.FocusFirst();
    }

    private void Awards()
    {
        var screen = Show(Main);
        screen.Title(Strings.Awards);
        foreach (var award in Achievements.All)
        {
            var earned = app.Save.Achievements.Contains(award.Id);
            var card = screen.Add(new PanelContainer { ThemeTypeVariation = "CardPanel" });
            var lines = new VBoxContainer();
            lines.AddChild(Screen.Text(award.Name, ""));
            lines.AddChild(Screen.Text($"{award.Goal}\n{(earned ? "✓ " + Strings.Earned : Strings.NotEarned)}", "NoteLabel"));
            card.AddChild(lines);
        }

        screen.Heading(app.FrameText.Choose);
        var grid = screen.Add(new HFlowContainer { Alignment = FlowContainer.AlignmentMode.Center });
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 12);
        grid.AddChild(FrameChoice(null, app.FrameText.None));
        foreach (var award in Achievements.All.Where(a => app.Save.Frames.Contains(a.FrameId)))
            grid.AddChild(FrameChoice(award.FrameId, award.FrameName));
        screen.Primary(Strings.Back, Main);
        screen.FocusFirst();
    }

    private Control FrameChoice(string? frame, string name)
    {
        var equipped = app.Save.EquippedFrame == frame;
        var text = equipped ? $"{name}\n✓ {app.FrameText.Equipped}" : name;
        var column = new VBoxContainer();
        column.AddChild(Avatar(110, frame));
        var button = Screen.MakeButton(text, () =>
        {
            app.Equip(frame);
            Awards();
            (app.Screen!.Body.FindChild("frame-" + (frame ?? "none"), true, false) as Control)?.GrabFocus();
        }, "");
        button.Name = "frame-" + (frame ?? "none");
        button.CustomMinimumSize = new Vector2(214, Screen.TouchSize);
        column.AddChild(button);
        return column;
    }

    /// <summary>Announces one newly earned frame. Only Equip Frame equips it.</summary>
    public void Reward(Achievement award, Action done)
    {
        var screen = Show(done);
        screen.Title(app.FrameText.Unlocked);
        screen.Paragraph(Strings.Achieved(award.Name));
        screen.Add(Avatar(200, award.FrameId));
        screen.Heading(award.FrameName);
        screen.Primary(app.FrameText.Equip, () => { app.Equip(award.FrameId); done(); });
        screen.Secondary(app.FrameText.Later, done);
        screen.FocusFirst();
    }

    private void About()
    {
        var screen = Show(Main);
        screen.Title(Strings.Title);
        screen.Heading(Strings.Slogan);
        screen.Paragraph(Strings.AboutBody);
        screen.Note(Strings.Licenses);
        screen.Note(Strings.Version((string)ProjectSettings.GetSetting("application/config/version")));
        screen.Primary(Strings.Back, Main);
        screen.FocusFirst();
    }

    private Screen Show(Action? back)
    {
        var screen = new Screen { Back = back };
        app.Show(screen);
        return screen;
    }

    private AvatarView Avatar(float size, string? frame)
    {
        var view = new AvatarView(size, frame);
        if (app.Client.CurrentProfile is { } player)
            _ = view.ShowAsync(player.Avatar, () => app.Client.GetPhotoAsync(player.Id));
        return view;
    }
}
