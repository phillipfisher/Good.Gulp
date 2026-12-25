using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Good.Family.Client;
using Good.Family.Core;
using Good.Family.Storage;
using Good.Frame.Frames;
using GoodGulp.Core;
using GoodGulp.Players;

/// <summary>Good Gulp's saves and its side of the Good Family contract, against the real client and a real, throwaway store.</summary>
internal static class FamilyTests
{
    public static void Run(Action<string, Action> test, BoardData tray, BoardData stacks, BoardData explore)
    {
        test("a captured round continues exactly", () =>
        {
            foreach (var board in new[] { tray, stacks, explore })
            {
                Check(new GulpSession(board).Capture() is null, "an untouched round is not worth saving");
                var random = new Random(7);
                var original = new GulpSession(board);
                for (var i = 0; i < 900; i++)
                {
                    if (i % 30 == 0)
                        original.Stop();
                    var next = original.Toys.Where(t => t.State == ToyState.Idle && t.IsOnFloor && Rules.Fits(original.Radius, t.Placement.Type.FitRadius))
                        .MinBy(t => Vector2.Distance(t.Position, original.HolePosition));
                    if (next is not null)
                        original.Drag((next.Position - original.HolePosition) * 0.1f + new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 0.1f);
                    original.Step(1 / 60f);
                    if (original.IsCleared)
                    {
                        Check(original.Capture() is null, "a cleared tray starts anew");
                        break;
                    }
                    if (i % 90 != 89)
                        continue;
                    // Through a real save file, at any moment, including in mid-topple.
                    using var temp = new Temp();
                    var store = new SaveStore(temp.Path);
                    var id = Guid.NewGuid();
                    store.Save(id, new PlayerSave { Rounds = new() { ["x"] = new SavedRound(original.Capture()!, []) } });
                    var copy = new GulpSession(board);
                    Check(copy.Restore(store.Load(id).Rounds["x"].Toys), "restores");
                    Check(copy.HolePosition == original.HolePosition && copy.Elapsed == original.Elapsed, "position and clock");
                    Check(copy.CollectedCount == original.CollectedCount && copy.TargetRadius == original.TargetRadius, "collected toys and size");
                    for (var t = 0; t < copy.Toys.Count; t++)
                        Check(copy.Toys[t].State == ToyState.Collected || copy.Toys[t].Position == original.Toys[t].Position, "toys");
                }
            }
        });

        test("restored rounds can always be finished", () =>
        {
            for (var seed = 0; seed < 40; seed++)
            {
                var random = new Random(seed);
                var s = new GulpSession(stacks);
                var limit = 0;
                while (!s.IsCleared && limit++ < 40000)
                {
                    var next = s.Toys.Where(t => t.State == ToyState.Idle && t.IsOnFloor && Rules.Fits(s.Radius, t.Placement.Type.FitRadius))
                        .MinBy(t => Vector2.Distance(t.Position, s.HolePosition));
                    if (next is not null)
                    {
                        var d = next.Position - s.HolePosition;
                        s.Drag(d.Length() > 0.15f ? Vector2.Normalize(d) * 0.15f : d);
                    }
                    s.Step(1 / 60f);
                    if (random.Next(60) == 0 && s.Capture() is { } round)
                        Check((s = new GulpSession(stacks)).Restore(round), "restores");
                }
                Check(s.IsCleared, $"seed {seed} stuck at {s.CollectedCount}");
            }
        });

        test("damaged rounds are refused and leave a fresh board", () =>
        {
            var s = new GulpSession(tray);
            s.Drag(new Vector2(1, -1));
            s.Step(0.05f);
            var good = s.Capture()!;
            var toy = good.Toys[0];
            foreach (var bad in new[]
            {
                good with { Toys = [] },
                good with { Toys = [.. good.Toys, toy] },
                good with { Toys = [toy with { Id = "nothing" }] },
                good with { Toys = [toy with { X = 1000 }] },
                good with { Toys = [toy with { Elevation = float.NaN }] },
                good with { HoleX = float.PositiveInfinity },
                good with { Elapsed = -1 },
            })
                Check(!s.Restore(bad) && !s.Started && s.CollectedCount == 0 && s.HolePosition == tray.Start, "refused");
        });

        test("saves are per player, atomic and never silently replaced", () =>
        {
            using var temp = new Temp();
            var store = new SaveStore(temp.Path);
            var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
            store.Save(a, new PlayerSave());
            Check(!Directory.Exists(Path.Combine(temp.Path, "players")), "someone who never played has no data");
            store.Save(a, Achievements.Clear(new PlayerSave(), "toy-tray", 20));
            store.Save(b, new PlayerSave { Settings = new PlayerSettings { Sound = false, Appearance = Appearance.Dark } });
            Check(store.Load(a).Achievements.Count == 1 && store.Load(a).Settings.Sound, "first player");
            Check(store.Load(b).Achievements.Count == 0 && store.Load(b).Settings is { Sound: false, Appearance: Appearance.Dark }, "second player");

            var file = Path.Combine(temp.Path, "players", a.ToString("D"), "save.json");
            store.Save(a, Achievements.Clear(store.Load(a), "toy-tray", 10));
            File.WriteAllText(file, "{ \"version\": 1, \"settin");
            Check(store.Load(a).Records["toy-tray"].BestSeconds == 20, "a damaged file falls back to the previous save");
            File.WriteAllText(file + ".bak", "");
            Throws<InvalidDataException>(() => store.Load(a));
            var future = "{\"version\":99}";
            File.WriteAllText(file, future);
            Throws<InvalidDataException>(() => store.Load(a));
            Check(File.ReadAllText(file) == future, "a newer save is left alone");
        });

        test("achievements unlock frames once and never equip them", () =>
        {
            Check(Achievements.All.Select(a => a.Id).Distinct().Count() == Achievements.All.Count);
            Check(Trays.All.All(t => Achievements.All.Any(a => a.Id == t.Id)), "every tray has an achievement");
            var save = Achievements.Clear(new PlayerSave(), "toy-tray", 30);
            Check(save.Frames.SequenceEqual(["beads"]) && save.EquippedFrame is null);
            var again = Achievements.Clear(save, "toy-tray", 40);
            Check(again.Frames.Count == 1 && again.Achievements.Count == 1 && again.Records["toy-tray"] == new TrayRecord(2, 30));
            Check(ReferenceEquals(Achievements.Earn(save, "toy-tray"), save));
            Check(Achievements.Equip(save, "beads").EquippedFrame == "beads" && Achievements.Equip(save, null).EquippedFrame is null);
            Throws<InvalidOperationException>(() => Achievements.Equip(save, "castle"));
        });

        test("menu colors meet WCAG AA in light and dark", () =>
        {
            foreach (var p in new[] { UiPalette.Light, UiPalette.Dark })
            {
                foreach (var ground in new[] { p.Background, p.Surface })
                {
                    foreach (var ink in new[] { p.Text, p.Muted, p.Danger })
                        Check(Contrast(ink, ground) >= 4.5, $"{ink} on {ground}: {Contrast(ink, ground):0.00}");
                    Check(Contrast(p.Outline, ground) >= 3, $"outline on {ground}: {Contrast(p.Outline, ground):0.00}");
                }
                Check(Contrast(p.OnAccent, p.Accent) >= 4.5, "primary button");
            }
            Check(Contrast(tray.Palette["text"], tray.Palette["tray"]) >= 4.5 && Contrast(tray.Palette["text"], tray.Palette["rim"]) >= 4.5, "in-game buttons");
        });

        test("the Android manifest matches the pinned client package", () =>
        {
            using var package = ZipFile.OpenRead(Directory.GetFiles(AppContext.BaseDirectory, "Good.Family.Client*.nupkg").Single());
            using var stream = package.GetEntry("buildTransitive/GoodFamilyManifest.xml")!.Open();
            var official = XDocument.Load(stream).Root!;
            var plugin = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "FamilyExportPlugin.cs"));
            var ours = XElement.Parse($"<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\">{plugin.Split("\"\"\"")[1]}</manifest>");
            Check(XNode.DeepEquals(new XElement("m", official.Elements()), new XElement("m", ours.Elements())));
            Check(plugin.Contains(FamilyPlatform.AndroidPermission) && plugin.Contains(FamilyPlatform.AndroidAuthority));
        });

        test("every store build has the permanent app ID, one version and the iOS App Group", () =>
        {
            string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, name));
            var presets = Read("export_presets.cfg");
            Check(presets.Split("=\"com.phillipfisher.goodgulp\"").Length == 4, "app ID on macOS, Android and iOS");
            var version = Read("project.godot").Split("config/version=\"")[1].Split('"')[0];
            Check(presets.Split($"version=\"{version}\"").Length - 1 + presets.Split($"version/name=\"{version}\"").Length - 1 == 2, "version on Android and iOS; macOS uses the project's");
            var ios = presets[presets.IndexOf("name=\"iOS\"", StringComparison.Ordinal)..];
            Check(ios.Contains($"<string>{FamilyPlatform.AppGroup}</string>") && ios.Contains($"<string>{FamilyPlatform.UrlScheme}</string>"), "App Group and link");
        });

        Family(test, "standalone play needs no Good Family", async f =>
        {
            f.Installed = false;
            var (client, host) = await f.LaunchAsync();
            Check(client is { State: FamilyClientState.Playing, Mode: StoreMode.Standalone });
            var player = client.CurrentProfile!.Id;
            host.Save = Achievements.Clear(host.Save, "toy-tray", 12);
            await client.OnBackgroundAsync();
            (client, host) = await f.LaunchAsync();
            Check(client.CurrentProfile!.Id == player && host.Save.Records.Count == 1, "the local player keeps the save");
        });

        Family(test, "installing Good Family keeps the standalone save", async f =>
        {
            f.Installed = false;
            var (client, host) = await f.LaunchAsync();
            host.Save = Achievements.Clear(host.Save, "toy-tray", 12);
            await client.OnBackgroundAsync();
            f.Installed = true;
            (client, host) = await f.LaunchAsync();
            Check(client is { State: FamilyClientState.Playing, Mode: StoreMode.Shared } && host.Save.Records.Count == 1);
        });

        Family(test, "two different saves are never merged or lost", async f =>
        {
            var (client, host) = await f.LaunchAsync();
            host.Save = Achievements.Clear(host.Save, "stack-tray", 50);
            await client.OnBackgroundAsync();
            f.ForgetLocalState();
            f.Installed = false;
            (client, host) = await f.LaunchAsync();
            host.Save = Achievements.Clear(host.Save, "toy-tray", 12);
            await client.OnBackgroundAsync();
            f.Installed = true;
            (client, host) = await f.LaunchAsync();
            Check(client.State == FamilyClientState.MigrationConflict, "a person has to choose");
            await client.ResolveMigrationAsync(MigrationResolution.UseSource);
            Check(client.State == FamilyClientState.Playing && host.Save.Records.ContainsKey("toy-tray"), "the chosen save is open");
            Check(Directory.GetDirectories(Path.Combine(f.Data, "kept")).Length == 1, "the other one is kept");
        });

        Family(test, "players are separate, and a PIN is required", async f =>
        {
            var (client, host) = await f.LaunchAsync();
            var first = client.CurrentProfile!.Id;
            var ada = await f.AddAsync("Ada", pin: "42");
            host.Save = Achievements.Clear(host.Save, "toy-tray", 12) with { Settings = new PlayerSettings { Sound = false } };
            Check(await client.SwitchPlayerAsync());
            Check((await client.SelectAsync(ada)).Outcome == SelectOutcome.NeedsPin && client.State == FamilyClientState.SelectingProfile);
            Check((await client.SelectWithPinAsync(ada, "1")).Outcome == SelectOutcome.WrongPin);
            Check((await client.SelectWithPinAsync(ada, "42")).Outcome == SelectOutcome.RetryLater, "a wrong PIN has to wait");
            f.Time.Advance(TimeSpan.FromSeconds(6));
            Check((await client.SelectWithPinAsync(ada, "42")).Outcome == SelectOutcome.Started);
            Check(host.Save.Records.Count == 0 && host.Save.Settings.Sound, "a new player starts empty");
            Check((await client.SelectAsync(first)).Outcome == SelectOutcome.Started);
            Check(host.Save.Records.Count == 1 && !host.Save.Settings.Sound, "the first player's save is back");
            var picker = await client.GetPickerAsync();
            Check(picker!.Cards.Single(c => c.Profile.Id == first).Info.Progress == Strings.TraysCleared(1, 3) && picker.Cards.Single(c => c.Profile.Id == ada).Info.Progress is null);
        });

        Family(test, "running out of time saves the round and stops play", async f =>
        {
            var ada = await f.AddAsync("Ada", minutes: 10);
            await f.Admin.SetFamilyPinAsync("99");
            var (client, host) = await f.LaunchAsync();
            var warnings = 0;
            client.TimeWarning += (_, _) => warnings++;
            var closed = 0;
            host.Closed += () => closed++;
            if (client.State == FamilyClientState.Playing)
                await client.SwitchPlayerAsync();
            closed = 0;
            Check((await client.SelectAsync(ada)).Outcome == SelectOutcome.Started);

            var session = new GulpSession(tray);
            session.Drag(new Vector2(0, -1));
            session.Step(0.1f);
            host.Capture = save => save with { Rounds = new() { ["toy-tray"] = new SavedRound(session.Capture()!, []) } };
            await f.PlayAsync(client, minutes: 5.1);
            Check(warnings == 1 && client.State == FamilyClientState.Playing, "a warning at five minutes");

            // Time in the background is free.
            await client.OnBackgroundAsync();
            f.Time.Advance(TimeSpan.FromHours(1));
            await client.OnForegroundAsync();
            Check(client.State == FamilyClientState.Playing);
            await f.PlayAsync(client, minutes: 5);
            Check(client is { State: FamilyClientState.SelectingProfile, LastEndReason: SessionEndReason.TimeExpired } && closed == 1);
            host.Capture = save => save;
            Check((await client.SelectAsync(ada)).Outcome == SelectOutcome.TimeExhausted, "no way around it");
            Check((await client.ExtendTimeAsync(ada, "98", TimeGrant.Choices[1])).Outcome == ExtendOutcome.WrongPin);
            f.Time.Advance(TimeSpan.FromSeconds(6));
            Check((await client.ExtendTimeAsync(ada, "99", TimeGrant.Choices[1])).Outcome == ExtendOutcome.Granted);
            Check((await client.SelectAsync(ada)).Outcome == SelectOutcome.Started);
            Check(new GulpSession(tray).Restore(host.Save.Rounds["toy-tray"].Toys), "the round was saved");
        });

        Family(test, "blocking or removing a player ends the session", async f =>
        {
            var ada = await f.AddAsync("Ada");
            var (client, _) = await f.LaunchAsync();
            Check((await client.SelectAsync(ada)).Outcome == SelectOutcome.Started);
            await f.EditAsync(ada, p => p with { Games = new Dictionary<string, GamePolicy> { ["good-gulp"] = new(true, WeeklyAllowance.Unlimited) } });
            await f.PlayAsync(client, minutes: 0.1);
            Check(client is { State: FamilyClientState.SelectingProfile, LastEndReason: SessionEndReason.Blocked });
            Check((await client.SelectAsync(ada)).Outcome == SelectOutcome.Blocked);
        });

        Family(test, "a failed save blocks switching until it succeeds", async f =>
        {
            var ada = await f.AddAsync("Ada");
            var (client, host) = await f.LaunchAsync();
            Check((await client.SelectAsync(ada)).Outcome == SelectOutcome.Started);
            host.Save = Achievements.Clear(host.Save, "toy-tray", 12);
            host.Capture = _ => throw new IOException("disk full");
            Check(!await client.SwitchPlayerAsync() && client.State == FamilyClientState.SaveFailed && host.HasUnsavedProgress);
            host.Capture = save => save;
            await client.RetryAsync();
            Check(client.State == FamilyClientState.SelectingProfile && !host.HasUnsavedProgress);
            Check((await client.SelectAsync(ada)).Outcome == SelectOutcome.Started && host.Save.Records.Count == 1, "nothing was lost");
        });

        Family(test, "a failing family store is an error, not standalone play", async f =>
        {
            f.Failure = FamilyStoreError.AccessDenied;
            var (client, _) = await f.LaunchAsync();
            Check(client.State == FamilyClientState.StoreUnavailable && client.CurrentProfile is null);
            f.Failure = null;
            await client.RetryAsync();
            Check(client is { State: FamilyClientState.Playing, Mode: StoreMode.Shared });
        });
    }

    private static void Family(Action<string, Action> test, string name, Func<Device, Task> body) => test(name, () =>
    {
        using var device = new Device();
        body(device).GetAwaiter().GetResult();
    });

    private static double Contrast(string a, string b)
    {
        static double Luminance(string hex)
        {
            double Channel(int at)
            {
                var c = int.Parse(hex.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
                return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
        }
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static void Check(bool ok, string what = "check failed")
    {
        if (!ok)
            throw new InvalidOperationException(what);
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }
        throw new InvalidOperationException($"expected {typeof(T).Name}");
    }

    private sealed class Temp : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("goodgulp-test-").FullName;

        public void Dispose() => Directory.Delete(Path, true);
    }

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => _now;
        public override long GetTimestamp() => _now.UtcTicks;
        public void Advance(TimeSpan by) => _now += by;
    }

    /// <summary>One device with a family store; Launch starts Good Gulp on it.</summary>
    private sealed class Device : IDisposable, IFamilyStoreLocator
    {
        private readonly Temp _temp = new();
        private FamilyClient? _client;

        public Device() => Admin = new SqliteFamilyStore(Path.Combine(_temp.Path, "family", SqliteFamilyStore.FileName), Time);

        public event EventHandler? Changed { add { } remove { } }
        public ManualTime Time { get; } = new();
        public SqliteFamilyStore Admin { get; }
        public string Data => Path.Combine(_temp.Path, "data");
        public bool Installed { get; set; } = true;
        public FamilyStoreError? Failure { get; set; }

        public Task<IFamilyClientStore?> LocateAsync(CancellationToken cancellationToken) =>
            Failure is { } error ? throw new FamilyStoreException(error, "simulated") : Task.FromResult<IFamilyClientStore?>(Installed ? Admin : null);

        public async Task<(FamilyClient, PlayerHost)> LaunchAsync()
        {
            if (_client is not null)
                await _client.DisposeAsync();
            var host = new PlayerHost(new SaveStore(Data));
            _client = new FamilyClient(new FamilyClientOptions("good-gulp", Path.Combine(Data, "family.json")) { AutomaticCheckpoints = false },
                this, host, new DirectDispatcher(), Time);
            await _client.InitializeAsync();
            return (_client, host);
        }

        public void ForgetLocalState() => File.Delete(Path.Combine(Data, "family.json"));

        public async Task PlayAsync(FamilyClient client, double minutes)
        {
            for (var left = minutes * 60; left > 0 && client.State == FamilyClientState.Playing; left -= 2)
            {
                Time.Advance(TimeSpan.FromSeconds(2));
                await client.CheckpointAsync();
            }
        }

        public Task<Guid> AddAsync(string name, string? pin = null, int? minutes = null)
        {
            TimeSpan? limit = minutes is { } m ? TimeSpan.FromMinutes(m) : null;
            return Admin.CreateProfileAsync(ProfileEdit.CreateNew(name) with { Pin = pin, Combined = new WeeklyAllowance(limit, limit) });
        }

        public async Task EditAsync(Guid id, Func<ProfileEdit, ProfileEdit> change)
        {
            var p = (await Admin.GetOverviewAsync()).Profiles.Single(x => x.Id == id);
            await Admin.UpdateProfileAsync(id, change(new ProfileEdit(p.Name, p.Avatar.Kind, p.Avatar.AssetId, p.Pin, p.AutoLock, p.Combined, p.Games)), p.Revision);
        }

        public void Dispose()
        {
            _client?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _temp.Dispose();
        }
    }
}
