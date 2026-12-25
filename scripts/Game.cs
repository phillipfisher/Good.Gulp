using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GoodGulp.Core;
using GoodGulp.Players;
using Vec2 = System.Numerics.Vector2;

namespace GoodGulp;

/// <summary>Wires input into the session and draws the session's state each frame. App decides when it runs, and for whom.</summary>
public partial class Game : Node3D
{
    private readonly List<ToyView> _toys = new();
    private readonly Dictionary<string, StandardMaterial3D> _paleMaterials = new();
    private TrayView _tray = null!;
    private PlopPlayer _plops = null!;
    private BoardData _board = null!;
    private int _boardIndex;

    // Only on boards larger than the screen.
    private const float PullDeadZone = 8;
    private const float PullSpeed = 1.2f; // relative to the arrow keys
    private const int LookInterval = 10; // frames
    private readonly HashSet<string> _found = new();
    private readonly HashSet<string> _fitting = new();
    private const ulong HapticInterval = 120; // ms, so that a run of beads does not buzz
    private bool _haptics;
    private bool _reducedMotion;
    private ulong _lastHaptic;
    private Vector2 _pull;
    private int _untilLook;

    public GulpSession Session { get; private set; } = null!;
    public TrayCamera Camera { get; private set; } = null!;
    public PointerInput Pointer { get; private set; } = null!;
    public Hud Hud { get; private set; } = null!;

    public override void _Ready()
    {
        _board = BoardData.Parse(FileAccess.GetFileAsString(Trays.All[0].Path));
        Color Palette(string name) => Color.FromHtml(_board.Palette[name]);

        Camera = GetNode<TrayCamera>("Camera");
        Pointer = GetNode<PointerInput>("PointerInput");
        Hud = GetNode<Hud>("Hud");
        _tray = GetNode<TrayView>("Tray");
        _plops = GetNode<PlopPlayer>("Plops");

        GetNode<WorldEnvironment>("Environment").Environment.BackgroundColor = Palette("background");
        Hud.Build(Palette("text"), Palette("tray"), Palette("rim"));

        Pointer.Dragged += OnDragged;
        Pointer.Released += OnReleased;
        Pointer.IsBlocked = Hud.IsOverControl;
        Hud.RestartPressed += Restart;
        Hud.NextTrayPressed += () => OpenTray(Trays.All[(_boardIndex + 1) % Trays.All.Count].Id);

        LoadBoard(0);
        GetViewport().SizeChanged += FitView;
    }

    /// <summary>A tray was cleared, in this many seconds.</summary>
    public event Action<string, float>? TrayCleared;
    public event Action? AllPlacesFound;

    /// <summary>The unfinished rounds of the current player.</summary>
    public SortedDictionary<string, SavedRound> Rounds { get; private set; } = new();

    public string Tray => Trays.All[_boardIndex].Id;

    /// <summary>Stops the clock, input and sound, for menus and while the app is in the background.</summary>
    public void SetRunning(bool running)
    {
        Pointer.Cancel();
        ProcessMode = running ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        Hud.Visible = running;
    }

    public void Apply(PlayerSettings settings, bool reducedMotion, bool dark)
    {
        _plops.Enabled = settings.Sound;
        Hud.ShowSound(settings.Sound);
        _haptics = settings.Haptics;
        _reducedMotion = Hud.Guide.ReducedMotion = reducedMotion;
        GetNode<WorldEnvironment>("Environment").Environment.BackgroundColor =
            dark ? new Color(UiPalette.Dark.Background) : Color.FromHtml(_board.Palette["background"]);
    }

    /// <summary>Replaces everything on the board with one player's rounds.</summary>
    public void Load(PlayerSave save)
    {
        Rounds = new(save.Rounds);
        Open(save.Tray);
    }

    public PlayerSave Capture(PlayerSave save)
    {
        KeepRound();
        return save with { Tray = Tray, Rounds = new(Rounds) };
    }

    /// <summary>Shows a tray and continues its unfinished round, if there is one.</summary>
    public void OpenTray(string id)
    {
        KeepRound();
        Open(id);
    }

    private void Open(string id)
    {
        LoadBoard(Trays.IndexOf(id));
        if (!Rounds.TryGetValue(id, out var round) || !Session.Restore(round.Toys))
            return;
        _found.UnionWith(round.PlacesFound);
        foreach (var toy in Session.Toys)
            if (Rules.Fits(Session.Radius, toy.Placement.Type.FitRadius))
                _fitting.Add(toy.Placement.Type.Id);
        ShowCount();
        FitView();
    }

    private void KeepRound()
    {
        if (Session.Capture() is { } round)
            Rounds[Tray] = new SavedRound(round, [.. _found]);
        else
            Rounds.Remove(Tray);
    }

    public override void _Process(double delta)
    {
        Session.Step((float)delta, _pull == Vector2.Zero ? KeyDirection() : PullDirection());
        _tray.ShowHole(Session.HolePosition, Session.Radius);
        foreach (var toy in _toys)
            toy.Refresh(Session.HolePosition, Session.Radius);

        if (_board.Follow is null)
            return;
        Camera.Follow(Hud.PlayArea, _board, Session.HolePosition, Session.Radius, _reducedMotion ? 0 : (float)delta);
        if (--_untilLook <= 0)
            LookAround();
    }

    // Announces places and sizes as they are reached, and points the way when nothing on screen fits.
    private void LookAround()
    {
        _untilLook = LookInterval;
        foreach (var mat in _board.Mats)
            if (Vec2.Distance(mat.Center, Session.HolePosition) < mat.Radius && _found.Add(mat.Name))
            {
                Hud.Guide.Say($"{mat.Name}: {_found.Count} of {_board.Mats.Count} places");
                if (_found.Count == _board.Mats.Count)
                    AllPlacesFound?.Invoke();
            }

        ToyModel? nearest = null;
        var seen = false;
        foreach (var toy in Session.Toys)
        {
            var type = toy.Placement.Type;
            if (toy.State != ToyState.Idle || !toy.IsOnFloor || !Rules.Fits(Session.Radius, type.FitRadius))
                continue;
            if (_fitting.Add(type.Id) && Session.CollectedCount > 0)
                Hud.Guide.Say($"You can swallow {type.Id}s now!");
            seen |= Hud.PlayArea.HasPoint(OnScreen(toy.Position));
            if (nearest is null || Vec2.Distance(toy.Position, Session.HolePosition) < Vec2.Distance(nearest.Position, Session.HolePosition))
                nearest = toy;
        }
        Hud.Guide.PointAt(seen || nearest is null ? null : OnScreen(nearest.Position));
    }

    private Vector2 OnScreen(Vec2 position) => Camera.UnprojectPosition(new Vector3(position.X, 0, position.Y));

    // Every board shares the first one's palette.
    private void LoadBoard(int index)
    {
        _boardIndex = index;
        _board = BoardData.Parse(FileAccess.GetFileAsString(Trays.All[index].Path));
        Session = new GulpSession(_board);
        Session.ToySwallowed += OnSwallowed;
        Session.ToyCollected += _ => ShowCount();
        Session.Cleared += () =>
        {
            Hud.ShowCleared(Session.Elapsed);
            TrayCleared?.Invoke(Tray, Session.Elapsed);
        };

        var container = GetNode<Node3D>("Toys");
        _toys.Clear();
        foreach (var old in container.GetChildren())
        {
            container.RemoveChild(old);
            old.QueueFree();
        }
        foreach (var toy in Session.Toys)
        {
            var node = GD.Load<PackedScene>(toy.Placement.Type.Scene).Instantiate<Node3D>();
            if (toy.Placement.Layer % 2 == 1)
                node.GetNode<MeshInstance3D>("Mesh").MaterialOverride = PaleMaterial(toy.Placement.Type, node);
            container.AddChild(node);
            _toys.Add(new ToyView(toy, node));
        }

        _tray.Build(_board);
        Hud.ShowTray(index + 1);
        Restart();
    }

    private void OnSwallowed(ToyModel toy)
    {
        _plops.Play(toy.Placement.Type.Weight);
        var now = Time.GetTicksMsec();
        if (!_haptics || !OS.HasFeature("mobile") || now - _lastHaptic < HapticInterval)
            return;
        _lastHaptic = now;
        Input.VibrateHandheld(toy.Placement.Type.Weight > 1 ? 25 : 12);
    }

    // Alternate layers are paler, so a stack reads as separate toys. One shared material per type.
    private Material PaleMaterial(ToyType type, Node3D node)
    {
        if (!_paleMaterials.TryGetValue(type.Id, out var pale))
        {
            pale = (StandardMaterial3D)node.GetNode<MeshInstance3D>("Mesh").Mesh.SurfaceGetMaterial(0).Duplicate();
            pale.AlbedoColor = pale.AlbedoColor.Lerp(Colors.White, 0.38f);
            _paleMaterials[type.Id] = pale;
        }
        return pale;
    }

    private void Restart()
    {
        Pointer.Cancel();
        Session.Restart();
        Hud.HideCleared();
        ShowCount();
        _found.Clear();
        _fitting.Clear();
        _untilLook = 0;
        Hud.Guide.Clear();
        FitView();
        if (_board.Follow is not null)
            Hud.Guide.Say("Hold and pull to explore");
    }

    private void ShowCount() => Hud.ShowCount(Session.CollectedCount, Session.Toys.Count);

    private void OnDragged(Vector2 from, Vector2 to)
    {
        if (_board.Follow is not null)
        {
            // The far end of the stick trails the finger, so that turning around takes effect at once.
            _pull = (_pull + to - from).LimitLength(Guide.StickLength);
            Hud.Guide.ShowStick(to, _pull);
            return;
        }
        var delta = Camera.ToGround(to) - Camera.ToGround(from);
        Session.Drag(new Vec2(delta.X, delta.Z));
    }

    private void OnReleased()
    {
        _pull = Vector2.Zero;
        Hud.Guide.ShowStick(null, _pull);
        Session.Stop();
    }

    private void FitView()
    {
        Hud.Fit();
        if (_board.Follow is null)
            Camera.Fit(Hud.PlayArea, _board.CameraTilt, _board.Toys);
        else
            Camera.Follow(Hud.PlayArea, _board, Session.HolePosition, Session.Radius, 0);
    }

    // Speed builds gently near the middle, for fine steering, and reaches the maximum at the edge of the circle.
    private Vec2 PullDirection()
    {
        var strength = Mathf.Max(0, _pull.Length() - PullDeadZone) / (Guide.StickLength - PullDeadZone);
        var steer = _pull.Normalized() * PullSpeed * Mathf.Pow(strength, 1.6f);
        return new Vec2(steer.X, steer.Y);
    }

    private static Vec2 KeyDirection()
    {
        static float Axis(Key negative, Key negativeAlt, Key positive, Key positiveAlt) =>
            (Input.IsPhysicalKeyPressed(positive) || Input.IsPhysicalKeyPressed(positiveAlt) ? 1 : 0) -
            (Input.IsPhysicalKeyPressed(negative) || Input.IsPhysicalKeyPressed(negativeAlt) ? 1 : 0);

        var direction = new Vec2(Axis(Key.A, Key.Left, Key.D, Key.Right), Axis(Key.W, Key.Up, Key.S, Key.Down));
        return direction == Vec2.Zero ? direction : Vec2.Normalize(direction);
    }
}
