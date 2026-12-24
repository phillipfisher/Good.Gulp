using System.Collections.Generic;
using Godot;
using GoodGulp.Core;
using Vec2 = System.Numerics.Vector2;

namespace GoodGulp;

/// <summary>Wires input into the session and draws the session's state each frame.</summary>
public partial class Game : Node3D
{
    private const string BoardPath = "res://assets/poc/toy-tray.json";

    private readonly List<ToyView> _toys = new();
    private TrayView _tray = null!;

    public GulpSession Session { get; private set; } = null!;
    public TrayCamera Camera { get; private set; } = null!;
    public PointerInput Pointer { get; private set; } = null!;
    public Hud Hud { get; private set; } = null!;

    public override void _Ready()
    {
        var board = BoardData.Parse(FileAccess.GetFileAsString(BoardPath));
        Color Palette(string name) => Color.FromHtml(board.Palette[name]);

        Session = new GulpSession(board);
        Camera = GetNode<TrayCamera>("Camera");
        Pointer = GetNode<PointerInput>("PointerInput");
        Hud = GetNode<Hud>("Hud");
        _tray = GetNode<TrayView>("Tray");
        var plops = GetNode<PlopPlayer>("Plops");

        GetNode<WorldEnvironment>("Environment").Environment.BackgroundColor = Palette("background");
        _tray.Build(board.Width, board.Depth, Palette("tray"), Palette("frame"), Palette("hole"), Palette("rim"));
        Hud.Build(Palette("text"), Palette("tray"), Palette("rim"));

        var container = GetNode<Node3D>("Toys");
        foreach (var toy in Session.Toys)
        {
            var node = GD.Load<PackedScene>(toy.Placement.Type.Scene).Instantiate<Node3D>();
            node.Name = toy.Placement.Id;
            container.AddChild(node);
            _toys.Add(new ToyView(toy, node));
        }

        Pointer.Dragged += OnDragged;
        Pointer.Released += () => Session.Stop();
        Pointer.IsBlocked = Hud.IsOverControl;
        Hud.RestartPressed += Restart;
        Hud.SoundToggled += on => plops.Enabled = on;
        Session.ToySwallowed += toy => plops.Play(toy.Placement.Type.Weight);
        Session.ToyCollected += _ => ShowCount();
        Session.Cleared += () => Hud.ShowCleared(Session.Elapsed);

        GetViewport().SizeChanged += FitView;
        FitView();
        Restart();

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
        Camera.Fit(Hud.PlayArea);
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
