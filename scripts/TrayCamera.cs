using System.Collections.Generic;
using Godot;
using GoodGulp.Core;

namespace GoodGulp;

/// <summary>Fixed, tilted orthographic camera that keeps the whole tray inside a screen rectangle.</summary>
public partial class TrayCamera : Camera3D
{
    private const float Distance = 30;
    private const float Margin = 0.25f;

    // Outer corners of the tray including its frame, with room for a toy at the back.
    private static readonly Vector3 Min = new(-6 - TrayView.FrameWidth, -TrayView.WellDepth, -8 - TrayView.FrameWidth);
    private static readonly Vector3 Max = new(6 + TrayView.FrameWidth, 0.85f, 8 + TrayView.FrameWidth);

    /// <summary>Fits the tray, and any toys that stand taller than it, into the given screen area.</summary>
    public void Fit(Rect2 area, float tiltDegrees, IReadOnlyList<ToyPlacement> toys)
    {
        var tilt = Mathf.DegToRad(tiltDegrees);
        var up = new Vector3(0, Mathf.Cos(tilt), -Mathf.Sin(tilt));
        var back = new Vector3(0, Mathf.Sin(tilt), Mathf.Cos(tilt));

        // Extents of the tray along the screen axes. X is symmetric.
        var low = up.Y * Min.Y + up.Z * Max.Z;
        var high = up.Y * Max.Y + up.Z * Min.Z;
        foreach (var toy in toys)
            high = Mathf.Max(high, up.Y * (toy.Elevation + toy.Type.Height) + up.Z * (toy.Position.Y - toy.Type.BodyRadius));
        var width = Max.X - Min.X + 2 * Margin;
        var height = high - low + 2 * Margin;

        var screen = GetViewport().GetVisibleRect().Size;
        var unitsPerPixel = Mathf.Max(width / area.Size.X, height / area.Size.Y);
        var offset = (area.GetCenter() - screen / 2) * unitsPerPixel;

        KeepAspect = KeepAspectEnum.Height;
        Size = unitsPerPixel * screen.Y;
        Basis = new Basis(Vector3.Right, up, back);
        Position = back * Distance + up * ((low + high) / 2 + offset.Y) + Vector3.Left * offset.X;
    }

    /// <summary>Where a screen point meets the floor plane.</summary>
    public Vector3 ToGround(Vector2 screenPoint)
    {
        var origin = ProjectRayOrigin(screenPoint);
        var direction = ProjectRayNormal(screenPoint);
        return origin - direction * (origin.Y / direction.Y);
    }
}
