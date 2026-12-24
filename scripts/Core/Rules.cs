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

    /// <summary>
    /// How close the opening's center must be before a toy loses its balance. The toy stands on whatever part of
    /// its base is still on the floor; it tips once its center is no longer between the two points where its edge
    /// crosses the lip, which is when distance^2 + fit^2 &lt; opening^2. Zero for toys that do not fit.
    /// </summary>
    public static float TipDistance(float openingRadius, float fitRadius) =>
        MathF.Sqrt(MathF.Max(0, openingRadius * openingRadius - fitRadius * fitRadius));

    public static float TargetRadius(float initial, float max, float growthPerWeight, int weight) =>
        MathF.Min(max, MathF.Sqrt(initial * initial + growthPerWeight * weight));

    public static Vector2 ClampToTray(Vector2 center, float radius, float width, float depth)
    {
        var limit = new Vector2(width / 2 - radius, depth / 2 - radius);
        return Vector2.Clamp(center, -limit, limit);
    }
}
