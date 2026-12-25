using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Good.Family.Client;
using Good.Family.Core;
using Good.Family.Storage;
using GoodGulp.Core;
using GoodGulp.Family;
using GoodGulp.Players;
using Vec2 = System.Numerics.Vector2;

namespace GoodGulp;

/// <summary>
/// In-engine check that plays the real scene with synthetic input events (debug builds only).
/// Run: godot --headless --fixed-fps 60 --path . -- --self-test[=input|layout|play|stack|explore|family|store] [--shots=DIR] [--no-3d]
/// The parts are independent, so headless runs of them can go in parallel.
/// </summary>
public partial class SelfTest : Node
{
    private Game _game = null!;
    private string? _shots;
    private string _part = "";
    private int _failures;

    private GulpSession Session => _game.Session;
    private Vector2 Center => _game.Hud.PlayArea.GetCenter();

    private static readonly string? Request = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.Split('=')[0] == "--self-test");
    private static string _folder = "";
    private App _app = null!;

    public SelfTest() { }

    public SelfTest(App app)
    {
        (_app, _game) = (app, app.Game);
        _part = Request!.Contains('=') ? Request.Split('=')[1] : "";
        _shots = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--shots="))?["--shots=".Length..];
    }

    public static bool IsRequested => Request is not null;

    /// <summary>Throwaway folders for saves and the family, so that a test never touches real ones.</summary>
    public static (string Data, string Family) Prepare()
    {
        _folder = System.IO.Directory.CreateTempSubdirectory("goodgulp-selftest-").FullName;
        return (System.IO.Path.Combine(_folder, "data"), System.IO.Path.Combine(_folder, "family"));
    }

    public override async void _Ready()
    {
        // Real mouse movement or a window opening elsewhere must not interrupt the synthetic input.
        GetWindow().MousePassthrough = true;
        _game.Pointer.IgnoresFocus = _app.IgnoresFocus = true;
        // An iPhone simulator without a graphics card needs over a minute for each 3D frame.
        GetViewport().Disable3D = _part == "store" || OS.GetCmdlineUserArgs().Contains("--no-3d");
        try
        {
            await Until(() => Named("switch") is not null, "a new player starts on the main menu", 20);
            await Frames(5);
#if DEBUG
            if (_part == "store")
            {
                await StoreTour();
                return;
            }
#endif
            await Shot("menu");
            if (_part is "" or "family")
                await FamilyChecks();
            _app.PlayTray(Trays.All[0].Id);
            await Frames(5);
            await Shot("start");
            if (_part is not ("" or "input" or "layout" or "play" or "stack" or "explore" or "family"))
                Check(false, $"unknown part '{_part}'");
            if (_part is "" or "input")
                await PointerChecks();
            if (_part is "" or "layout")
                await ResizeChecks();
            for (var round = 1; round <= 3 && (_part is "" or "play"); round++)
                await PlayRound(round);
            if (_part is "" or "stack")
                await StackChecks();
            if (_part is "" or "explore")
                await ExploreChecks();
        }
        catch (Exception e)
        {
            Check(false, e.ToString());
        }
        finally
        {
            await _app.Client.DisposeAsync();
            System.IO.Directory.Delete(_folder, true);
            GD.Print(_failures == 0 ? "SELF-TEST PASSED" : $"SELF-TEST FAILED ({_failures})");
            GetTree().Quit(_failures == 0 ? 0 : 1);
        }
    }

    // Drives the real client, screens and saves with a throwaway shared family.
    private async Task FamilyChecks()
    {
        var admin = new SqliteFamilyStore(System.IO.Path.Combine(_folder, "family", SqliteFamilyStore.FileName));
        async Task Edit(Guid id, Func<ProfileEdit, ProfileEdit> change)
        {
            var p = (await admin.GetOverviewAsync()).Profiles.Single(x => x.Id == id);
            await admin.UpdateProfileAsync(id, change(new ProfileEdit(p.Name, p.Avatar.Kind, p.Avatar.AssetId, p.Pin, p.AutoLock, p.Combined, p.Games)), p.Revision);
        }
        var first = _app.Client.CurrentProfile!.Id;
        var ada = await admin.CreateProfileAsync(ProfileEdit.CreateNew("Ada") with { AvatarAssetId = "owl", Pin = "4821" });
        var ben = await admin.CreateProfileAsync(ProfileEdit.CreateNew("Ben") with { AvatarAssetId = "robot" });
        var cleo = await admin.CreateProfileAsync(ProfileEdit.CreateNew("Cleo") with { AvatarAssetId = "whale", Combined = new WeeklyAllowance(TimeSpan.Zero, TimeSpan.Zero) });
        await admin.CreateProfileAsync(ProfileEdit.CreateNew("Dan") with
        {
            AvatarAssetId = "tulip", Games = new System.Collections.Generic.Dictionary<string, GamePolicy> { [App.GameId] = new(true, WeeklyAllowance.Unlimited) },
        });
        await admin.SetFamilyPinAsync("1357");

        // An unfinished round survives the menu and another player.
        _app.PlayTray(Trays.All[0].Id);
        await MouseSwipe(new Vector2(0, -120));
        await Frames(60);
        var (hole, count) = (Session.HolePosition, Session.CollectedCount);
        await Tap(_game.Hud.MenuButton);
        Check(_app.Screen is not null && !_game.Hud.Visible && _game.ProcessMode == ProcessModeEnum.Disabled, "Menu pauses the tray");
        await PressNamed("settings");
        await PressNamed("sound");
        Check(!_app.Save.Settings.Sound, "sound can be turned off");
        await Shot("settings");
        await PressNamed("large");
        await PressNamed("theme");
        await PressNamed("theme");
        Check(_app.Save.Settings is { LargeText: true, Appearance: Appearance.Dark }, "settings page changes the look");
        await Shot("settings-dark-large");
        await PressNamed("large");
        await PressNamed("theme");
        await PressText(Strings.Back);
        await Press(_app.Screen!.Body.GetNode<Button>("switch"));
        await Until(() => Named($"player-{ada:N}") is not null, "Switch player shows the picker");
        await Frames(3);
        await Shot("picker");
        Check(Named($"player-{cleo:N}")!.Disabled && _app.Screen.Body.FindChildren("player-*", "Button", true, false).Count(b => ((Button)b).Disabled) == 2,
            "blocked and exhausted players are visible but cannot be chosen");

        // Profile PIN.
        await PressNamed($"player-{ada:N}");
        await Until(() => Pin() is not null, "a protected player needs a PIN");
        await Shot("pin");
        await EnterPin("1357");
        await Until(() => Buttons().Any(b => b.Text == _app.FamilyText.Continue && b.Disabled), "the Family PIN does not open a profile");
        Check(_app.Client.State == FamilyClientState.SelectingProfile, "nobody plays after a wrong PIN");
        await Shot("pin-wrong");
        await Until(() => Buttons().Any(b => b.Text == _app.FamilyText.Continue && !b.Disabled), "the PIN can be tried again after the wait", 7);
        await EnterPin("4821");
        await Until(() => _app.Client.CurrentProfile?.Id == ada && Named("switch") is not null, "the right PIN starts the player");
        Check(_app.Save.Settings.Sound && _app.Save.Rounds.Count == 0, "the second player has their own save and settings");

        // Achievements and frames belong to one player.
        _app.PlayTray(Trays.All[0].Id);
        await PlayRound(0);
        await Tap(_game.Hud.MenuButton);
        await Shot("reward");
        Check(_app.Save.Achievements.SequenceEqual(["toy-tray"]) && _app.Save.EquippedFrame is null, "clearing a tray earns a frame without equipping it");
        await PressText(_app.FrameText.Equip);
        Check(_app.Save.EquippedFrame == "beads" && Named("switch") is not null, "the frame can be equipped");
        await PressNamed("awards");
        await Shot("awards");
        await PressText(Strings.Back);
        await Shot("menu-player");
        await PressNamed("about");
        await Shot("about");
        await PressText(Strings.Back);

        // The background: nothing runs, everything is saved, and a protected player locks.
        await Edit(ada, p => p with { AutoLock = AutoLockDelay.Immediately });
        await _app.Client.CheckpointAsync();
        _app.PlayTray(Trays.All[0].Id);
        await Frames(3);
        _app.SetForeground(false);
        Check(_game.ProcessMode == ProcessModeEnum.Disabled, "play stops in the background");
        await Until(() => _app.Client.State == FamilyClientState.Locked, "a protected player locks in the background");
        _app.SetForeground(true);
        await Until(() => Pin() is not null, "coming back asks for the PIN");
        Check(!_game.Hud.Visible, "a locked game is not visible");
        await PressText(_app.FamilyText.SwitchPlayer);

        // Extra time needs the Family PIN.
        await Until(() => Named($"add-time-{cleo:N}") is not null, "a player without time can ask for more");
        await PressNamed($"add-time-{cleo:N}");
        await Shot("extend");
        await EnterPin("4821");
        await Until(() => Buttons().Any(b => b.Text == _app.FamilyText.AddTime && b.Disabled), "a profile PIN does not add time");
        Screen.KeyboardHeight = () => GetWindow().Size.Y / 2;
        await Frames(6);
        Check(Pin()!.GetGlobalRect().End.Y <= GetViewport().GetVisibleRect().Size.Y / 2, "the PIN stays above the on-screen keyboard");
        await Shot("extend-keyboard");
        Screen.KeyboardHeight = () => 0;
        await Until(() => Buttons().Any(b => b.Text == _app.FamilyText.AddTime && !b.Disabled), "the Family PIN can be tried again", 7);
        await Press(Buttons().First(b => b.Text == "+5 min"));
        Pin()!.Edit(); // choosing an amount moved the focus
        await EnterPin("1357");
        await Until(() => Named($"player-{cleo:N}") is { Disabled: false }, "the Family PIN adds time");
        await PressNamed($"player-{cleo:N}");
        await Until(() => _app.Client.CurrentProfile?.Id == cleo && _app.IsWarningShown, "a session with five minutes left shows the notice");
        _app.PlayTray(Trays.All[1].Id);
        await Frames(5);
        await Shot("warning");
        Check(_app.IsWarningShown && !_game.Pointer.IsBlocked(Center), "the notice leaves the tray free");
        await MouseSwipe(new Vector2(0, -60));
        Check(Session.Started, "the notice does not pause the game");

        // A parent turns the game off during play.
        await Edit(cleo, p => p with { Games = new System.Collections.Generic.Dictionary<string, GamePolicy> { [App.GameId] = new(true, WeeklyAllowance.Unlimited) } });
        await Until(() => _app.Client.State == FamilyClientState.SelectingProfile && Named($"player-{ben:N}") is not null, "blocking the game ends the session", 8);
        Check(!_game.Hud.Visible && _game.ProcessMode == ProcessModeEnum.Disabled && !_app.IsWarningShown, "play stops when the session ends");
        await Shot("blocked");

        // Back to the first player, exactly where they were.
        await PressNamed($"player-{first:N}");
        await Until(() => _app.Client.CurrentProfile?.Id == first && Named("switch") is not null, "the first player can continue");
        Check(!_app.Save.Settings.Sound && _app.HasRound(Trays.All[0].Id), "their settings and round are still there");
        _app.PlayTray(Trays.All[0].Id);
        await Frames(2);
        Check(Vec2.Distance(hole, Session.HolePosition) < 0.01f && Session.CollectedCount == count && count > 0, $"the round continues with {count} toys collected");
        foreach (var size in new Vector2I[] { new(360, 780), new(844, 390) })
        {
            GetWindow().Size = size;
            await Frames(8);
            _app.OpenMenu();
            await Frames(3);
            await Shot($"menu-{size.X}x{size.Y}");
            var play = Buttons().First();
            Check(play.GetGlobalRect().Size.Y * GetWindow().Size.Y / GetViewport().GetVisibleRect().Size.Y >= 42 &&
                GetViewport().GetVisibleRect().Encloses(play.GetGlobalRect()), $"menu buttons are finger-sized at {size.X}x{size.Y}");
        }
        GetWindow().Size = new Vector2I(540, 960);
        await Frames(8);
        _app.PlayTray(Trays.All[0].Id);
        await Restart();
    }

    private Button[] Buttons() => _app.Screen?.Body.FindChildren("*", "Button", true, false).Cast<Button>().ToArray() ?? [];
    private Button? Named(string name) => _app.Screen?.Body.FindChild(name, true, false) as Button;
    private LineEdit? Pin() => _app.Screen?.Body.FindChildren("*", "LineEdit", true, false).Cast<LineEdit>().FirstOrDefault();
    private Task PressNamed(string name) => Press(Named(name) ?? throw new InvalidOperationException($"no button '{name}'"));
    private Task PressText(string text) => Press(Buttons().First(b => b.Text == text));

    private async Task Press(Button button)
    {
        button.GrabFocus(); // scrolls it into view
        await Frames(3);
        await Tap(button);
        await Frames(3);
    }

    private async Task EnterPin(string pin)
    {
        // Real key presses, without touching the field first: it has to be ready for typing.
        foreach (var key in pin.Select(digit => (Key)digit).Append(Key.Enter))
            foreach (var pressed in new[] { true, false })
            {
                Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = key == Key.Enter ? 0 : (long)key, Pressed = pressed });
                await Frames(1);
            }
        await Frames(3);
    }

    // Real time, because the client does not follow the engine's clock.
    private async Task Until(Func<bool> done, string what, double seconds = 5)
    {
        if (OS.HasFeature("mobile"))
            seconds *= 10; // simulators and emulators are slow
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!done() && clock.Elapsed.TotalSeconds < seconds)
            await Frames(1);
        Check(done(), what);
    }

    private async Task PointerChecks()
    {
        var swipe = new Vector2(-60, -50);

        await MouseSwipe(swipe);
        var byMouse = Session.HolePosition;
        Check(byMouse != Start, "mouse drag moves the hole");
        await Frames(20);
        Check(byMouse == Session.HolePosition, "hole stays put after release");

        await Restart();
        Touch(0, Center, true);
        for (var i = 1; i <= 10; i++) { DragTouch(0, Center + swipe * i / 10, swipe / 10); await Frames(1); }
        await Frames(20);
        Touch(0, Center + swipe, false);
        await Frames(2);
        Check(Vec2.Distance(byMouse, Session.HolePosition) < 0.01f, "touch and mouse drags match");

        await Restart();
        Touch(0, Center, true);
        Touch(1, Center + new Vector2(80, 0), true);
        DragTouch(1, Center + new Vector2(-80, -80), new Vector2(-160, -80));
        await Frames(10);
        Check(Session.HolePosition == Start, "second finger is ignored");
        DragTouch(0, Center + new Vector2(0, -30), new Vector2(0, -30));
        await Frames(10);
        Check(Session.HolePosition != Start, "first finger still steers");
        Touch(0, Center, false);
        DragTouch(1, Center, new Vector2(80, 80));
        var held = Session.HolePosition;
        await Frames(10);
        Check(held == Session.HolePosition, "leftover finger does not take over");
        Touch(1, Center, false);

        await Restart();
        Touch(0, Center, true);
        _game.Pointer.IgnoresFocus = false;
        _game.Pointer.Notification((int)NotificationApplicationFocusOut);
        _game.Pointer.IgnoresFocus = true;
        DragTouch(0, Center + swipe, swipe);
        await Frames(10);
        Check(!_game.Pointer.IsActive && Session.HolePosition == Start, "focus loss cancels the drag");
        Touch(0, Center, false);

        var button = _game.Hud.RestartButton.GetGlobalRect().GetCenter();
        Mouse(button, true);
        MoveMouse(button + new Vector2(-40, 60), new Vector2(-40, 60));
        await Frames(10);
        Check(Session.HolePosition == Start, "dragging off a button does not move the hole");
        Mouse(button + new Vector2(-40, 60), false);
        await Frames(2);

        await MouseSwipe(swipe);
        Touch(0, button, true);
        await Frames(2);
        Touch(0, button, false);
        await Frames(3);
        Check(Session.HolePosition == Start && !Session.Started, "tapping Restart restarts");

        await MouseSwipe(swipe);
        for (var i = 0; i < 3; i++) await Restart();
        Check(Session.HolePosition == Start && Session.CollectedCount == 0, "three quick restarts are clean");

        foreach (var pressed in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.Left, Pressed = pressed });
            await Frames(10);
        }
        Check(Session.HolePosition.X < Start.X - 0.5f, "arrow keys move the hole");
        await Restart();
    }

    private async Task ResizeChecks()
    {
        var window = GetWindow();
        var original = window.Size;
        foreach (var size in new Vector2I[] { new(1280, 720), new(1000, 1000), new(360, 780), new(844, 390) })
        {
            window.Size = size;
            await Frames(8);
            var area = _game.Hud.PlayArea.Grow(0.5f);
            var fits = true;
            foreach (var x in new[] { -6.6f, 6.6f })
                foreach (var z in new[] { -8.6f, 8.6f })
                    fits &= area.HasPoint(_game.Camera.UnprojectPosition(new Vector3(x, 0, z)));
            Check(fits, $"tray fits the play area at {size.X}x{size.Y} (window reports {window.Size})");
            var point = new Vector3(3, 0, 4);
            var error = _game.Camera.ToGround(_game.Camera.UnprojectPosition(point)).DistanceTo(point);
            Check(error < 0.005f, // under a tenth of a pixel at the smallest size
                $"screen/ground mapping holds at {size.X}x{size.Y} (error {error:0.000000} units)");
            await MouseSwipe(new Vector2(0, -40));
            Check(Session.HolePosition.Y < Start.Y - 0.3f, $"drag works at {size.X}x{size.Y}");
            await Shot($"resize-{size.X}x{size.Y}");
            await Restart();
        }
        window.Size = original;
        await Frames(8);
    }

    private async Task PlayRound(int round)
    {
        var total = Session.Toys.Count;
        var finger = Center;
        var drainShot = false;
        Mouse(finger, true);
        while (!Session.IsCleared && Session.Elapsed < 120)
        {
            var goal = Session.Toys.Where(t => t.State == ToyState.Idle && t.IsOnFloor && Rules.Fits(Session.Radius, t.Placement.Type.FitRadius))
                .MinBy(t => Vec2.Distance(t.Position, Session.HolePosition));
            if (goal is not null)
            {
                var step = goal.Position - Session.HolePosition;
                if (step.Length() > 0.1f)
                    step = Vec2.Normalize(step) * 0.1f;
                var from = _game.Camera.UnprojectPosition(Vector3.Zero);
                var pixels = _game.Camera.UnprojectPosition(new Vector3(step.X, 0, step.Y)) - from;
                MoveMouse(finger += pixels, pixels);
            }
            if (round == 1 && total != 36 && !drainShot && Session.Toys.Any(t => t.State == ToyState.Consuming && t.Placement.Type.Id == "spool"))
            {
                drainShot = true;
                await Shot("stack-spool-drain");
            }
            var before = Session.CollectedCount;
            await Frames(1);
            if (round == 1 && total == 36 && before != Session.CollectedCount && Session.CollectedCount is 5 or 20 or 32)
                await Shot($"collected-{Session.CollectedCount}");
            if (round == 1 && total == 36 && Session.Toys.Any(t => t.State == ToyState.Consuming && t.Progress is > 0.4f and < 0.5f && t.Placement.Id is "bead-4" or "block-3" or "spool-2"))
                await Shot($"swallow-{Session.CollectedCount}");
        }
        Mouse(finger, false);
        await Frames(5);
        Check(Session.IsCleared && _game.Hud.CountText == $"Collected {total} / {total}", $"round {round}: all {total} collected in {Session.Elapsed:0.0} s");
        Check(_game.Hud.IsClearedShown, $"round {round}: completion panel shown");
        Check(_game.GetNode("Toys").GetChildren().Cast<Node3D>().All(n => !n.Visible), $"round {round}: no toys left visible");
        if (round == 1 && total == 36)
        {
            await Shot("cleared");
            if (_shots is not null)
                await CornerShots();
        }

        var again = _game.Hud.PlayAgainButton.GetGlobalRect().GetCenter();
        Mouse(again, true);
        await Frames(2);
        Mouse(again, false);
        await Frames(3);
        Check(!_game.Hud.IsClearedShown && Session.CollectedCount == 0 && Session.HolePosition == Start, $"round {round}: Play again resets");
        Check(_game.GetNode("Toys").GetChildren().Cast<Node3D>().All(n => n.Visible && n.Scale.IsEqualApprox(Vector3.One)), $"round {round}: toys are back");
    }

    private async Task StackChecks()
    {
        while (_game.Hud.TrayButton.Text != "Tray 2")
            await Tap(_game.Hud.TrayButton);
        await Frames(3);
        Check(Session.Toys.Any(t => t.Elevation > 0), "Tray button opens the stacked tray");
        await Shot("stack-start");

        // Straight under a bead tower.
        var tower = Session.Toys.Where(t => t.Placement.Id.StartsWith("beads-4/")).ToArray();
        await Steer(tower[0].Position, 200, "stack-drain", () => tower.Count(t => t.State != ToyState.Idle) == 2);
        await Frames(120);
        Check(tower.All(t => t.State == ToyState.Collected), "going straight under swallows the whole stack");

        // Stop with the opening clipping the edge of the next one.
        await Restart();
        tower = Session.Toys.Where(t => t.Placement.Id.StartsWith("beads-3/")).ToArray();
        await Steer(tower[0].Position + new Vec2(0, 0.65f), 150, "stack-topple", () => tower.Any(t => t.Lean > 0.3f));
        await Frames(120);
        Check(tower.All(t => t.State == ToyState.Collected || t.IsOnFloor), "clipping the edge collapses the stack");
        await Restart();

        for (var round = 1; round <= 3; round++)
            await PlayRound(round);

        // A big tower, brushed by an opening that has already grown.
        await MouseSwipe(new Vector2(0, -20));
        while (Session.Radius < 0.88f && Session.Elapsed < 60)
        {
            var bead = Session.Toys.Where(t => t.State == ToyState.Idle && t.IsOnFloor && t.Placement.Type.Id == "bead")
                .MinBy(t => Vec2.Distance(t.Position, Session.HolePosition));
            if (bead is not null)
                Session.Drag((bead.Position - Session.HolePosition) * 0.2f);
            await Frames(1);
        }
        tower = Session.Toys.Where(t => t.Placement.Id.StartsWith("blocks-3/")).ToArray();
        await Steer(tower[0].Position + new Vec2(1, 2), 120, "", null);
        await Steer(tower[0].Position + new Vec2(0.95f, 0.1f), 36, "", null);
        for (var i = 1; i <= 8; i++)
        {
            await Shot($"fall-{i}");
            await Frames(6);
        }
        await Steer(tower[0].Position + new Vec2(0.95f, 0.1f), 1, "stack-big-topple", () => tower.Count(t => t.Lean > 0.3f) >= 2);
        await Frames(90);
        await Shot("stack-toppled");
        await Restart();

        foreach (var size in new Vector2I[] { new(360, 780), new(844, 390) })
        {
            GetWindow().Size = size;
            await Frames(8);
            var area = _game.Hud.PlayArea.Grow(0.5f);
            Check(Session.Toys.All(t => area.HasPoint(_game.Camera.UnprojectPosition(new Vector3(t.Position.X, t.Top, t.Position.Y)))),
                $"towers fit the play area at {size.X}x{size.Y}");
            await Shot($"stack-{size.X}x{size.Y}");
        }

        while (_game.Hud.TrayButton.Text != "Tray 1")
            await Tap(_game.Hud.TrayButton);
        Check(Session.Toys.Count == 36 && _game.Hud.TrayButton.Text == "Tray 1", "Tray button returns to the first tray");
    }

    private async Task ExploreChecks()
    {
        while (_game.Hud.TrayButton.Text != "Tray 3")
            await Tap(_game.Hud.TrayButton);
        await Frames(3);
        await Shot("explore-start");
        var start = Session.HolePosition;
        bool HoleOnScreen() => _game.Hud.PlayArea.HasPoint(_game.Camera.UnprojectPosition(new Vector3(Session.HolePosition.X, 0, Session.HolePosition.Y)));

        // One pull, held, has to carry the hole well beyond the first screen.
        Mouse(Center, true);
        var pull = new Vector2(-Guide.StickLength, 0);
        MoveMouse(Center + pull / 2, pull / 2);
        await Frames(60);
        var gentle = start.X - Session.HolePosition.X;
        Check(gentle is > 1.5f and < 4, $"half a pull moves gently ({gentle:0.0} units in a second)");
        await Restart();
        Mouse(Center, false);
        Mouse(Center, true);
        for (var i = 1; i <= 5; i++) { MoveMouse(Center + pull * i / 5, pull / 5); await Frames(1); }
        var visible = true;
        for (var i = 0; i < 180; i++) { await Frames(1); visible &= HoleOnScreen(); }
        await Shot("explore-pull");
        Check(start.X - Session.HolePosition.X > 20, "holding the stick keeps the hole moving");
        Check(visible, "camera keeps the hole on screen");
        for (var i = 1; i <= 10; i++) { MoveMouse(Center + pull * (10 - 2 * i) / 10, -pull / 5); await Frames(1); }
        var turned = Session.HolePosition.X;
        await Frames(10);
        Check(Session.HolePosition.X > turned, "pulling back turns around at once");
        Mouse(Center, false);
        await Frames(2);
        var held = Session.HolePosition;
        await Frames(20);
        Check(held == Session.HolePosition, "letting go stops the hole");
        await Restart();
        Check(Session.HolePosition == start, "Restart returns to the start of the map");

        // Every edge and corner.
        foreach (var x in new[] { -99, 99 })
            foreach (var z in new[] { -99, 99 })
            {
                for (var i = 0; i < 400; i++)
                {
                    Session.Drag(new Vec2(x, z) - Session.HolePosition);
                    await Frames(1);
                }
                Check(HoleOnScreen(), $"hole visible in corner {Math.Sign(x)},{Math.Sign(z)}");
                await Shot($"explore-corner{(x < 0 ? "-left" : "-right")}{(z < 0 ? "-far" : "-near")}");
            }
        await Restart();

        // Play it through, looking at how the view changes as the hole grows.
        var shotAt = 0;
        var arrows = 0;
        var swallowed = "";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var frames = 0;
        while (!Session.IsCleared && Session.Elapsed < 600)
        {
            var goal = Session.Toys.Where(t => t.State == ToyState.Idle && t.IsOnFloor && Rules.Fits(Session.Radius, t.Placement.Type.FitRadius))
                .MinBy(t => Vec2.Distance(t.Position, Session.HolePosition));
            if (goal is not null)
            {
                var step = goal.Position - Session.HolePosition;
                Session.Drag(step.Length() > 0.17f ? Vec2.Normalize(step) * 0.17f : step);
            }
            await Frames(1);
            frames++;
            arrows += _game.Hud.Guide.IsArrowShown ? 1 : 0;
            if (Session.CollectedCount >= shotAt)
            {
                await Shot($"explore-{shotAt:000}");
                shotAt += 70;
            }
            var big = Session.Toys.FirstOrDefault(t => t.State == ToyState.Consuming && t.Progress > 0.45f && t.Placement.Type.Id is "house" or "ball" or "carousel" or "castle");
            if (big is not null && !swallowed.Contains(big.Placement.Type.Id))
            {
                swallowed += big.Placement.Type.Id;
                await Shot($"explore-swallow-{big.Placement.Type.Id}");
            }
        }
        GD.Print($"      {clock.Elapsed.TotalMilliseconds / frames:0.00} ms per frame, arrow shown {100 * arrows / frames}% of the time");
        await Frames(30);
        Check(Session.IsCleared && _game.Hud.IsClearedShown, $"all {Session.Toys.Count} toys on the map collected in {Session.Elapsed:0} s");
        Check(arrows > 0, "arrow points the way when nothing on screen fits");
        await Restart();

        foreach (var size in new Vector2I[] { new(360, 780), new(844, 390) })
        {
            GetWindow().Size = size;
            await Frames(10);
            Check(HoleOnScreen(), $"hole visible at {size.X}x{size.Y}");
            await Shot($"explore-{size.X}x{size.Y}");
        }
        await Tap(_game.Hud.TrayButton);
        Check(Session.Toys.Count == 36, $"Tray button returns to the first tray (mouse at {GetViewport().GetMousePosition()}, button {_game.Hud.TrayButton.GetGlobalRect()}, focused {GetWindow().HasFocus()})");
    }

    private async Task Steer(Vec2 goal, int frames, string shot, Func<bool>? shootWhen)
    {
        var taken = false;
        for (var i = 0; i < frames; i++)
        {
            var step = goal - Session.HolePosition;
            Session.Drag(step.Length() > 0.06f ? Vec2.Normalize(step) * 0.06f : step);
            await Frames(1);
            if (!taken && shootWhen?.Invoke() == true)
            {
                taken = true;
                await Shot(shot);
            }
        }
        if (shootWhen is not null)
            Check(taken, $"{shot}: seen in motion");
    }

    private async Task Tap(Button button)
    {
        var at = button.GetGlobalRect().GetCenter();
        Mouse(at, true);
        await Frames(2);
        Mouse(at, false);
        await Frames(2);
    }

    // The full-size opening pressed into each corner, where frame and well could overlap.
    private async Task CornerShots()
    {
        foreach (var x in new[] { -4.5f, 4.5f })
            foreach (var z in new[] { -6.5f, 6.5f })
            {
                _game.SetProcess(false);
                _game.GetNode<TrayView>("Tray").ShowHole(new Vec2(x, z), 1.5f);
                await Frames(2);
                await Shot($"corner{(x < 0 ? "-left" : "-right")}{(z < 0 ? "-far" : "-near")}");
                _game.SetProcess(true);
            }
    }

    private static Vec2 Start => new(0, 7);

    private async Task Restart()
    {
        _game.Hud.RestartButton.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
    }

    private async Task MouseSwipe(Vector2 swipe)
    {
        Mouse(Center, true);
        for (var i = 1; i <= 10; i++) { MoveMouse(Center + swipe * i / 10, swipe / 10); await Frames(1); }
        await Frames(20);
        Mouse(Center + swipe, false);
        await Frames(2);
    }

    // Pushed at the viewport in canvas coordinates, following the same route as real events from there on.
    private void Push(InputEvent e) => GetViewport().PushInput(e, true);

    private void Mouse(Vector2 at, bool pressed) => Push(new InputEventMouseButton
    {
        ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at,
        ButtonMask = pressed ? MouseButtonMask.Left : 0,
    });

    private void MoveMouse(Vector2 at, Vector2 relative) => Push(new InputEventMouseMotion
    {
        Position = at, GlobalPosition = at, Relative = relative, ButtonMask = MouseButtonMask.Left,
    });

    private void Touch(int index, Vector2 at, bool pressed)
    {
        Push(new InputEventScreenTouch { Index = index, Position = at, Pressed = pressed });
        if (index == 0) // what the engine does for real touches when emulating a mouse
            Push(new InputEventMouseButton
            {
                Device = (int)InputEvent.DeviceIdEmulation, ButtonIndex = MouseButton.Left, Pressed = pressed,
                Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0,
            });
    }

    private void DragTouch(int index, Vector2 at, Vector2 relative) =>
        Push(new InputEventScreenDrag { Index = index, Position = at, Relative = relative });

    private async Task Frames(int count)
    {
        for (var i = 0; i < count; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task Shot(string name)
    {
        if (_shots is null || DisplayServer.GetName() == "headless")
            return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{_shots}/{name}.png");
    }

    private void Check(bool ok, string what)
    {
        if (!ok)
            _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}");
    }
}
