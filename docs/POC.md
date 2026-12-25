# Good Gulp | PoC 0.1 — Toy Tray

> Kept for history. Since version 0.2.0 the game also has players, saves and menus; see [GOOD-GAMES.md](GOOD-GAMES.md).

## Question
Is moving a growing hole around a small 3D board to swallow objects genuinely fun, satisfying and predictable on a phone? Prove that before investing in art, levels, menus or release infrastructure.

## Experience
Open straight into a playable 3D toy tray. A dark circular opening with a mint rim starts near the bottom center. The tray contains 36 small colorful wooden toys in three sizes. Move around, collect the small ones, grow, collect larger toys, and clear the tray. Aim for a 30–90 second first playthrough; no timer, penalties, lives, score economy or failure state. A small "Collected 0 / 36" label and Restart button are sufficient. When all toys are collected, display "Tray cleared!" and Play again, restarting instantly. Elapsed time can be shown in the completion panel for playtesting only.

## Controls and camera
Portrait-first, responsive to landscape and window resizing. Orthographic slightly tilted top-down camera (e.g. 65° down from horizontal), fixed orientation, fit board and HUD at all supported aspect ratios. Use an XZ ground plane, Y up. Drag anywhere over the play area to move the hole relative to the drag (not teleport to finger); maintain active touch ID, ignore other touches, and stop on release/cancel. Translate screen motion to ground plane with camera ray/plane intersections. Use mouse drag on desktop and WASD/arrows as optional desktop controls. Ignore HUD touches and synthetic mouse duplicates. Clamp the center to the tray such that the current hole stays inside. Cap speed with delta time, smooth acceleration without noticeable lag; stop cleanly and never accumulate a stale target. Movement should be unambiguous, not a virtual joystick. Respect safe areas.

## Concrete rules & default tuning
- Board dimensions 12 × 16 world units; origin center; outer bounds x ±6, z ±8. Camera sees the entire board. Initial opening radius 0.65; max 1.5.
- Read assets/poc/toy-tray.json, whose explicit placements are an original test board. Each object has stable ID, type, X/Z position; dimensions, mesh resource, fit radius and growth weight are in the catalog. Mesh roots sit at floor level.
- Fit condition: opening radius >= object fit radius, and center distance <= opening radius - object fit radius + 0.10. A bounded attraction zone for eligible toys can pull them gently toward the opening, but not across the board. Large objects should never disappear until they fit. Noneligible pieces remain on board (small optional nudge only); no penalty for touching them.
- On reservation, mark toy as consuming exactly once. Count it and award growth once, at animation completion; finish the animation reliably even if the hole moves. Tween toy toward current aperture, tilt, lower below floor and scale down over ~0.25 s. Use eased animation and low-volume generated plop sound. Avoid popping, clipping artifacts and invisible objects. A shader-masked floor or dynamically generated annular/segmented board is acceptable; hole must visibly read as an opening and toys must disappear through it, not just vanish above a black disc. Use scripted collection, not full dynamic floor physics. Optional physics for visuals only; authoritative gameplay uses deterministic geometry.
- Growth target radius = min(1.50, sqrt(0.65^2 + 0.035 * sum(collected weights))). Smooth visual radius toward target ~0.15 s; use current visible radius for eligibility. Small weight 1; medium 2; large 4. Starting smalls alone unlock medium, and small + medium unlock large. Maintain a single authoritative collection state and block duplicate awards. Restart clears animations, input, objects, time and counters.
- Initial dimensions and placements are editable tuning defaults, not final design. Tune if first playthrough feels sticky; record changes and preserve guaranteed reachability.

## Visual direction
Distinct cozy handcrafted toy tray: warm cream board, subtle raised rounded-edge frame (nonblocking), pale teal backdrop, indigo opening, mint rim; soft ambient/directional light, simple matte colored sphere, cube and cylinder toys. Use provided original primitive scenes. No copied commercial interface, character, layout, icon or branding. No elaborate shaders, imported textures or image-generation dependency. Use Godot default font, generous touch targets and minimal UI. UI palette in JSON. Sound from short original synthesized plops; no music or external audio. Disable/toggle sound easily; keep audio feedback subtle. Haptics optional for pilot.

## Minimal implementation
- One Game scene with camera, light, tray, hole, toy container, and CanvasLayer HUD.
- Small C# scripts for game/session state, pointer input and motion, aperture rendering, collectible animation, HUD. Keep fit/growth pure and unit-testable. Use a simple self-test/headless runner or a small independent .NET test project (exclude its sources from game build); avoid complex architecture.
- Instantiate provided PackedScenes and place them from JSON; use world-space positions; ensure all remaining toys are reachable as radius grows (test edge positions and spacing).
- Reuse materials, no per-frame allocations in input/collection hot path. Iterate 36 toys; no need for pooling or spatial index. Target smooth 60 fps on available real hardware; report actual FPS/device if measured.
- Use local data only. Keep project launchable without network after installation/restore.

## Build strategy
Use latest stable supported Godot 4 .NET editor and matching templates, not nightly/preview. Select exact compatible SDK and pin it after verifying official documentation. Use Godot Compatibility renderer for broad device support. Document official installation and export steps. First compile and run Windows or available desktop; smoke-test Linux/macOS where available. Attempt an Android debug export with matching JDK/SDK and .NET workloads; attempt iOS export from macOS/Xcode with required workloads and development signing when available. Export templates and credentials must not be committed. If toolchain/device is not available, document exact blocker plus reproduction steps; do not silently declare mobile done. The Android/iOS C# export path is the platform-risk spike; verify before treating this as production-ready. Official guide: https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/

## Acceptance checklist
- [ ] Desktop editor opens and builds without errors; playable from launch.
- [ ] Touch and mouse use equivalent movement; UI touches do not move hole, multitouch and focus cancellation are clean, resize remains playable.
- [ ] Every small toy fits at start; mediums/large must wait until growth; every toy fits by end. All 36 can be collected, including edges. No double awards, stuck animations or game-breaking physics.
- [ ] Test exact fit boundary, ineligible/eligible alignment, duplicate reservations, growth monotonicity/cap, valid board data, reachability and complete/restart logic. Run automated checks. Test rapid drag, release, resize, and repeat restart three times.
- [ ] Clear board, completion, replay, and no forced timer. Offline launch works without ads/SDKs/network calls.
- [ ] Actual mobile export/build attempts and touch runtime checks recorded separately; list unavailable platforms honestly. Prefer >=30 fps sustained on a real test phone, aim for 60; no frame-rate claim without measurements.
- [ ] README includes setup/build/run and actual validation results. No credentials or generated binaries checked in.

## Go/no-go playtest
Ask owner and 2–3 family volunteers to play three rounds, without coaching except "drag anywhere to move." Record privately: did they understand the loop, clear the tray, encounter sticky movement/missed collections, voluntarily replay, and find the motion/feedback satisfying? No instrumentation or tracking SDK required. If core loop feels good and mobile export is viable, proceed to design discussion; if not, tune the loop or revisit engine before adding content. No full game scope yet.
