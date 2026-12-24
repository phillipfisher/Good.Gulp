using Godot;
using GoodGulp.Core;
using Vec2 = System.Numerics.Vector2;

namespace GoodGulp;

/// <summary>Poses one toy's supplied scene from its model, including the swallow animation.</summary>
public sealed class ToyView
{
    private const float SinkDepth = TrayView.WellDepth + 0.7f; // ends hidden below the well's floor
    private const float EndScale = 0.45f;
    private const float TiltRadians = 1.0f;

    private readonly ToyModel _toy;
    private readonly Node3D _node;

    public ToyView(ToyModel toy, Node3D node) => (_toy, _node) = (toy, node);

    public void Refresh(Vec2 hole)
    {
        _node.Visible = _toy.State != ToyState.Collected;
        if (!_node.Visible)
            return;

        // Slide over the opening first, then accelerate downward while tipping and shrinking.
        var p = _toy.Progress;
        var slide = Mathf.SmoothStep(0, 1, Mathf.Min(1, p * 1.6f));
        var ground = Vec2.Lerp(_toy.Position, hole, slide);
        var inward = hole - _toy.Position;
        var axis = inward.LengthSquared() > 0.0001f
            ? new Vector3(inward.Y, 0, -inward.X).Normalized()
            : Vector3.Right;

        var lean = _toy.LeanDirection;
        var tumble = _toy.Lean > 0.001f
            ? new Basis(new Vector3(lean.Y, 0, -lean.X).Normalized(), _toy.Lean)
            : Basis.Identity;
        var basis = (new Basis(axis, p * TiltRadians) * tumble).Scaled(Vector3.One * Mathf.Lerp(1, EndScale, p));
        _node.Transform = new Transform3D(basis, new Vector3(ground.X, _toy.Elevation - SinkDepth * p * p, ground.Y));
    }
}
