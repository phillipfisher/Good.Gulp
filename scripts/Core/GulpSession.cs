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
    internal float Spin;
    internal bool Resting;         // loose, but has come to a stop
    internal bool InFallingTower;  // moved by FallingTower until it breaks up

    /// <summary>0..1 through the swallow animation.</summary>
    public float Progress { get; internal set; }
}

/// <summary>A toy that is still on the board, wherever it has been pushed or knocked to.</summary>
public sealed record ToySnapshot(string Id, float X, float Y, float Elevation, float Lean, float LeanX, float LeanY, bool Loose);

/// <summary>An unfinished round. Toys that are not listed have been collected.</summary>
public sealed record RoundSnapshot(float HoleX, float HoleY, float Elapsed, IReadOnlyList<ToySnapshot> Toys);

/// <summary>The part of a stack above its bottom toy, leaning over as one piece before it breaks up.</summary>
internal sealed class FallingTower
{
    public required ToyModel Bottom { get; init; }
    public required Vector2 Direction { get; init; }
    public required List<(ToyModel Toy, float Middle)> Toys { get; init; } // Middle: height above the pivot
    public required float Stiffness { get; init; }
    public float Angle;
    public float Speed;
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
    private const float SwallowTime = 0.28f;

    // Simple balance rules, not rigid bodies, so every round stays deterministic and finishable.
    private const float Gravity = 26f;
    private const float TipAcceleration = 16f;    // sliding over the lip, from rest
    private const float MaxTipSpeed = 6f;
    private const float TipLean = 0.35f;
    private const float UndermineReach = 0.5f;    // a tower wobbles once this much of its base radius is over the lip
    private const float ToppleDelay = 0.06f;
    private const float HeadOnWobble = 0.15f;     // a clean, straight approach barely disturbs a tower
    private const float HardLanding = 2f;         // round toys dropped faster than this do not stay stacked
    private const float FirstLean = 0.12f;        // imbalance that starts a tower leaning, in radians
    private const float BreakAngle = 0.45f;       // the leaning tower comes apart here
    private const float KnockSpeed = 1.2f;
    private const float SlideTime = 0.12f;
    private const float SeparateSpeed = 2.5f;     // sliding apart on the floor
    private const float BrushSpeed = 0.8f;        // glancing off something in midair

    private const float MaxSubstep = 1f / 120f; // fast drags cannot skip over a bead
    private const float MaxFrame = 0.1f;        // a stall or app resume cannot fling the hole

    private readonly BoardData _board;
    private readonly ToyModel[] _toys;
    private readonly List<FallingTower> _falling = new();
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
        _falling.Clear();
        foreach (var toy in _toys)
        {
            toy.State = ToyState.Idle;
            toy.Position = toy.Placement.Position;
            toy.Progress = 0;
            toy.Elevation = toy.Placement.Elevation;
            toy.Support = null;
            toy.Loose = toy.InFallingTower = toy.Resting = false;
            toy.Velocity = toy.LeanDirection = Vector2.Zero;
            toy.Lean = toy.FallSpeed = toy.UnderminedTime = toy.TipSpeed = toy.Spin = 0;
        }
        foreach (var toy in _toys)
            if (!toy.IsOnFloor)
                toy.Support = FindSupport(toy);
    }

    /// <summary>The round so far, or null when there is nothing worth keeping.</summary>
    public RoundSnapshot? Capture()
    {
        if (!Started || IsCleared)
            return null;
        var left = new List<ToySnapshot>();
        foreach (var toy in _toys)
            if (toy.State != ToyState.Collected) // one being swallowed is simply swallowed again
                left.Add(new ToySnapshot(toy.Placement.Id, toy.Position.X, toy.Position.Y, toy.Elevation, toy.Lean,
                    toy.LeanDirection.X, toy.LeanDirection.Y, toy.Loose || toy.InFallingTower));
        return new RoundSnapshot(HolePosition.X, HolePosition.Y, Elapsed, left);
    }

    /// <summary>Continues a captured round. False, with a fresh round, if it does not match this board.</summary>
    public bool Restore(RoundSnapshot round)
    {
        Restart();
        var left = new Dictionary<string, ToySnapshot>();
        foreach (var t in round.Toys)
            if (!IsSane(t.X, _board.Width) || !IsSane(t.Y, _board.Depth) || !IsSane(t.Elevation, 100) || t.Elevation < 0 ||
                !IsSane(t.Lean, 1000) || !IsSane(t.LeanX, 4) || !IsSane(t.LeanY, 4) || !left.TryAdd(t.Id, t))
                return false;
        var known = 0;
        foreach (var toy in _toys)
            known += left.ContainsKey(toy.Placement.Id) ? 1 : 0;
        if (known == 0 || known != left.Count || !IsSane(round.HoleX, _board.Width) || !IsSane(round.HoleY, _board.Depth) ||
            !float.IsFinite(round.Elapsed) || round.Elapsed < 0)
            return false;

        foreach (var toy in _toys)
        {
            toy.Support = null;
            if (!left.TryGetValue(toy.Placement.Id, out var saved))
            {
                toy.State = ToyState.Collected;
                CollectedCount++;
                _weight += toy.Placement.Type.Weight;
                continue;
            }
            toy.Position = new Vector2(saved.X, saved.Y);
            toy.Elevation = saved.Elevation;
            toy.Lean = saved.Lean;
            toy.LeanDirection = new Vector2(saved.LeanX, saved.LeanY);
            toy.Loose = saved.Loose;
        }
        foreach (var toy in _toys)
            if (toy.State == ToyState.Idle && !toy.IsOnFloor)
                toy.Support = FindSupport(toy);
        Radius = TargetRadius;
        HolePosition = _target = Clamp(new Vector2(round.HoleX, round.HoleY));
        Elapsed = round.Elapsed;
        Started = true;
        return true;
    }

    private static bool IsSane(float value, float size) => float.IsFinite(value) && MathF.Abs(value) <= size / 2;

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

        // After the toys, so that pieces of a tower breaking up now are not moved twice.
        for (var i = _falling.Count - 1; i >= 0; i--)
            if (LeanFurther(_falling[i], dt))
                _falling.RemoveAt(i);
    }

    // A bigger opening is seen from further away, so it also has to cover more ground.
    private float SizeScale => MathF.Max(1, Radius / 1.5f);

    private void Steer(float dt, Vector2 keys)
    {
        if (keys != Vector2.Zero && !IsCleared)
        {
            Started = _steeringByKeys = true;
            SetTarget(_target + keys * KeySpeed * SizeScale * dt);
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
        HolePosition += Limit(move, MaxSpeed * SizeScale * dt);
    }

    private void UpdateToy(ToyModel toy, float dt)
    {
        if (toy.State == ToyState.Consuming)
        {
            toy.Progress = MathF.Min(1, toy.Progress + dt / (SwallowTime * MathF.Sqrt(MathF.Max(1, toy.Placement.Type.FitRadius / 1.1f))));
            if (toy.Progress >= 1)
                Award(toy);
            return;
        }

        if (toy.State != ToyState.Idle || toy.InFallingTower)
            return;
        // Large boards hold hundreds of toys; only those that can move need more than this.
        var landing = IsSteady(toy) ? 0 : Fall(toy, dt);
        if (!toy.IsOnFloor || TryReserve(toy))
            return;

        var type = toy.Placement.Type;
        var distance = Vector2.Distance(HolePosition, toy.Position);
        if (landing == 0 && distance > Radius + type.BodyRadius && (toy.Loose || toy.Lean == 0))
        {
            toy.UnderminedTime = toy.TipSpeed = 0;
            return;
        }
        if (IsLoaded(toy))
        {
            // Undercut at the edge, or a round toy dropped onto solid floor.
            if (IsUndermined(toy, distance, dt) || (landing > HardLanding && type.SupportReach < 0.5f))
                Topple(toy, Direction(HolePosition - toy.Position));
        }
        else
        {
            Tip(toy, distance < Rules.TipDistance(Radius, type.FitRadius), dt);
        }
    }

    private static bool IsSteady(ToyModel toy)
    {
        if (toy.Loose)
            return toy.Resting;
        if (toy.IsOnFloor)
            return true;
        if (toy.Support is not { State: ToyState.Idle, InFallingTower: false } below || toy.Elevation != below.Top)
            return false;
        var reach = below.Placement.Type.BodyRadius * below.Placement.Type.SupportReach;
        return Vector2.DistanceSquared(below.Position, toy.Position) < reach * reach;
    }

    // Nothing moves until it overbalances; then it slides over the lip, faster and faster.
    private void Tip(ToyModel toy, bool overbalanced, float dt)
    {
        if (overbalanced)
        {
            var toHole = HolePosition - toy.Position;
            toy.TipSpeed = MathF.Min(MaxTipSpeed, toy.TipSpeed + TipAcceleration * dt);
            MoveWithinReach(toy, toy.Position + Limit(toHole, toy.TipSpeed * dt));
            toy.Resting = false;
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
            Release(toy, Direction(toy.Position - wasOn.Position), 0.4f, 1.5f); // rolls off the side it overhangs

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

        var push = Separation(toy, dt);
        MoveWithinReach(toy, toy.Position + toy.Velocity * dt + push);
        if (toy.IsOnFloor)
        {
            // Rock onto the nearest flat face. Every toy looks the same upside down.
            toy.Velocity *= 1 - Ease(dt, SlideTime);
            var flat = MathF.Round(toy.Lean / MathF.PI) * MathF.PI;
            toy.Lean += (flat - toy.Lean) * Ease(dt, 0.08f);
            if (toy.Velocity.Length() < 0.002f && push.Length() < 1e-5f && MathF.Abs(flat - toy.Lean) < 0.002f)
            {
                toy.Velocity = Vector2.Zero;
                toy.Lean = flat;
                toy.Resting = true;
            }
        }
        else if (toy.Support is null || toy.Elevation > rest)
        {
            toy.Lean += toy.Spin * dt;
        }
        return landing;
    }

    // Toys stop short of walls and corners, where the opening could not get under them. Ones placed there may stay.
    private void MoveWithinReach(ToyModel toy, Vector2 position)
    {
        var margin = Rules.LooseMargin(toy.Placement.Type.FitRadius, _board.MaxRadius);
        var limit = Vector2.Max(Vector2.Abs(toy.Position), new Vector2(_board.Width / 2 - margin, _board.Depth / 2 - margin));
        toy.Position = Vector2.Clamp(position, -limit, limit);
    }

    private static void Release(ToyModel toy, Vector2 direction, float speed, float spin)
    {
        toy.Loose = true;
        toy.Resting = false;
        toy.Velocity = direction * speed;
        toy.Spin = spin;
        if (toy.Lean == 0)
            toy.LeanDirection = direction;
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
        var speed = toy.IsOnFloor ? SeparateSpeed : BrushSpeed;
        foreach (var other in _toys)
        {
            // Pieces of the same fall may brush in midair; pushing them apart there looks like a jump.
            if (!Overlaps(toy, other) || (other.Loose && !toy.IsOnFloor && !other.IsOnFloor))
                continue;
            if (toy.Velocity.Length() > KnockSpeed)
                Knock(other, Direction(toy.Velocity));
            other.Resting = false;
            var away = toy.Position - other.Position;
            var overlap = toy.Placement.Type.BodyRadius + other.Placement.Type.BodyRadius - away.Length();
            push += Direction(away) * MathF.Min(overlap, speed * dt);
        }
        return Limit(push, speed * dt);
    }

    private static bool Overlaps(ToyModel toy, ToyModel other)
    {
        if (other == toy || other.State != ToyState.Idle ||
            other.Top <= toy.Elevation + 0.02f || toy.Top <= other.Elevation + 0.02f)
            return false;
        var reach = toy.Placement.Type.BodyRadius + other.Placement.Type.BodyRadius;
        return Vector2.DistanceSquared(toy.Position, other.Position) < reach * reach;
    }

    // One tower can bring down the next.
    private void Knock(ToyModel other, Vector2 direction)
    {
        if (!other.Loose && !other.InFallingTower && (other.Support is not null || IsLoaded(other)))
            Topple(Bottom(other), direction);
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
        var toys = new List<(ToyModel, float)>();
        var height = 0f;
        foreach (var toy in _toys)
        {
            if (toy.State != ToyState.Idle || toy.Loose || toy.InFallingTower || !StandsOn(toy, bottom))
                continue;
            toy.InFallingTower = true;
            if (toy.Lean == 0)
                toy.LeanDirection = direction;
            toys.Add((toy, toy.Elevation - bottom.Top + toy.Placement.Type.Height / 2));
            height = MathF.Max(height, toy.Top - bottom.Top);
        }
        if (toys.Count > 0)
            _falling.Add(new FallingTower
            {
                Bottom = bottom,
                Direction = direction,
                Toys = toys,
                Stiffness = 1.5f * Gravity / MathF.Max(height, 0.5f), // a tall tower goes over more slowly
            });
    }

    /// <summary>Tips the tower over the edge of its bottom toy, starting from rest. True once it has broken up.</summary>
    private bool LeanFurther(FallingTower tower, float dt)
    {
        tower.Speed += tower.Stiffness * (tower.Angle + FirstLean) * dt;
        tower.Angle += tower.Speed * dt;
        var type = tower.Bottom.Placement.Type;
        var edge = type.BodyRadius * type.SupportReach;
        var (sin, cos) = MathF.SinCos(tower.Angle);
        var breaks = tower.Angle >= BreakAngle || tower.Bottom.State != ToyState.Idle;
        var side = new Vector2(-tower.Direction.Y, tower.Direction.X);

        foreach (var (toy, middle) in tower.Toys)
        {
            MoveWithinReach(toy, tower.Bottom.Position + tower.Direction * (edge * (1 - cos) + middle * sin));
            toy.Elevation = tower.Bottom.Top + edge * sin + middle * cos - toy.Placement.Type.Height / 2;
            toy.Lean = tower.Angle;
            foreach (var other in _toys)
                if (!other.InFallingTower && other != tower.Bottom && Overlaps(toy, other))
                    Knock(other, tower.Direction);
            if (!breaks)
                continue;

            // Each piece carries on with exactly the motion it already had.
            toy.InFallingTower = false;
            toy.Support = null;
            Release(toy, tower.Direction, tower.Speed * (edge * sin + middle * cos), tower.Speed);
            toy.FallSpeed = tower.Speed * (middle * sin - edge * cos);
            side = -side;
            toy.Velocity += side * (0.3f * tower.Angle / BreakAngle);
        }
        return breaks;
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
        _target = Clamp(HolePosition + Limit(Clamp(target) - HolePosition, MaxLead * SizeScale));

    private Vector2 Clamp(Vector2 p) => Rules.ClampToTray(p, Radius, _board.Width, _board.Depth);

    private static float Ease(float dt, float time) => 1 - MathF.Exp(-dt / time);

    private static Vector2 Limit(Vector2 v, float max)
    {
        var length = v.Length();
        return length > max ? v * (max / length) : v;
    }
}
