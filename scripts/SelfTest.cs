using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GoodGulp.Core;
using Vec2 = System.Numerics.Vector2;

namespace GoodGulp;

/// <summary>
/// In-engine check that plays the real scene with synthetic input events (debug builds only).
/// Run: godot --headless --fixed-fps 60 --path . -- --self-test[=input|layout|play|stack|explore] [--shots=DIR]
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

    public static void StartIfRequested(Game game)
    {
        var args = OS.GetCmdlineUserArgs();
        var test = args.FirstOrDefault(a => a.Split('=')[0] == "--self-test");
        if (test is null)
            return;
        var part = test.Contains('=') ? test.Split('=')[1] : "";
        var shots = args.FirstOrDefault(a => a.StartsWith("--shots="))?["--shots=".Length..];
        game.AddChild(new SelfTest { _game = game, _shots = shots, _part = part });
    }

    public override async void _Ready()
    {
        // Real mouse movement or a window opening elsewhere must not interrupt the synthetic input.
        GetWindow().MousePassthrough = true;
        _game.Pointer.IgnoresFocus = true;
        try
        {
            await Frames(5);
            await Shot("start");
            if (_part is not ("" or "input" or "layout" or "play" or "stack" or "explore"))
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
        GD.Print(_failures == 0 ? "SELF-TEST PASSED" : $"SELF-TEST FAILED ({_failures})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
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
