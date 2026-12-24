using System;
using System.Collections.Generic;
using System.Numerics;

namespace GoodGulp.Core;

public enum ToyState { Idle, Consuming, Collected }

public sealed class ToyModel
{
    public ToyModel(ToyPlacement placement) => Placement = placement;

    public ToyPlacement Placement { get; }
    public ToyState State { get; internal set; }
    public Vector2 Position { get; internal set; }

    /// <summary>Height of the toy's base above the floor.</summary>
    public float Elevation { get; internal set; }

    /// <summary>The toy this one is standing on, if any.</summary>
    public ToyModel? Support { get; internal set; }

    /// <summary>Visual rotation in radians, toward LeanDirection, about the toy's middle.</summary>
    public float Lean { get; internal set; }
    public Vector2 LeanDirection { get; internal set; }

    public bool IsOnFloor => Elevation <= 0;
    public float Top => Elevation + Placement.Type.Height;

    internal bool Loose;           // knocked off a stack: slides, and is pushed out of other toys
    internal Vector2 Velocity;
    internal float FallSpeed;
    internal float UnderminedTime;
    internal float TipSpeed;

    /// <summary>0..1 through the swallow animation.</summary>
    public float Progress { get; internal set; }
}

/// <summary>
/// The single authority for one round: motion, growth, collection and time.
/// Contains no engine types, so it runs identically in tests and in the game.
/// </summary>
public sealed class GulpSession
{
    // Movement feel, in world units and seconds.
    public const float MaxSpeed = 28f;
    public const float KeySpeed = 8f;
    private const float FollowTime = 0.04f;
    private const float MaxLead = 2.5f;

    private const float RadiusEaseTime = 0.05f; // ~95% of the way in 0.15 s
    public const float SwallowTime = 0.28f;

    // Simple balance rules, not rigid bodies, so every round stays deterministic and finishable.
    private const float Gravity = 26f;
    private const float TipAcceleration = 16f;    // sliding over the lip, from rest
    private const float TipLean = 0.35f;
    private const float UndermineReach = 0.5f;    // a tower wobbles once this much of its base radius is over the lip
    private const float ToppleDelay = 0.06f;
    private const float HeadOnWobble = 0.15f;     // a clean, straight approach barely disturbs a tower
    private const float HardLanding = 2f;         // falling faster than this shakes a tower apart
    private const float KnockSpeed = 1.2f;
    private const float SlideTime = 0.12f;
    private const float SeparateSpeed = 6f;
    private const float SpinSpeed = 7f;
    public const float LooseMargin = 0.3f;      // keeps loose toys out of corners the opening cannot reach

    private const float MaxSubstep = 1f / 120f; // fast drags cannot skip over a bead
    private const float MaxFrame = 0.1f;        // a stall or app resume cannot fling the hole

    private readonly BoardData _board;
    private readonly ToyModel[] _toys;
    private Vector2 _target;
    private bool _steeringByKeys;
    private int _weight;
    private Vector2 _holeStep; // movement during this substep

    public GulpSession(BoardData board)
    {
        _board = board;
        _toys = new ToyModel[board.Toys.Count];
        for (var i = 0; i < _toys.Length; i++)
            _toys[i] = new ToyModel(board.Toys[i]);
        Restart();
    }

    public event Action<ToyModel>? ToySwallowed;
    public event Action<ToyModel>? ToyCollected;
    public event Action? Cleared;

    public IReadOnlyList<ToyModel> Toys => _toys;
    public Vector2 HolePosition { get; private set; }
    public float Radius { get; private set; }
    public int CollectedCount { get; private set; }
    public float Elapsed { get; private set; }
    public bool Started { get; private set; }
    public bool IsCleared => CollectedCount == _toys.Length;

    public float TargetRadius =>
        Rules.TargetRadius(_board.InitialRadius, _board.MaxRadius, _board.GrowthPerWeight, _weight);

    public void Restart()
    {
        HolePosition = _target = _board.Start;
        Radius = _board.InitialRadius;
        CollectedCount = _weight = 0;
        Elapsed = 0;
        Started = _steeringByKeys = false;
        foreach (var toy in _toys)
        {
            toy.State = ToyState.Idle;
            toy.Position = toy.Placement.Position;
            toy.Progress = 0;
            toy.Elevation = toy.Placement.Elevation;
            toy.Support = null;
            toy.Loose = false;
            toy.Velocity = toy.LeanDirection = Vector2.Zero;
            toy.Lean = toy.FallSpeed = toy.UnderminedTime = toy.TipSpeed = 0;
        }
    }

    /// <summary>Moves the target by a relative ground-plane drag.</summary>
    public void Drag(Vector2 delta)
    {
        if (IsCleared || delta == Vector2.Zero)
            return;
        Started = true;
        SetTarget(_target + delta);
    }

    /// <summary>Ends a drag and discards whatever motion was still pending.</summary>
    public void Stop() => _target = HolePosition;

    public void Step(float delta, Vector2 keyDirection = default)
    {
        delta = Math.Clamp(delta, 0, MaxFrame);
        if (delta == 0)
            return;
        var steps = (int)MathF.Ceiling(delta / MaxSubstep);
        for (var i = 0; i < steps; i++)
            Substep(delta / steps, keyDirection);
    }

    /// <summary>Claims a toy exactly once; false if it is off the floor, does not fit, is misaligned or already claimed.</summary>
    public bool TryReserve(ToyModel toy)
    {
        if (toy.State != ToyState.Idle || !toy.IsOnFloor ||
            !Rules.CanCollect(Radius, toy.Placement.Type.FitRadius, Vector2.Distance(toy.Position, HolePosition)))
            return false;
        toy.State = ToyState.Consuming;
        ToySwallowed?.Invoke(toy);
        return true;
    }

    private void Substep(float dt, Vector2 keys)
    {
        if (Started && !IsCleared)
            Elapsed += dt;

        var before = HolePosition;
        Steer(dt, keys);
        Move(dt);

        var growth = TargetRadius - Radius;
        Radius = growth < 0.0005f ? TargetRadius : Radius + growth * Ease(dt, RadiusEaseTime);
        HolePosition = Clamp(HolePosition);
        _holeStep = HolePosition - before;

        foreach (var toy in _toys)
            UpdateToy(toy, dt);
    }

    private void Steer(float dt, Vector2 keys)
    {
        if (keys != Vector2.Zero && !IsCleared)
        {
            Started = _steeringByKeys = true;
            SetTarget(_target + keys * KeySpeed * dt);
        }
        else if (_steeringByKeys)
        {
            _steeringByKeys = false;
            Stop();
        }
    }

    private void Move(float dt)
    {
        var move = (_target - HolePosition) * Ease(dt, FollowTime);
        HolePosition += Limit(move, MaxSpeed * dt);
    }

    private void UpdateToy(ToyModel toy, float dt)
    {
        if (toy.State == ToyState.Consuming)
        {
            toy.Progress = MathF.Min(1, toy.Progress + dt / SwallowTime);
            if (toy.Progress >= 1)
                Award(toy);
            return;
        }

        if (toy.State != ToyState.Idle)
            return;
        var landing = toy.Loose || !toy.IsOnFloor ? Fall(toy, dt) : 0;
        if (!toy.IsOnFloor || TryReserve(toy))
            return;

        var type = toy.Placement.Type;
        var distance = Vector2.Distance(HolePosition, toy.Position);
        if (IsLoaded(toy))
        {
            // Dropped onto solid floor, or undercut at the edge: either way the tower comes apart.
            if (landing > HardLanding || IsUndermined(toy, distance, dt))
                Topple(toy, Direction(HolePosition - toy.Position));
        }
        else
        {
            Tip(toy, distance < Rules.TipDistance(Radius, type.FitRadius), dt);
        }
    }

    // Nothing moves until it overbalances; then it slides over the lip, faster and faster.
    private void Tip(ToyModel toy, bool overbalanced, float dt)
    {
        if (overbalanced)
        {
            var toHole = HolePosition - toy.Position;
            toy.TipSpeed += TipAcceleration * dt;
            toy.Position += Limit(toHole, toy.TipSpeed * dt);
            if (toy.Lean == 0)
                toy.LeanDirection = Direction(toHole);
        }
        else
        {
            toy.TipSpeed = 0;
        }

        // Toys that have already tumbled keep their pose.
        if (!toy.Loose)
        {
            toy.Lean += ((overbalanced ? TipLean : 0) - toy.Lean) * Ease(dt, 0.07f);
            if (!overbalanced && toy.Lean < 0.001f)
                toy.Lean = 0;
        }
    }

    /// <summary>Applies gravity and sliding; returns the speed at which the toy hit the floor, if it just did.</summary>
    private float Fall(ToyModel toy, float dt)
    {
        var wasOn = toy.Support;
        toy.Support = FindSupport(toy);
        if (wasOn is { State: ToyState.Idle } && toy.Support != wasOn && !toy.Loose)
            Release(toy, Direction(toy.Position - wasOn.Position) * 1.5f); // rolls off the side it overhangs

        var rest = toy.Support?.Top ?? 0;
        var landing = 0f;
        toy.FallSpeed += Gravity * dt;
        toy.Elevation -= toy.FallSpeed * dt;
        if (toy.Elevation <= rest)
        {
            landing = rest == 0 ? toy.FallSpeed : 0;
            toy.Elevation = rest;
            toy.FallSpeed = 0;
        }

        if (!toy.Loose)
            return landing;

        toy.Position += toy.Velocity * dt + Separation(toy, dt);
        var margin = toy.Placement.Type.FitRadius + LooseMargin;
        toy.Position = Rules.ClampToTray(toy.Position, margin, _board.Width, _board.Depth);
        if (toy.IsOnFloor)
        {
            // Rock onto the nearest flat face. Every toy looks the same upside down.
            toy.Velocity *= 1 - Ease(dt, SlideTime);
            toy.Lean += (MathF.Round(toy.Lean / MathF.PI) * MathF.PI - toy.Lean) * Ease(dt, 0.08f);
        }
        else if (toy.Support is null || toy.Elevation > rest)
        {
            toy.Lean += SpinSpeed * dt;
        }
        return landing;
    }

    private static void Release(ToyModel toy, Vector2 velocity)
    {
        toy.Loose = true;
        toy.Velocity = velocity;
        if (toy.Lean == 0)
            toy.LeanDirection = Direction(velocity);
    }

    private ToyModel? FindSupport(ToyModel toy)
    {
        ToyModel? best = null;
        foreach (var other in _toys)
        {
            if (other == toy || other.State != ToyState.Idle || other.Top > toy.Elevation + 0.02f ||
                (best is not null && other.Top <= best.Top))
                continue;
            var reach = other.Placement.Type.BodyRadius * other.Placement.Type.SupportReach;
            if (Vector2.DistanceSquared(other.Position, toy.Position) < reach * reach)
                best = other;
        }
        return best;
    }

    private Vector2 Separation(ToyModel toy, float dt)
    {
        var push = Vector2.Zero;
        foreach (var other in _toys)
        {
            if (other == toy || other.State != ToyState.Idle ||
                other.Top <= toy.Elevation + 0.02f || toy.Top <= other.Elevation + 0.02f)
                continue;
            var away = toy.Position - other.Position;
            var distance = away.Length();
            var overlap = toy.Placement.Type.BodyRadius + other.Placement.Type.BodyRadius - distance;
            if (overlap <= 0)
                continue;
            if (toy.Velocity.Length() > KnockSpeed && !other.Loose && (other.Support is not null || IsLoaded(other)))
                Topple(Bottom(other), Direction(toy.Velocity)); // one tower can bring down the next
            push += (distance > 0.001f ? away / distance : Vector2.UnitX) * MathF.Min(overlap, SeparateSpeed * dt);
        }
        return Limit(push, SeparateSpeed * dt);
    }

    private bool IsLoaded(ToyModel toy)
    {
        foreach (var other in _toys)
            if (other.State == ToyState.Idle && other.Support == toy)
                return true;
        return false;
    }

    private bool IsUndermined(ToyModel toy, float distance, float dt)
    {
        var type = toy.Placement.Type;
        if (!Rules.Fits(Radius, type.FitRadius) || distance >= Radius + type.BodyRadius * UndermineReach)
        {
            toy.UnderminedTime = 0;
            return false;
        }
        var headOn = _holeStep.Length() > 0.001f &&
            Vector2.Dot(Vector2.Normalize(_holeStep), Direction(toy.Position - HolePosition)) > 0.85f;
        toy.UnderminedTime += headOn ? dt * HeadOnWobble : dt;
        return toy.UnderminedTime >= ToppleDelay;
    }

    private void Topple(ToyModel bottom, Vector2 direction)
    {
        bottom.UnderminedTime = 0;
        var side = new Vector2(-direction.Y, direction.X);
        foreach (var toy in _toys)
        {
            if (toy.State != ToyState.Idle || !StandsOn(toy, bottom))
                continue;
            // Higher toys are thrown further; alternating sides fans the pieces out.
            side = -side;
            Release(toy, direction * MathF.Min(5, 1.2f + 1.3f * toy.Elevation) + side * 0.7f);
        }
    }

    private static ToyModel Bottom(ToyModel toy)
    {
        while (toy.Support is not null)
            toy = toy.Support;
        return toy;
    }

    private static Vector2 Direction(Vector2 v) => v.LengthSquared() > 1e-8f ? Vector2.Normalize(v) : Vector2.UnitX;

    private static bool StandsOn(ToyModel toy, ToyModel bottom)
    {
        for (var below = toy.Support; below is not null; below = below.Support)
            if (below == bottom)
                return true;
        return false;
    }

    private void Award(ToyModel toy)
    {
        toy.State = ToyState.Collected;
        CollectedCount++;
        _weight += toy.Placement.Type.Weight;
        ToyCollected?.Invoke(toy);
        if (IsCleared)
        {
            Stop();
            Cleared?.Invoke();
        }
    }

    private void SetTarget(Vector2 target) =>
        _target = Clamp(HolePosition + Limit(Clamp(target) - HolePosition, MaxLead));

    private Vector2 Clamp(Vector2 p) => Rules.ClampToTray(p, Radius, _board.Width, _board.Depth);

    private static float Ease(float dt, float time) => 1 - MathF.Exp(-dt / time);

    private static Vector2 Limit(Vector2 v, float max)
    {
        var length = v.Length();
        return length > max ? v * (max / length) : v;
    }
}
