using System.Collections.Generic;
using Godot;
using GoodGulp.Core;
using Vec2 = System.Numerics.Vector2;

namespace GoodGulp;

/// <summary>Tilted orthographic camera. Shows a whole tray inside a screen rectangle, or follows the opening around a larger board.</summary>
public partial class TrayCamera : Camera3D
{
    private const float Distance = 30;
    private const float Margin = 0.25f;
    private const float FollowTime = 0.12f;
    private const float ZoomTime = 0.6f;

    // Outer corners of the tray including its frame, with room for a toy at the back.
    private static readonly Vector3 Min = new(-6 - TrayView.FrameWidth, -TrayView.WellDepth, -8 - TrayView.FrameWidth);
    private static readonly Vector3 Max = new(6 + TrayView.FrameWidth, 0.85f, 8 + TrayView.FrameWidth);

    private Vector2 _focus;
    private float _unitsPerPixel;

    /// <summary>Fits the tray, and any toys that stand taller than it, into the given screen area.</summary>
    public void Fit(Rect2 area, float tiltDegrees, IReadOnlyList<ToyPlacement> toys)
    {
        var (up, back) = Axes(tiltDegrees);

        // Extents of the tray along the screen axes. X is symmetric.
        var low = up.Y * Min.Y + up.Z * Max.Z;
        var high = up.Y * Max.Y + up.Z * Min.Z;
        foreach (var toy in toys)
            high = Mathf.Max(high, up.Y * (toy.Elevation + toy.Type.Height) + up.Z * (toy.Position.Y - toy.Type.BodyRadius));
        var width = Max.X - Min.X + 2 * Margin;
        var height = high - low + 2 * Margin;

        Place(area, Mathf.Max(width / area.Size.X, height / area.Size.Y), up * (low + high) / 2, up, back);
    }

    /// <summary>Follows the opening, stopping at the board's edges and moving back as it grows. Zero time snaps into place.</summary>
    public void Follow(Rect2 area, BoardData board, Vec2 hole, float radius, float delta)
    {
        var (up, back) = Axes(board.CameraTilt);
        var view = board.Follow!.View + board.Follow.PerRadius * (radius - board.InitialRadius);
        var unitsPerPixel = view / Mathf.Min(area.Size.X, area.Size.Y);

        // Half of the floor that is visible, less what may show beyond the edge of the board.
        var seen = area.Size / 2 * unitsPerPixel;
        var limit = new Vector2(
            Mathf.Max(0, board.Width / 2 + TrayView.FrameWidth + Margin - seen.X),
            Mathf.Max(0, board.Depth / 2 + TrayView.FrameWidth + 1 - seen.Y / -up.Z));
        var goal = new Vector2(hole.X, hole.Y).Clamp(-limit, limit);

        var snap = delta <= 0;
        _focus = snap ? goal : goal + (_focus - goal) * Mathf.Exp(-delta / FollowTime);
        _unitsPerPixel = snap ? unitsPerPixel : unitsPerPixel + (_unitsPerPixel - unitsPerPixel) * Mathf.Exp(-delta / ZoomTime);
        Place(area, _unitsPerPixel, new Vector3(_focus.X, 0, _focus.Y), up, back);
    }

    private static (Vector3 Up, Vector3 Back) Axes(float tiltDegrees)
    {
        var tilt = Mathf.DegToRad(tiltDegrees);
        return (new Vector3(0, Mathf.Cos(tilt), -Mathf.Sin(tilt)), new Vector3(0, Mathf.Sin(tilt), Mathf.Cos(tilt)));
    }

    // Puts a world point at the center of the screen area.
    private void Place(Rect2 area, float unitsPerPixel, Vector3 focus, Vector3 up, Vector3 back)
    {
        var screen = GetViewport().GetVisibleRect().Size;
        var offset = (area.GetCenter() - screen / 2) * unitsPerPixel;
        KeepAspect = KeepAspectEnum.Height;
        Size = unitsPerPixel * screen.Y;
        Basis = new Basis(Vector3.Right, up, back);
        Position = focus + back * Distance + up * offset.Y + Vector3.Left * offset.X;
    }

    /// <summary>Where a screen point meets the floor plane.</summary>
    public Vector3 ToGround(Vector2 screenPoint)
    {
        var origin = ProjectRayOrigin(screenPoint);
        var direction = ProjectRayNormal(screenPoint);
        return origin - direction * (origin.Y / direction.Y);
    }
}
