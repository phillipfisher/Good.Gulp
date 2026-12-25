# Good Gulp

An original, offline, family-friendly 3D collection game experiment from Good Games. No ads. No purchases. No strings attached.

**Status (2026-12-24), version 0.2.0:** playable, with shared players, PINs and time limits through [Good Family](https://github.com/phillipfisher/Good.Family). It is tested on Windows, Linux and an Android emulator. macOS is exported but has never been run, iOS is not built, and no physical phone has tested it yet.

Drag anywhere to move the opening. It swallows toys that fit, grows, and then fits bigger ones.

- **Tray 1** is the original flat board of 36 toys.
- **Tray 2** has 75 toys in towers up to 4.5 units tall. Go straight under a tower to swallow all of it. Clip or hesitate at its edge and it topples, possibly into the next one. Leave halfway through and the rest drops to the floor; beads then topple, while blocks may stay standing. Towers whose bottom toy is still too big stay standing.
- **Tray 3** is a map to explore: 80 x 104 units, 43 times the area of the other trays, with 620 toys in nine places from the Bead Garden to the Castle. The camera follows the opening and moves back as it grows, up to swallowing houses, carousels and the castle itself. Trails of beads lead between places, and an arrow points to the nearest toy that fits when none is on screen.

- [Good Games integration](docs/GOOD-GAMES.md): design, upstream versions, standards and open points
- [Privacy policy](PRIVACY.md)
- [Specification and acceptance criteria](docs/POC.md)
- [Asset notes](assets/poc/README.md)
- [Third-party notices](THIRD_PARTY_NOTICES.md)

## Controls

| Input | Action |
| --- | --- |
| Drag with one finger, or hold the left mouse button | Move the opening by the same relative distance |
| Tray 3: hold and pull | Keep moving that way, faster the further you pull; let go to stop |
| WASD or arrow keys | Move the opening (desktop) |
| Restart / Play again | New round |
| Menu, Escape or Android back | Main menu; the round is kept |
| Tray 1 / 2 / 3, or Next tray | Switch trays |
| Sound / Muted | Toggle the plops |

## Players and saves

- **With Good Family** (iPhone, iPad, Android and Windows), the game shows the family's players. PINs, blocked games and daily limits apply, and a parent can add time with the Family PIN. Players and limits are managed only in Good Family.
- **Without it**, the game works on its own with one local player. macOS and Linux always work this way.
- Every player has their own rounds, best times, settings, achievements and avatar frames.
- On Android both apps must be signed with the same key. Otherwise Good Gulp refuses to start play.

## Setup

Pinned versions:

| Tool | Version | Pinned in |
| --- | --- | --- |
| Godot, **.NET edition** | 4.8-stable (`4.8.stable.mono.official.6b1d9928d`) | `GoodGulp.csproj`, `project.godot` |
| Godot .NET export templates | 4.8.stable.mono | must match the editor |
| .NET SDK | 11.0.101 | `global.json` |
| Good.Frame and Good.Family | 0.1.0-preview.1 | `Directory.Build.props`, files in `packages/` |

1. Install the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0).
2. Download the .NET editor and, for exports, the .NET export templates from the [official 4.8 release](https://github.com/godotengine/godot/releases/tag/4.8-stable). Check them against `SHA512-SUMS.txt`.
3. Open `project.godot` in the editor and press F5. The first build restores NuGet packages; after that no network is needed.

The commands below assume `$godot` is the console editor:

```powershell
$godot = "$HOME\godot-4.8\win\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe"
```

## Build, run and test

Run from the repository root:

```powershell
dotnet build GoodGulp.sln
```
```powershell
& $godot --headless --import --path .
```
```powershell
& $godot --path .
```

Rules, save and Good Family contract tests (no engine needed):

```powershell
dotnet run --project tests/GoodGulp.Tests
```

In-engine self-test, which plays the real scene with synthetic mouse, touch and key events:

```powershell
& $godot --headless --fixed-fps 60 --path . -- --self-test
```

Use `--self-test=input`, `=layout`, `=play`, `=stack`, `=explore` or `=family` for one part. Without `--headless`, `--shots=DIR` saves screenshots. All parts use a temporary data folder and family store, never the real ones. Debug builds also accept `--data=DIR` and `--family-store=FILE` for trying things by hand. The self-test works in debug builds only, exported ones included. It may print an "ObjectDB instances were leaked" warning because it quits mid-task; normal runs do not.

## Export

Godot 4.8 prints `EditorSettings not instantiated yet ... shutdown_adb_on_exit` when the editor or an export closes. It comes from the engine and did not affect any result here.

Create the output folder first (`build/` is git-ignored), then use the preset name:

```powershell
New-Item -ItemType Directory -Force build/windows, build/linux, build/macos, build/android
```
```powershell
& $godot --headless --path . --export-debug Windows build/windows/GoodGulp.exe
```
```powershell
& $godot --headless --path . --export-debug Linux build/linux/GoodGulp.x86_64
```
```powershell
& $godot --headless --path . --export-debug macOS build/macos/GoodGulp.zip
```
```powershell
& $godot --headless --path . --export-debug Android build/android/GoodGulp.apk
```

**Android** also needs a JDK (Godot recommends 17; this was built with 21) and an Android SDK containing `platform-tools`, `platforms/android-36`, `build-tools/36.1.0` and `cmdline-tools/latest`. Set both paths in Editor Settings > Export > Android. The NDK and a .NET Android workload are not needed.

Godot's ready-made Android template only accepts .NET 10, so this project uses a Gradle build. Prepare it once: in the editor choose Project > Install Android Build Template, which fills the git-ignored `android/` folder. Then add `android.builder.sdkDownload=false` to `android/build/gradle.properties` if Gradle must not install SDK packages. The first export downloads Gradle 8.14.5 and its libraries.

To test with Good Family, both APKs need the same debug key. Good Family's debug builds use the .NET one:

```powershell
$env:GODOT_ANDROID_KEYSTORE_DEBUG_PATH = "$env:LOCALAPPDATA\Xamarin\Mono for Android\debug.keystore"; $env:GODOT_ANDROID_KEYSTORE_DEBUG_USER = "androiddebugkey"; $env:GODOT_ANDROID_KEYSTORE_DEBUG_PASSWORD = "android"
```

Never commit a release keystore.

**iOS** can only be exported on a Mac with Xcode. The TestFlight action below does that, so no Mac is needed here.

See Godot's [C#](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/), [Android](https://docs.godotengine.org/en/stable/tutorials/export/exporting_for_android.html) and [iOS](https://docs.godotengine.org/en/stable/tutorials/export/exporting_for_ios.html) guides.

## Apple actions

The three standard Good Games actions, described in [APPLE-WORKFLOWS.md](https://github.com/phillipfisher/Good.Games/blob/main/docs/APPLE-WORKFLOWS.md). Each runs only when started by hand. The files in `.github/workflows` call the shared workflows at a pinned Good.Games commit; the parts specific to this game are in `.github/scripts/good-games`. None of them submits for review, releases or changes signing.

| Action | What it does here |
| --- | --- |
| [iOS TestFlight](https://github.com/phillipfisher/Good.Gulp/actions/workflows/ios-testflight.yml) | From `main` only: runs the tests, builds and signs the iPhone app, checks its ID, version, profile, App Group and C# code, and uploads it to TestFlight |
| [Screenshot Maker](https://github.com/phillipfisher/Good.Gulp/actions/workflows/ios-screenshots.yml) | Plays through the real game on iPhone and iPad simulators with invented players, and attaches raw pictures and App Store layouts to the run. The iPhone part first checks a normal start with the shared family store |
| [Apple App Store Connect Metadata Upload](https://github.com/phillipfisher/Good.Gulp/actions/workflows/app-store-metadata.yml) | Compares [appstore/listing.json](appstore/README.md) with App Store Connect. Changes it only with `apply_changes` |

```powershell
gh workflow run ios-testflight.yml -R phillipfisher/Good.Gulp -f confirm_upload=true
```
```powershell
gh workflow run ios-screenshots.yml -R phillipfisher/Good.Gulp
```
```powershell
gh workflow run app-store-metadata.yml -R phillipfisher/Good.Gulp -f version=1.0 -f apply_changes=false -f upload_screenshots=false
```

The version comes from `project.godot`; the iOS and Android presets must match it. The build number is `<run>.<attempt>`, so keep the file name `ios-testflight.yml`. The actions use the same six repository secrets as Good Family, and a provisioning profile that includes the App Group `group.com.phillipfisher.goodgames`.

The simulator pictures come from a tour in `scripts/StoreTour.cs`, which release builds leave out. Try it on a PC with `--self-test=store --shots=DIR`. Godot 4.8 has only an Intel simulator library, so Screenshot Maker uses the `macos-15` runner and iOS 18.

## Results by platform

Version 0.2.0, checked on 2026-12-24 on Windows 11.

| Platform | Export | Runtime |
| --- | --- | --- |
| Windows x64 | Pass | All 43 rules, save and contract tests pass. All six self-test parts pass headless on the export, and the family part also in a real window from the project, against a real but temporary family store. Not tried together with the installed Good Family app. |
| Linux x64 | Pass | All six self-test parts pass headless in WSL 2 Ubuntu, standalone and with the test store. Not run on a native Linux desktop. |
| macOS universal | Pass (ad-hoc signed) | **Not run.** No Mac available. |
| Android arm64 + x86_64 | Pass (debug APK, 195 MB) | Runs on an x86_64 **emulator**. With the real Good Family app: shared players, a daily limit, wrong and right PINs, a Family PIN extension, locking after a restart, and refusing to play while Good Family is disabled. Without it: standalone play. In both, a round continued after the app was closed. Blocking the game or running out of time in mid-round was only tested on desktop. **Not run on a phone**, so the arm64 code, on-screen keyboard, haptics and frame rate are untested. |
| iOS arm64 | Pass (signed; builds 7.1 and 9.1 accepted by App Store Connect on 2026-12-25 UTC) | On a simulated iPhone 16 Pro with iOS 18.6: reaches the menu with the shared family store in the App Group, and passes the `family` self-test without 3D drawing. Screenshot Maker also played all three trays on a simulated iPhone 16 Pro Max and 13-inch iPad Pro (M4). **Not run on a real iPhone or iPad**, so the arm64 code, touch, speed, sound and haptics are untested, as is sharing players with the Good Family app. |

Earlier results for the unchanged gameplay (2026-12-23, RTX 3060 Laptop GPU): 60 fps with vsync and over 1,300 fps without on the idle opening board; tray 1 was cleared on the emulator by injected touch swipes.

Godot labels C# export to Android and iOS experimental. The APK asks for vibration and for Good Family access. It has no internet permission.

## Acceptance checklist (original PoC)

- [x] Editor opens and builds without errors; playable from launch.
- [x] Mouse and touch move equally; HUD presses, extra fingers, focus loss and resizing are handled (synthetic events).
- [x] Size tiers unlock in order; all 36 toys are reachable, including edges; no double awards or stuck animations.
- [x] Fit boundary, alignment, duplicate reservation, growth, board data, reachability, rapid drag, release and three restarts are tested.
- [x] Clear, completion panel and replay work, with no forced timer. No network code, SDKs or permissions.
- [ ] Mobile: Android exports and runs on an emulator. iOS builds, uploads to TestFlight and starts in a simulator. Real phones and their frame rate are outstanding.
- [x] README records actual results; no credentials or binaries are committed.

## Tuning and deviations

- No suction. A toy moves only once its center loses support at the lip (distance² + fit² < opening²), then slides in, accelerating from rest. This replaces the attraction zone in the spec, which playtesting showed pulled big toys in unnaturally.
- Towers topple when the opening undercuts their edge for a moment or falling toys hit them; bead towers also topple when dropped. They lean over from rest as one piece, then break up, and each toy keeps the motion it had. An earlier version launched the pieces, which looked like jumping. A clean, straight approach barely disturbs them. Round beads hardly support each other off-center.
- Swallow animation: 0.28 s (spec: about 0.25 s).
- Movement: 28 units/s cap with about 0.04 s of smoothing. A target more than 2.5 units ahead is cut back, and releasing discards whatever is left.
- The clock starts at the first movement, not at launch.
- Android's immersive mode is off, because its one-time system message covered the HUD on first launch.
- Haptics are optional and only used on phones. Toys that do not fit are not nudged.
- Board positions, sizes, weights and growth are unchanged from the supplied data.

## How stacks work

A board entry with a `stack` list builds a tower from the floor up (see `assets/poc/stack-tray.json`). Stacks follow simple deterministic rules in `scripts/Core/GulpSession.cs`, not a physics engine: only toys on the floor can be swallowed, unsupported toys fall, and toppled toys tumble, slide clear of each other and stay out of unreachable corners. A test plays 1,000 random, clumsy games and checks that every one can still be cleared. On this tray the camera tilts to 50 degrees, alternate layers are paler, and the rim shows faintly through towers in front of it.

## How the explore map works

`assets/poc/explore-tray.json` adds three things to the board format. `ring`, `grid` and `line` place many copies of a toy or stack from one entry; `mats` are the named colored places; and `board.follow` turns on the following camera (`view` is the width shown at the start, `viewPerRadius` how much it widens as the opening grows). Dragging one-to-one would mean endless swiping on a map this size, so such boards use hold-and-pull steering instead. Full speed is 150 units from the press on a 540-unit-wide screen, and half a pull gives about 30% of it. The first version reached full speed at 70, which the owner found too abrupt with a mouse. A full pull is 20% faster than the arrow keys.

Toys at rest are skipped until something disturbs them, so all 620 cost about 0.01 ms of rules time per frame on this PC. Tests check that no toys overlap at the start, that every toy can be reached at every size, and that 40 random, clumsy games can all be cleared.

This map goes beyond the single small tray in the spec, at the owner's request.

## Known limitations

- **Slow start on Android.** The emulator showed a blank background for 10 to 20 s before the menu, up from 6 to 7 s before 0.2.0. Finding Good Family takes about 6 s of that. It has not been measured on a phone.
- Android builds grew from 87 to 195 MB, partly because of .NET MAUI, which Good.Frame depends on.
- On Android, changes made in Good Family are noticed at the next regular check, not at once.
- The Android app ID changed on 2026-12-24, so new builds install next to older test builds and do not take over their saves.
- Tray 3 is long. A bot moving at about 10 units/s clears it in 156 s, so expect a person to need several minutes at least.
- **Rounds may be too short.** The goal is 30-90 seconds. A bot that always takes the nearest toy finishes in 10.8 s at a moderate 6 units/s, and the scripted emulator swipes took 17.6 s. (That swipe time predates the no-suction rules.) The bot takes 24.8 s on tray 2. A person's first round will be slower, but this needs a playtest.
- Towers whose bottom toy is still too big do not react to the opening at all. Tumbling is approximate, so falling toys can briefly overlap.
- Sound was confirmed working by the owner; it has not been checked on a phone.
- In portrait on tall phones the tray fills the width, leaving empty space above and below.

## Verdict

**Technically a go; the fun is unproven.** The loop is complete and stable, and the main platform risk, C# on Android, looks manageable. The PoC's real question, whether it feels good on a phone, needs people and hardware.

Next steps, in order:

1. Install the APK on a real arm64 phone with Good Family; check feel, start time, on-screen keyboard, sound and frame rate.
2. Run the family playtest in [docs/POC.md](docs/POC.md).
3. If rounds feel short, adjust growth, board size or toy count in the board files under `assets/poc/`.
4. Install the TestFlight build on a real iPhone and iPad, with and without Good Family.
