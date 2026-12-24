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
    private const float PullSpeed = 5f;
    private const float PullReach = 0.5f;       // fraction of a toy's fit radius beyond the lip

    private const float MaxSubstep = 1f / 120f; // fast drags cannot skip over a bead
    private const float MaxFrame = 0.1f;        // a stall or app resume cannot fling the hole

    private readonly BoardData _board;
    private readonly ToyModel[] _toys;
    private Vector2 _target;
    private bool _steeringByKeys;
    private int _weight;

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

    /// <summary>Claims a toy exactly once; false if it does not fit, is misaligned or is already claimed.</summary>
    public bool TryReserve(ToyModel toy)
    {
        if (toy.State != ToyState.Idle ||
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

        Steer(dt, keys);
        Move(dt);

        var growth = TargetRadius - Radius;
        Radius = growth < 0.0005f ? TargetRadius : Radius + growth * Ease(dt, RadiusEaseTime);
        HolePosition = Clamp(HolePosition);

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

        var fitRadius = toy.Placement.Type.FitRadius;
        if (toy.State != ToyState.Idle || !Rules.Fits(Radius, fitRadius) || TryReserve(toy))
            return;

        var toHole = HolePosition - toy.Position;
        if (toHole.Length() < Radius + fitRadius * PullReach)
            toy.Position += Limit(toHole, PullSpeed * dt);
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
