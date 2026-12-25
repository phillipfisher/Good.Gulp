using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GoodGulp.Core;

// Dependency-free runner: each test throws on failure; exit code 1 if any fail.
var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "toy-tray.json"));
var board = BoardData.Parse(json);
var stackJson = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "stack-tray.json"));
var stacks = BoardData.Parse(stackJson);
var explore = BoardData.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "explore-tray.json")));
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

Test("whole board clears, three rounds in a row", () => ClearThreeTimes(board, 6));

Test("stacks stand still until touched", () =>
{
    var s = new GulpSession(stacks);
    Run(s, 3);
    CheckFresh(s, stacks);
    Check(s.Toys.Count(t => !t.IsOnFloor) > s.Toys.Count / 2);
});

Test("an aligned opening swallows a whole stack, bottom first", () =>
{
    foreach (var speed in new[] { 1.5f, 6f, 20f })
    {
        var s = new GulpSession(stacks);
        var tower = Tower(s, "beads-3");
        var order = new List<ToyModel>();
        s.ToySwallowed += order.Add;
        Approach(s, tower[0].Position, speed);
        Run(s, 2);
        Check(order.SequenceEqual(tower), $"order at speed {speed}");
        Check(tower.All(t => t.State == ToyState.Collected));
    }
});

Test("leaving mid-swallow drops the rest onto the floor", () =>
{
    var s = new GulpSession(stacks);
    var tower = Tower(s, "beads-3");
    Approach(s, tower[0].Position, 6, () => tower[0].State != ToyState.Idle);
    for (var i = 0; i < 20; i++) { s.Drag(new Vector2(-1.5f, 1.5f)); s.Step(Frame); }
    Run(s, 2);
    Check(tower[0].State == ToyState.Collected && tower.Any(t => t.State == ToyState.Idle));
    foreach (var toy in tower.Where(t => t.State == ToyState.Idle))
        Check(toy.IsOnFloor || toy.Support is { State: ToyState.Idle } below && toy.Elevation == below.Top, "supported");
});

Test("clipping a stack's edge topples it", () =>
{
    var s = new GulpSession(stacks);
    var tower = Tower(s, "beads-3");
    Approach(s, tower[0].Position + new Vector2(0, 0.65f), 4);
    Run(s, 2);
    Check(tower.All(t => t.State == ToyState.Collected || t.IsOnFloor), "still standing");
    Check(tower.Any(t => Vector2.Distance(t.Position, t.Placement.Position) > 0.4f), "pieces scatter");
});

Test("toys tip only when their center loses support", () =>
{
    foreach (var (fit, radius) in new[] { (0.25f, 0.65f), (0.86f, 1.1f), (1.08f, 1.15f), (1.08f, 1.5f) })
    {
        var tip = Rules.TipDistance(radius, fit);
        Check(tip < radius, "a toy centered outside the opening must stay put");
        Check(MathF.Abs(tip * tip + fit * fit - radius * radius) < 0.0001f);
    }
    Check(Rules.TipDistance(0.8f, 0.86f) == 0, "does not fit");

    // In play: a bead just beyond its balance point never moves; just inside, it goes in.
    foreach (var (offset, taken) in new[] { (0.62f, false), (0.58f, true) })
    {
        var s = new GulpSession(board);
        var bead = s.Toys.First(t => t.Placement.Id == "bead-4");
        Approach(s, bead.Position + new Vector2(0, offset), 3);
        Run(s, 1);
        Check(bead.State == ToyState.Collected == taken, $"offset {offset}");
        Check(taken || bead.Position == bead.Placement.Position, "must not be dragged");
    }
});

Test("brushing past a tower topples it at slow, normal and fast speeds", () =>
{
    foreach (var speed in new[] { 1f, 3f, 6f, 10f })
    {
        var s = new GulpSession(stacks);
        var tower = Tower(s, "beads-3");
        Approach(s, tower[0].Position + new Vector2(-0.9f, 0.62f), 6);
        Approach(s, tower[0].Position + new Vector2(0.9f, 0.62f), speed);
        Run(s, 2.5f);
        Check(tower.All(t => t.State != ToyState.Idle || t.IsOnFloor), $"still standing at speed {speed}");
    }
});

Test("toppling pieces gather speed smoothly and never jump", () =>
{
    foreach (var (id, clip) in new[] { ("beads-3", 0.65f), ("blocks-3", 1.1f) })
    {
        var root = JsonNode.Parse(stackJson)!;
        root["board"]!["initialRadius"] = id == "beads-3" ? 0.65 : 0.95;
        var s = new GulpSession(BoardData.Parse(root.ToJsonString()));
        var tower = Tower(s, id);
        Approach(s, tower[0].Position + new Vector2(0, clip), 5, () => tower[1].Lean > 0);
        Check(tower[^1].Lean < 0.05f, "measure from the start of the lean");
        var position = tower.Select(t => t.Position).ToArray();
        var height = tower.Select(t => t.Elevation).ToArray();
        var velocity = new Vector2[tower.Length];
        for (var frame = 0; frame < 150; frame++)
        {
            s.Step(Frame);
            for (var i = 1; i < tower.Length; i++)
            {
                var toy = tower[i];
                if (toy.State != ToyState.Idle || toy.IsOnFloor)
                    continue;
                var now = (toy.Position - position[i]) / Frame;
                Check((now - velocity[i]).Length() < 1.2f, $"{toy.Placement.Id} jerked sideways by {(now - velocity[i]).Length():0.0} units/s");
                Check(toy.Elevation - height[i] < 0.02f, $"{toy.Placement.Id} hopped up");
                Check(toy.Elevation < toy.Placement.Elevation + 0.2f, $"{toy.Placement.Id} rose above its place");
                (position[i], velocity[i], height[i]) = (toy.Position, now, toy.Elevation);
            }
        }
        Check(tower.All(t => t.State != ToyState.Idle || t.IsOnFloor), "came down");
    }
});

Test("a falling tower knocks over the next one", () =>
{
    var root = JsonNode.Parse(stackJson)!;
    root["board"]!["initialRadius"] = 0.95;
    root["objects"] = JsonNode.Parse("""
        [ { "id": "a", "x": 0, "z": 0, "stack": ["block", "block", "block", "block", "block"] },
          { "id": "b", "x": -2, "z": 2.3, "stack": ["block", "block", "block", "block", "block"] } ]
        """);
    var s = new GulpSession(BoardData.Parse(root.ToJsonString()));
    Approach(s, new Vector2(3, 3), 6);
    Approach(s, new Vector2(-0.75f, 0.9f), 6);
    Run(s, 2);
    Check(Tower(s, "a").All(t => t.State != ToyState.Idle || t.IsOnFloor), "first tower");
    Check(Tower(s, "b").All(t => t.State != ToyState.Idle || t.IsOnFloor), "second tower");
});

Test("a stack whose base does not fit ignores the opening", () =>
{
    var s = new GulpSession(stacks);
    var tower = Tower(s, "blocks-3");
    s.Drag(new Vector2(0, -1));
    Approach(s, tower[0].Position, 6);
    Run(s, 1);
    Check(tower.All(t => t.State == ToyState.Idle && t.Elevation == t.Placement.Elevation && t.Position == t.Placement.Position));
});

Test("loose toys can always be reached, even in corners", () =>
{
    foreach (var b in new[] { board, stacks, explore })
        foreach (var type in b.Toys.Select(t => t.Type).Distinct())
            for (var r = MathF.Max(b.InitialRadius, type.FitRadius); r <= b.MaxRadius; r += 0.01f)
            {
                var margin = Rules.LooseMargin(type.FitRadius, b.MaxRadius);
                var corner = Rules.ClampToTray(new(999, 999), margin, b.Width, b.Depth);
                var distance = Vector2.Distance(corner, Rules.ClampToTray(corner, r, b.Width, b.Depth));
                Check(Rules.CanCollect(r, type.FitRadius, distance) || distance < Rules.TipDistance(r, type.FitRadius), $"{type.Id} at {r}");
            }
});

Test("stacked board clears, three rounds in a row", () => ClearThreeTimes(stacks, 6));

Test("stacked board always clears after 1000 clumsy, random starts", () =>
{
    // Seeds are independent; half the cores keeps the machine usable.
    var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) };
    Parallel.For(0, 1000, options, seed =>
    {
        var s = new GulpSession(stacks);
        var random = new Random(seed);
        for (var swipe = 0; swipe < 60; swipe++)
        {
            var velocity = new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 0.8f;
            for (var i = random.Next(40); i > 0; i--) { s.Drag(velocity); s.Step(Frame); }
            s.Stop();
        }
        // Chain reactions take a while; wait until nothing has moved for a second.
        var still = 0;
        for (var i = 0; i < 1800 && still < 60; i++)
        {
            var before = s.Toys.Select(t => new Vector3(t.Position, t.Elevation)).ToArray();
            s.Step(Frame);
            var moved = s.Toys.Zip(before).Any(p => Vector3.Distance(new(p.First.Position, p.First.Elevation), p.Second) > 0.0001f);
            still = moved ? 0 : still + 1;
        }
        Check(still == 60, $"seed {seed}: never settles");
        foreach (var toy in s.Toys.Where(t => t.State == ToyState.Idle && !t.IsOnFloor))
            Check(toy.Support is { State: ToyState.Idle }, $"seed {seed}: {toy.Placement.Id} hangs in the air");
        Clear(s, 6, $"seed {seed}");
    });
});

Test("explore map is huge, valid and holds every toy apart", () =>
{
    Check(explore.Follow is not null && explore.Width * explore.Depth > 40 * board.Width * board.Depth);
    var floor = explore.Toys.Where(t => t.Elevation == 0).ToArray();
    for (var i = 0; i < floor.Length; i++)
        for (var j = 0; j < i; j++)
            Check(Vector2.Distance(floor[i].Position, floor[j].Position) > floor[i].Type.BodyRadius + floor[j].Type.BodyRadius,
                $"{floor[i].Id} overlaps {floor[j].Id}");
    foreach (var toy in floor)
        for (var r = MathF.Max(explore.InitialRadius, toy.Type.FitRadius); r <= explore.MaxRadius; r += 0.05f)
        {
            var distance = Vector2.Distance(toy.Position, Rules.ClampToTray(toy.Position, r, explore.Width, explore.Depth));
            Check(Rules.CanCollect(r, toy.Type.FitRadius, distance) || distance < Rules.TipDistance(r, toy.Type.FitRadius), $"{toy.Id} at {r}");
        }
    Console.WriteLine($"      {explore.Toys.Count} toys, total weight {explore.Toys.Sum(t => t.Type.Weight)}");
});

Test("explore map clears", () =>
{
    var s = new GulpSession(explore);
    var clock = System.Diagnostics.Stopwatch.StartNew();
    Clear(s, 10, "explore");
    Console.WriteLine($"      cleared in {s.Elapsed:0} simulated s at 10 units/s; {clock.Elapsed.TotalMilliseconds / (s.Elapsed * 60):0.000} ms per frame including the bot");
});

Test("explore map always clears after 40 clumsy, random starts", () =>
    Parallel.For(0, 40, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, seed =>
    {
        var s = new GulpSession(explore);
        var random = new Random(seed);
        for (var swipe = 0; swipe < 300; swipe++)
        {
            var velocity = new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 1.2f;
            for (var i = random.Next(40); i > 0; i--) { s.Drag(velocity); s.Step(Frame); }
            s.Stop();
        }
        Clear(s, 12, $"seed {seed}");
    }));

FamilyTests.Run(Test, board, stacks, explore);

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

// Plays greedily: always heads for the nearest toy on the floor that fits.
static void Clear(GulpSession s, float speed, string context)
{
    var limit = s.Elapsed + 1500;
    while (!s.IsCleared)
    {
        Check(s.Elapsed < limit, $"{context}: stuck at {s.CollectedCount}");
        var next = s.Toys.Where(t => t.State == ToyState.Idle && t.IsOnFloor && Rules.Fits(s.Radius, t.Placement.Type.FitRadius))
            .MinBy(t => Vector2.Distance(t.Position, s.HolePosition));
        var d = next is null ? new Vector2(0.001f, 0) : next.Position - s.HolePosition;
        s.Drag(d.Length() > speed * Frame ? Vector2.Normalize(d) * speed * Frame : d);
        s.Step(Frame);
    }
}

static void ClearThreeTimes(BoardData b, float speed)
{
    var s = new GulpSession(b);
    var cleared = 0;
    s.Cleared += () => cleared++;
    for (var round = 1; round <= 3; round++)
    {
        Clear(s, speed, $"round {round}");
        Check(cleared == round && s.CollectedCount == b.Toys.Count);
        var time = s.Elapsed;
        Run(s, 1);
        Check(s.Elapsed == time, "clock runs after clearing");
        Console.WriteLine($"      round {round}: cleared in {time:0.0} simulated s at {speed} units/s");
        s.Restart();
        CheckFresh(s, b);
    }
}

static ToyModel[] Tower(GulpSession s, string id) =>
    s.Toys.Where(t => t.Placement.Id.StartsWith(id + "/")).OrderBy(t => t.Elevation).ToArray();

static void Approach(GulpSession s, Vector2 goal, float speed, Func<bool>? until = null)
{
    // A cursor travels at constant speed and the opening follows it, so it never overshoots.
    var cursor = s.HolePosition;
    for (var i = 0; i < 1200 && Vector2.Distance(goal, s.HolePosition) > 0.005f && until?.Invoke() != true; i++)
    {
        var d = goal - cursor;
        var step = d.Length() > speed * Frame ? Vector2.Normalize(d) * speed * Frame : d;
        cursor += step;
        s.Drag(step);
        s.Step(Frame);
    }
}

static void CheckFresh(GulpSession s, BoardData b)
{
    Check(s.CollectedCount == 0 && s.Elapsed == 0 && !s.Started && s.Radius == b.InitialRadius, "counters");
    Check(s.HolePosition == b.Start, "position");
    Check(s.Toys.All(t => t.State == ToyState.Idle && t.Progress == 0 && t.Position == t.Placement.Position && t.Elevation == t.Placement.Elevation), "toys");
}
