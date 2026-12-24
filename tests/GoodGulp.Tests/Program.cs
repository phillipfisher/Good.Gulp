using System;
using System.IO;
using System.Linq;
using System.Numerics;
using GoodGulp.Core;

// Dependency-free runner: each test throws on failure; exit code 1 if any fail.
var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "toy-tray.json"));
var board = BoardData.Parse(json);
const float Frame = 1f / 60f;
var failures = 0;

Test("fit boundary is inclusive and exact", () =>
{
    Check(Rules.Fits(0.86f, 0.86f));
    Check(!Rules.Fits(MathF.BitDecrement(0.86f), 0.86f));
    var reach = 0.65f - 0.25f + Rules.AlignmentSlack;
    Check(Rules.CanCollect(0.65f, 0.25f, reach));
    Check(!Rules.CanCollect(0.65f, 0.25f, MathF.BitIncrement(reach)));
    Check(!Rules.CanCollect(0.65f, 0.86f, 0));
});

Test("growth is monotonic, matches the formula and is capped", () =>
{
    var previous = 0f;
    for (var w = 0; w <= 200; w++)
    {
        var r = Rules.TargetRadius(0.65f, 1.5f, 0.035f, w);
        Check(r >= previous && r <= 1.5f);
        previous = r;
    }
    Check(Rules.TargetRadius(0.65f, 1.5f, 0.035f, 0) == 0.65f);
    Check(MathF.Abs(Rules.TargetRadius(0.65f, 1.5f, 0.035f, 18) - 1.0259f) < 0.001f);
    Check(previous == 1.5f);
});

Test("board data has 36 valid, non-overlapping toys", () =>
{
    Check(board.Toys.Count == 36);
    Check(board.Toys.Count(t => t.Type.Id == "bead") == 18);
    Check(board.Toys.Count(t => t.Type.Id == "block") == 12);
    Check(board.Toys.Count(t => t.Type.Id == "spool") == 6);
    foreach (var a in board.Toys)
        foreach (var b in board.Toys.Where(b => b != a))
            Check(Vector2.Distance(a.Position, b.Position) > a.Type.FitRadius + b.Type.FitRadius, $"{a.Id}/{b.Id}");
});

Test("bad board data is rejected", () =>
{
    Rejects(json.Replace("\"bead-2\"", "\"bead-1\""));
    Rejects(json.Replace("\"type\": \"spool\"", "\"type\": \"mystery\""));
    Rejects(json.Replace("\"x\": 4.9", "\"x\": 9.4"));
    Rejects(json.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2"));
});

Test("size tiers unlock in order", () =>
{
    float After(params string[] types) => Rules.TargetRadius(board.InitialRadius, board.MaxRadius,
        board.GrowthPerWeight, board.Toys.Where(t => types.Contains(t.Type.Id)).Sum(t => t.Type.Weight));
    float Fit(string type) => board.Toys.First(t => t.Type.Id == type).Type.FitRadius;
    Check(Fit("bead") <= After() && Fit("block") > After() && Fit("spool") > After());
    Check(Fit("block") <= After("bead") && Fit("spool") > After("bead"));
    Check(Fit("spool") <= After("bead", "block"));
});

Test("every toy is reachable at every radius from fitting to the cap", () =>
{
    foreach (var toy in board.Toys)
        for (var r = MathF.Max(board.InitialRadius, toy.Type.FitRadius); r <= board.MaxRadius; r += 0.01f)
        {
            var nearest = Rules.ClampToTray(toy.Position, r, board.Width, board.Depth);
            Check(Rules.CanCollect(r, toy.Type.FitRadius, Vector2.Distance(nearest, toy.Position)), $"{toy.Id} at {r}");
        }
});

Test("a toy is reserved and awarded exactly once", () =>
{
    var s = new GulpSession(board);
    var awards = 0;
    s.ToyCollected += _ => awards++;
    var bead = s.Toys.First(t => t.Placement.Id == "bead-4");
    Check(!s.TryReserve(bead), "misaligned");
    MoveTo(s, bead.Position, () => bead.State != ToyState.Idle);
    Check(bead.State == ToyState.Consuming && s.CollectedCount == 0, "no award before the animation ends");
    Check(!s.TryReserve(bead), "duplicate");
    s.Drag(new Vector2(-1, 0.5f)); // move away mid-swallow
    Run(s, 1);
    Check(bead.State == ToyState.Collected && awards == 1 && s.CollectedCount == 1);
    Check(!s.TryReserve(bead), "after collection");
});

Test("toys that do not fit are never taken or moved", () =>
{
    var s = new GulpSession(board);
    var block = s.Toys.First(t => t.Placement.Id == "block-3");
    s.Drag(new Vector2(-0.8f, 0)); // straight up a bead-free lane
    for (var i = 0; i < 400 && Vector2.Distance(s.HolePosition, block.Position) > 0.01f; i++)
    {
        s.Drag(Vector2.Clamp(block.Position - s.HolePosition, new(-0.1f), new(0.1f)));
        s.Step(Frame);
    }
    Run(s, 1);
    Check(block.State == ToyState.Idle && block.Position == block.Placement.Position);
});

Test("rapid drags are speed-capped, stay in the tray and leave no stale target", () =>
{
    var s = new GulpSession(board);
    var random = new Random(1);
    for (var i = 0; i < 2000; i++)
    {
        var before = s.HolePosition;
        s.Drag(new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 60);
        s.Step(Frame);
        Check(Vector2.Distance(before, s.HolePosition) <= GulpSession.MaxSpeed * Frame + 0.02f, "speed");
        Check(Vector2.Distance(s.HolePosition, Rules.ClampToTray(s.HolePosition, s.Radius, 12, 16)) < 0.0001f, "bounds");
    }
    s.Drag(new Vector2(0, 50));
    s.Step(Frame);
    s.Stop();
    var stopped = s.HolePosition;
    Run(s, 0.5f);
    Check(Vector2.Distance(stopped, s.HolePosition) < 0.0001f, "drifted after release");

    s.Restart();
    for (var i = 0; i < 60; i++) { s.Drag(new Vector2(5, 0)); s.Step(Frame); }
    var atWall = s.HolePosition.X;
    s.Drag(new Vector2(-0.5f, 0));
    s.Step(Frame);
    Check(s.HolePosition.X < atWall, "reversing at a wall must respond immediately");
});

Test("fast sweep does not skip beads at 20 fps", () =>
{
    var s = new GulpSession(board);
    s.Drag(new Vector2(0, -1.2f));
    Run(s, 0.5f);
    for (var i = 0; i < 20; i++) { s.Drag(new Vector2(3, 0)); s.Step(0.05f); }
    Run(s, 1);
    foreach (var id in new[] { "bead-4", "bead-5", "bead-6", "bead-7" })
        Check(s.Toys.First(t => t.Placement.Id == id).State == ToyState.Collected, id);
});

Test("keys move the hole and stop cleanly", () =>
{
    var s = new GulpSession(board);
    for (var i = 0; i < 30; i++) s.Step(Frame, new Vector2(1, 0));
    Check(s.HolePosition.X > 3);
    s.Step(Frame);
    var x = s.HolePosition.X;
    Run(s, 0.5f);
    Check(MathF.Abs(s.HolePosition.X - x) < 0.0001f);
});

Test("restart mid-swallow resets everything", () =>
{
    var s = new GulpSession(board);
    MoveTo(s, new Vector2(0.2f, 5.9f), () => s.Toys.Any(t => t.State == ToyState.Consuming));
    s.Restart();
    CheckFresh(s, board);
    Run(s, 1);
    CheckFresh(s, board);
});

Test("whole board clears, three rounds in a row", () =>
{
    var s = new GulpSession(board);
    var cleared = 0;
    s.Cleared += () => cleared++;
    for (var round = 1; round <= 3; round++)
    {
        while (!s.IsCleared)
        {
            Check(s.Elapsed < 300, "stuck");
            var next = s.Toys.Where(t => t.State == ToyState.Idle && Rules.Fits(s.Radius, t.Placement.Type.FitRadius))
                .MinBy(t => Vector2.Distance(t.Position, s.HolePosition));
            if (next is null) { s.Drag(new Vector2(0.001f, 0)); s.Step(Frame); }
            else MoveTo(s, next.Position, () => next.State != ToyState.Idle);
        }
        Check(cleared == round && s.CollectedCount == 36 && s.TargetRadius == 1.5f);
        var time = s.Elapsed;
        Run(s, 1);
        Check(s.Elapsed == time, "clock runs after clearing");
        Console.WriteLine($"      round {round}: cleared in {time:0.0} simulated s at 6 units/s");
        s.Restart();
        CheckFresh(s, board);
    }
});

Console.WriteLine(failures == 0 ? "All tests passed." : $"{failures} test(s) FAILED.");
return failures == 0 ? 0 : 1;

void Test(string name, Action body)
{
    try { body(); Console.WriteLine($"PASS  {name}"); }
    catch (Exception e) { failures++; Console.WriteLine($"FAIL  {name}: {e.Message}\n{e.StackTrace}"); }
}

static void Check(bool ok, string message = "assertion failed")
{
    if (!ok) throw new Exception(message);
}

static void Rejects(string badJson)
{
    try { BoardData.Parse(badJson); }
    catch (FormatException) { return; }
    throw new Exception("bad board accepted");
}

static void Run(GulpSession s, float seconds)
{
    for (var t = 0f; t < seconds; t += Frame) s.Step(Frame);
}

static void MoveTo(GulpSession s, Vector2 goal, Func<bool> done)
{
    for (var i = 0; i < 1200 && !done(); i++)
    {
        var d = goal - s.HolePosition;
        s.Drag(d.Length() > 0.1f ? Vector2.Normalize(d) * 0.1f : d);
        s.Step(Frame);
    }
    Check(done(), $"never reached {goal}");
}

static void CheckFresh(GulpSession s, BoardData b)
{
    Check(s.CollectedCount == 0 && s.Elapsed == 0 && !s.Started && s.Radius == b.InitialRadius, "counters");
    Check(s.HolePosition == b.Start, "position");
    Check(s.Toys.All(t => t.State == ToyState.Idle && t.Progress == 0 && t.Position == t.Placement.Position), "toys");
}
