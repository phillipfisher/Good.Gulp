# Good Gulp — Claude Code instructions

Implement the playable proof of concept defined in [docs/POC.md](docs/POC.md). This is an experiment, not a production game. The owner delegates reversible design and implementation decisions to you. Do not ask for routine choices; use sensible defaults, record deviations, and only stop for genuinely blocking missing tools/credentials or irreversible actions.

## Non-negotiable
- All gameplay code in C#, using Godot 4 .NET (stable, not preview); pin exact working editor, matching export templates and .NET SDK versions in README and project files.
- Target Windows, macOS, Linux, Android, iOS. Desktop first, then prove Android/iOS export feasibility early. No browser requirement. Do not substitute a non-C# game engine or GDScript.
- Offline, family-friendly, no ads, purchases, telemetry, accounts, analytics, native plugins or backend.
- Original visual design, code and assets. Do not reproduce any existing game's look, UI, stages, sounds or artwork.
- Preserve the existing LICENSE; include applicable engine/dependency notices. No paid or downloaded art packs.
- Keep the prototype tiny; do not implement a production architecture, release automation, multiplayer, save system, monetization, level editor or store submission.

## Execution
1. Inspect toolchain and repository; create a working branch. Read docs/POC.md and assets/poc/README.md. Use actual supplied scene assets and board data.
2. Create a Godot .NET project at repository root. Use Compatibility renderer, C# code with small clear components, ordinary Godot nodes and signals; no unnecessary packages or abstract frameworks. Append Godot cache and local export credential ignores without removing existing ignores.
3. Build the playable loop; tune responsiveness and collection feel before adding polish. Use self-generated simple sounds, optionally disable audio and haptics (haptics optional and only if supported).
4. Add deterministic automated checks as specified; run builds, engine smoke checks and hands-on verification when available. Document exact commands/results. Never claim a device or export test passed when unavailable.
5. Commit source and assets (not editor cache, build output, signing keys or credentials). Update README with setup, controls, build/export instructions, known limitations and exact status by platform. Provide an honest PoC verdict and prioritized next steps. Stop once the acceptance checklist passes or blockers are documented; no app store publishing.

Suggested initial prompt: "Read CLAUDE.md and docs/POC.md and implement the complete playable PoC. Make routine decisions yourself. Build and test it; document real results and any blockers. Do not expand the scope."
