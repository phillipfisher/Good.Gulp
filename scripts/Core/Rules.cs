using System;
using System.Numerics;

namespace GoodGulp.Core;

/// <summary>Pure fit, growth and bounds rules.</summary>
public static class Rules
{
    public const float AlignmentSlack = 0.10f;

    public static bool Fits(float openingRadius, float fitRadius) => openingRadius >= fitRadius;

    public static bool CanCollect(float openingRadius, float fitRadius, float centerDistance) =>
        Fits(openingRadius, fitRadius) && centerDistance <= openingRadius - fitRadius + AlignmentSlack;

    public static float TargetRadius(float initial, float max, float growthPerWeight, int weight) =>
        MathF.Min(max, MathF.Sqrt(initial * initial + growthPerWeight * weight));

    public static Vector2 ClampToTray(Vector2 center, float radius, float width, float depth)
    {
        var limit = new Vector2(width / 2 - radius, depth / 2 - radius);
        return Vector2.Clamp(center, -limit, limit);
    }
}
