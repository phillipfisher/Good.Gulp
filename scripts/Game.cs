using System.Collections.Generic;
using System.Linq;
using Godot;
using GoodGulp.Core;
using Vec2 = System.Numerics.Vector2;

namespace GoodGulp;

/// <summary>Wires input into the session and draws the session's state each frame.</summary>
public partial class Game : Node3D
{
    private static readonly string[] BoardPaths =
    {
        "res://assets/poc/toy-tray.json",
        "res://assets/poc/stack-tray.json",
    };

    private readonly List<ToyView> _toys = new();
    private readonly Dictionary<string, StandardMaterial3D> _paleMaterials = new();
    private TrayView _tray = null!;
    private PlopPlayer _plops = null!;
    private BoardData _board = null!;
    private int _boardIndex;

    public GulpSession Session { get; private set; } = null!;
    public TrayCamera Camera { get; private set; } = null!;
    public PointerInput Pointer { get; private set; } = null!;
    public Hud Hud { get; private set; } = null!;

    public override void _Ready()
    {
        _board = BoardData.Parse(FileAccess.GetFileAsString(BoardPaths[0]));
        Color Palette(string name) => Color.FromHtml(_board.Palette[name]);

        Camera = GetNode<TrayCamera>("Camera");
        Pointer = GetNode<PointerInput>("PointerInput");
        Hud = GetNode<Hud>("Hud");
        _tray = GetNode<TrayView>("Tray");
        _plops = GetNode<PlopPlayer>("Plops");

        GetNode<WorldEnvironment>("Environment").Environment.BackgroundColor = Palette("background");
        _tray.Build(_board.Width, _board.Depth, Palette("tray"), Palette("frame"), Palette("hole"), Palette("rim"));
        Hud.Build(Palette("text"), Palette("tray"), Palette("rim"));

        Pointer.Dragged += OnDragged;
        Pointer.Released += () => Session.Stop();
        Pointer.IsBlocked = Hud.IsOverControl;
        Hud.RestartPressed += Restart;
        Hud.SoundToggled += on => _plops.Enabled = on;
        Hud.NextTrayPressed += () => LoadBoard((_boardIndex + 1) % BoardPaths.Length);

        LoadBoard(0);
        GetViewport().SizeChanged += FitView;

        if (OS.IsDebugBuild())
            SelfTest.StartIfRequested(this);
    }

    public override void _Process(double delta)
    {
        Session.Step((float)delta, KeyDirection());
        _tray.ShowHole(Session.HolePosition, Session.Radius);
        foreach (var toy in _toys)
            toy.Refresh(Session.HolePosition);
    }

    // Every board shares the first one's size and palette; only toys, growth and camera tilt differ.
    private void LoadBoard(int index)
    {
        _boardIndex = index;
        _board = BoardData.Parse(FileAccess.GetFileAsString(BoardPaths[index]));
        Session = new GulpSession(_board);
        Session.ToySwallowed += toy => _plops.Play(toy.Placement.Type.Weight);
        Session.ToyCollected += _ => ShowCount();
        Session.Cleared += () => Hud.ShowCleared(Session.Elapsed);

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

        _tray.ShowRimThroughToys = _board.Toys.Any(toy => toy.Elevation > 0);
        Hud.ShowTray(index + 1);
        FitView();
        Restart();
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
    }

    private void ShowCount() => Hud.ShowCount(Session.CollectedCount, Session.Toys.Count);

    private void OnDragged(Vector2 from, Vector2 to)
    {
        var delta = Camera.ToGround(to) - Camera.ToGround(from);
        Session.Drag(new Vec2(delta.X, delta.Z));
    }

    private void FitView()
    {
        Hud.Fit();
        Camera.Fit(Hud.PlayArea, _board.CameraTilt, _board.Toys);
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
