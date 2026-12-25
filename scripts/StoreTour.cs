#if DEBUG // never part of a release build
using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Good.Family.Core;
using Good.Family.Storage;
using GoodGulp.Core;
using GoodGulp.Players;
using Vec2 = System.Numerics.Vector2;

namespace GoodGulp;

/// <summary>
/// Shows each screen for the App Store pictures (--self-test=store): the real game with invented players. A round is
/// played by the same rules without drawing every frame, because an iPhone simulator draws 3D very slowly.
/// </summary>
public partial class SelfTest
{
    private async Task StoreTour()
    {
        var admin = new SqliteFamilyStore(System.IO.Path.Combine(_folder, "family", SqliteFamilyStore.FileName));
        var leo = (await admin.GetOverviewAsync()).Profiles.Single();
        await admin.UpdateProfileAsync(leo.Id, new ProfileEdit("Leo", leo.Avatar.Kind, leo.Avatar.AssetId, leo.Pin, leo.AutoLock, leo.Combined, leo.Games), leo.Revision);
        foreach (var (name, avatar) in new[] { ("Ada", "owl"), ("Ben", "robot"), ("Mia", "whale") })
            await admin.CreateProfileAsync(ProfileEdit.CreateNew(name) with { AvatarAssetId = avatar });
        await SwitchTo(leo.Id);

        // Earn two frames by clearing two trays.
        foreach (var tray in Trays.All.Take(2))
        {
            _app.PlayTray(tray.Id);
            Play(() => Session.IsCleared);
            await Frames(3);
            _app.OpenMenu();
            await Frames(3);
            await PressText(tray == Trays.All[0] ? _app.FrameText.Equip : _app.FrameText.Later);
        }
        Check(_app.Save.Records.Count == 2 && _app.Save.EquippedFrame is not null, "two trays cleared and a frame equipped");

        _app.PlayTray(Trays.All[2].Id);
        Play(() => Session.CollectedCount >= 150);
        await StoreGame("1-big-map", 12);
        _app.PlayTray(Trays.All[1].Id);
        Play(() => Session.CollectedCount >= 12 && Session.Toys.Any(t => t.State == ToyState.Consuming && t.Progress is > 0.3f and < 0.5f));
        await StoreGame("2-towers", 2);
        _app.PlayTray(Trays.All[0].Id);
        Play(() => Session.CollectedCount >= 12 && Session.Toys.Any(t => t.State == ToyState.Consuming && t.Progress is > 0.3f and < 0.5f));
        await StoreGame("3-toy-tray", 2);

        _app.OpenMenu();
        await StoreShot("4-menu", () => Named(Trays.All[2].Id) is not null);
        await PressNamed("awards");
        await StoreShot("5-frames", () => Named("frame-beads") is not null);
        await PressText(Strings.Back);
        await PressNamed("settings");
        await StoreShot("7-settings", () => Named("large") is not null);
        await PressText(Strings.Back);
        _app.SwitchPlayer();
        await Until(() => Named($"player-{leo.Id:N}") is not null, "the family is shown");
        await StoreShot("6-players", () => _app.Screen!.Body.FindChildren("player-*", "Button", true, false).Count == 4);
    }

    private async Task SwitchTo(Guid player)
    {
        _app.SwitchPlayer();
        await Until(() => Named($"player-{player:N}") is not null, "the family is shown");
        await PressNamed($"player-{player:N}");
        await Until(() => _app.Client.CurrentProfile?.Id == player && Named("switch") is not null, "the player is chosen");
    }

    // Always heads for the nearest toy that fits.
    private void Play(Func<bool> done)
    {
        for (var i = 0; i < 60 * 600 && !done(); i++)
        {
            var goal = Session.Toys.Where(t => t.State == ToyState.Idle && t.IsOnFloor && Rules.Fits(Session.Radius, t.Placement.Type.FitRadius))
                .MinBy(t => Vec2.Distance(t.Position, Session.HolePosition));
            Session.Stop();
            if (goal is not null)
            {
                var step = goal.Position - Session.HolePosition;
                Session.Drag(step.Length() > 0.1f ? Vec2.Normalize(step) * 0.1f : step);
            }
            Session.Step(1 / 60f);
        }
        Check(done(), "the round was played far enough");
    }

    // Draws one still moment of the round.
    private async Task StoreGame(string name, int frames)
    {
        await Frames(frames);
        _game.SetProcess(false);
        GetViewport().Disable3D = false;
        await StoreShot(name, () => _game.Hud.Visible && _app.Screen is null);
        GetViewport().Disable3D = true;
        _game.SetProcess(true);
    }

    private async Task StoreShot(string name, Func<bool> visible)
    {
        await Frames(2);
        Check(visible(), $"{name} is on screen");
        if (_shots is not null)
        {
            await Shot(name);
            return;
        }
        if (!OS.HasFeature("mobile"))
            return;
        // Holds the finished picture until the script outside has photographed it and removed the file.
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        RenderingServer.RenderLoopEnabled = false;
        var file = System.IO.Path.Combine(OS.GetUserDataDir(), $"capture-{name}.ready");
        System.IO.File.WriteAllText(file, "");
        await Until(() => !System.IO.File.Exists(file), $"{name} was photographed", 60);
        RenderingServer.RenderLoopEnabled = true;
    }
}
#endif
