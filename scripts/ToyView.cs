using Godot;
using GoodGulp.Core;
using Vec2 = System.Numerics.Vector2;

namespace GoodGulp;

/// <summary>Poses one toy's supplied scene from its model, including the swallow animation.</summary>
public sealed class ToyView
{
    private const float EndScale = 0.45f;
    private const float TiltRadians = 1.0f;

    private readonly ToyModel _toy;
    private readonly Node3D _node;
    private (Vec2, float, float) _shown = (default, float.NaN, 0);

    public ToyView(ToyModel toy, Node3D node) => (_toy, _node) = (toy, node);

    public void Refresh(Vec2 hole, float radius)
    {
        // Large boards hold hundreds of toys that are not moving.
        var visible = _toy.State != ToyState.Collected;
        if (_node.Visible != visible)
            _node.Visible = visible;
        var pose = (_toy.Position, _toy.Elevation, _toy.Lean);
        if (!visible || (_toy.State == ToyState.Idle && pose == _shown))
            return;
        _shown = _toy.State == ToyState.Idle ? pose : (default, float.NaN, 0);

        // Slide over the opening first, then accelerate downward while tipping and shrinking.
        var p = _toy.Progress;
        var slide = Mathf.SmoothStep(0, 1, Mathf.Min(1, p * 1.6f));
        var ground = Vec2.Lerp(_toy.Position, hole, slide);
        var inward = hole - _toy.Position;
        var axis = inward.LengthSquared() > 0.0001f
            ? new Vector3(inward.Y, 0, -inward.X).Normalized()
            : Vector3.Right;

        var type = _toy.Placement.Type;
        var middle = Vector3.Up * type.Height / 2;
        var tumble = Basis.Identity;
        var lift = 0f;
        if (_toy.Lean != 0)
        {
            var lean = _toy.LeanDirection;
            tumble = new Basis(new Vector3(lean.Y, 0, -lean.X).Normalized(), _toy.Lean);
            // Turn about the middle; near the floor, rise just enough that no edge sinks into it.
            if (type.Height < 2 * type.BodyRadius)
                lift = Mathf.Max(0, Mathf.Abs(Mathf.Cos(_toy.Lean)) * type.Height / 2 +
                    Mathf.Abs(Mathf.Sin(_toy.Lean)) * type.BodyRadius - type.Height / 2 - _toy.Elevation);
        }

        // Ends with its top below the well's floor.
        var top = EndScale * (Mathf.Cos(TiltRadians) * type.Height + Mathf.Sin(TiltRadians) * type.BodyRadius);
        var sink = TrayView.DepthAt(radius) + Mathf.Max(0.7f, top);
        var swallow = new Basis(axis, p * TiltRadians).Scaled(Vector3.One * Mathf.Lerp(1, EndScale, p));
        var pivot = middle - tumble * middle + Vector3.Up * lift * (1 - p);
        _node.Transform = new Transform3D(swallow * tumble,
            new Vector3(ground.X, _toy.Elevation - sink * p * p, ground.Y) + swallow * pivot);
    }
}
