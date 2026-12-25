# Good Gulp: Claude Code instructions

Good Gulp is a playable 3D collection game in C# on Godot 4 .NET, and a member of the Good Games family. Read [README.md](README.md) and [docs/GOOD-GAMES.md](docs/GOOD-GAMES.md) before changing anything. [docs/POC.md](docs/POC.md) is the original proof-of-concept brief, kept for history; where it differs, this file and the owner's current instructions win.

## Good Games reference

Read https://github.com/phillipfisher/Good.Games/blob/main/CLAUDE.md and AGENTS.md. Pin the exact reference commit at task start and use its VERSION and pertinent docs. Treat Good.Games as read-only; report needed changes to Phillip. Follow this repository's local requirements and real Good.Frame/Good.Family contracts. Preserve approved branding; candidate assets are not approval to ship. Keep games completely free, ad-free, family-friendly, offline-first and cross-platform as practical. Report actual tests and platform gaps; never publish without direct authorization.

Record the commits you used in docs/GOOD-GAMES.md.

## Who decides what

| Subject | Decided in |
| --- | --- |
| Brand, UI, accessibility, privacy, release standards | Good.Games |
| Permanent game ID (`good-gulp`), frames, player folders | Good.Frame |
| Players, PINs, limits, access, shared storage | Good.Family |
| Gameplay, trays, saves, achievements, look | This repository |

Good.Games, Good.Frame and Good.Family are read-only from here. List changes they need in docs/GOOD-GAMES.md.

## Rules that must hold

- **Engine:** all code in C# on stable Godot 4 .NET. No GDScript, no other engine, no rewrite in MAUI or SkiaSharp. Exact versions are pinned in `global.json`, `GoodGulp.csproj` and `Directory.Build.props`; change them together with the README.
- **Family rules:** the real `FamilyClient` decides who may play and for how long. Never reimplement its policy, open the family database yourself, or add a way around it. Play only while its state is `Playing`. If Good Family is installed but unreachable, stop; only "not installed" means standalone.
- **No profile administration** here. Link to Good Family instead.
- **Development switches** (`--data`, `--family-store`, `--self-test`) must stay limited to debug builds.
- **Packages:** `packages/` holds exact upstream builds. Never edit or rebuild them here. After an update, record version, commit and SHA-256 in docs/GOOD-GAMES.md.
- **Saves:** one per player, by profile GUID. Changes to `PlayerSave` must still read older saves. Never silently replace a damaged or newer save.
- **Achievements** unlock frames but never equip them.
- **Privacy:** offline; no ads, purchases, telemetry, accounts or backend. Never log PINs, names, profile IDs or photos. Keep PRIVACY.md true.
- **Tests** never touch the real family store. Use temporary folders.
- **Originality:** no copied look, stages, sounds or artwork; no paid or downloaded art. Preserve LICENSE and keep THIRD_PARTY_NOTICES.md current.
- **Gameplay** (physics, steering, three trays) was tuned with the owner. Do not change its feel as a side effect.
- **Permanent:** app ID `com.phillipfisher.goodgulp`, game ID `good-gulp`. Never change them.
- **Icon:** the owner chose the Good.Games Good Gulp icon; see `assets/brand`. Do not alter it.
- Out of scope unless asked: multiplayer, level editor, public store release, changes to signing.

## Structure

- `scripts/Core`: game rules, no engine types.
- `scripts/Players`: saves, achievements, session host, strings and colors, no engine types.
- `scripts/Family`: the thin Godot side of Good Family: locators, dispatcher, picker and PIN screens.
- `scripts/App.cs`: decides what is on screen, and handles app lifecycle. `scripts/Menus.cs`: menus.
- Keep components small and clear; no unnecessary packages or frameworks.

## Before you finish

Commit to `main` and push; no pull requests. When the game changed and the checks pass, offer to start the iOS TestFlight action. The three Apple actions follow Good.Games `docs/APPLE-WORKFLOWS.md`: change only the adapters in `.github/scripts/good-games`, and update the pinned commit on purpose. Never apply store metadata or upload pictures without the owner's OK.

Run the rules tests and all six self-test parts, on exported Windows and Linux builds when they changed. Look at screenshots after UI changes, in light, dark, large text and landscape. Never claim a device or export passed when it was not run. Update README results honestly. Never commit build output, `android/`, keys or credentials.
