# Good Gulp in the Good Games ecosystem

Reviewed 24 December 2026.

## Upstream versions

| Repository | Commit reviewed | Version |
| --- | --- | --- |
| [Good.Games](https://github.com/phillipfisher/Good.Games) | `c2b3e1bd7c2ed67c39a999ec02b15be7582741e2` | 1.8.0 |
| [Good.Frame](https://github.com/phillipfisher/Good.Frame) | `2f61f638e66a8e4bbbbdfe72276a991fe6fa406a` | 0.1.0-preview.1, catalog revision 1 |
| [Good.Family](https://github.com/phillipfisher/Good.Family) | `cbc075ab4d3e8adb4c1aeffd64f58f691829deeb` | 0.1.0-preview.1 |

Work began on Good.Family `3caf60a833ccf658af8ab3b4313c099dc76c3818`. The later commits change its app, documents and license metadata, but not the Core, Storage or Client code.

Packages used, copied unchanged from the builds Good Pixel uses:

| Package 0.1.0-preview.1 | Built from | SHA-256 |
| --- | --- | --- |
| Good.Frame | `692f804f592dacf25c3d8443dc0f72e7bbd0bf67` | `5c3a847fa80e24ff5e5ef73a028bd76c0ef11b9b7a8f66b8c7531969396fabc2` |
| Good.Family.Client | `b3db8932756fc84908659022c32989c5409400bd` | `40c5de2600238d5ba5d8378e83ca381dff739c20b57ec62d26e59caa1c5100e6` |
| Good.Family.Core | same | `6c8447429c14746cf711cb44e4b797d59e4bcfbb22ac7bf79b641a5c5493325e` |
| Good.Family.Storage | same | `764837f7c2d10c589f00bb470bb06c67d2157e9dfb7d0784b10e918e1aabb1e2` |

The permanent game ID is `good-gulp`, from Good.Frame's `catalog/games.json`.

## How Godot and Good.Frame fit together

Good.Frame's game shell, picker and avatar views are .NET MAUI controls, and MAUI cannot draw inside a Godot window. The logic behind them does not need MAUI. Good Gulp therefore references the real packages on .NET 11 and replaces only what touches the screen or the platform.

| Used directly from the packages | Written here for Godot |
| --- | --- |
| `FamilyClient`: sessions, PINs, limits, extensions, locking, migration | `FamilyGate`: picker, PIN, extra time and error screens |
| `SqliteFamilyStore`, `FamilyProtocolClient`, `FamilyPlatform` | `DesktopFamilyLocator`, `AndroidFamilyLocator`, `AppleFamilyLocator`, `GodotDispatcher` |
| `FamilyStrings`, avatar pictures | `AvatarView`, `Screen` (theme and controls) |
| `PlayerFolders`, `AvatarFrameState`, `AvatarFrameStrings` | `PlayerHost`, `SaveStore`, frame drawing |

There is no second copy of the family rules. MAUI assemblies come along as a passive dependency.

| Platform | Players come from |
| --- | --- |
| Windows | The shared store at the location the official client uses, opened through its store class. It is created on first start, as the official client does |
| Android | The Good Family app's content provider. Not installed means standalone. Disabled, failing or signed differently is an error, never standalone |
| macOS, Linux | Standalone: Good Family does not exist there |
| iOS | The shared store in the App Group `group.com.phillipfisher.goodgames`, opened through its store class like the official client. The folder is found through the Objective-C runtime, without a native plugin. A build without the App Group refuses to start play |

## Behavior

- Play runs only while the client says `Playing`. Expiry, a block or a removed player saves the round and returns to the picker.
- Background time is free, and PIN players lock after the delay set in Good Family. Desktop windows count as background when they lose focus.
- Each player has their own rounds on all three trays, best times, settings, achievements and equipped frame, in `players/<id>/save.json`. Writes are atomic with one backup. Damaged or newer saves are refused, not replaced.
- A standalone save moves to the shared player when Good Family is installed. If both exist, a person chooses and the other is kept.
- Clearing a tray or finding every place on the map unlocks a frame. Frames are never equipped automatically.
- Versions before 0.2.0 saved nothing, so there is no older progress to convert.

## Standards

| Standard | State |
| --- | --- |
| Free, no ads, purchases, accounts or tracking, offline | Met. The APK has no internet permission |
| Slogan and names | Met, on the About page |
| App icon | The Good.Games Good Gulp icon, approved in its catalog; see [assets/brand](../assets/brand/README.md) |
| Contrast (WCAG AA), light and dark | Tested for menu colors |
| Larger text, reduced motion, sound and haptics switches | Present. Sound and haptics are independent |
| Touch targets | At least 48 dp, tested in portrait and landscape |
| Keyboard | Menus and play work without a mouse |
| Screen readers | Names and announcements are set. **Never tried with a real screen reader** |
| Localization | English only. Text is collected in `Strings.cs` and `FamilyStrings` |
| Music | None, so there is no music switch |
| Apple actions | All three standard actions, pinned to the Good.Games commit above; see the [README](../README.md#apple-actions) |
| Shared palette and typography (new in Good.Games since 1.0.0) | **Not adopted yet.** Menus keep their earlier colors |

## Changes other repositories need

Nothing was changed there.

**Good.Frame and Good.Family**
1. Split the parts without UI (`FamilyClient`, contracts, `FamilyStrings`, `PlayerFolders`, `AvatarFrameState`) from MAUI. Good Gulp now ships MAUI assemblies it never uses.
2. Do not require MAUI's `ImageSource` in `AvatarFrame`. Good Gulp cannot fill `GameProfileInfo.Frame`.
3. Make the platform locators public and usable without .NET for Android, .NET for iOS or WinRT. The Windows one fails outside a Windows App SDK app.
4. Offer the built-in avatar pictures through a public API.
5. Also target .NET 10. That would avoid Godot's Gradle build on Android.
6. State what games should do on macOS and Linux.
7. Rebuild the packages with the corrected license, under a new version, and publish them so that games need no copies.

**Good.Games**
1. Record the Godot integration and the platforms it was tested on.
2. The website's Good Gulp privacy section still describes a prototype; it has to match [PRIVACY.md](../PRIVACY.md) before release.

**Owner decisions**
1. Sign Good Gulp and Good Family with the same Android key. Otherwise the game refuses to start play when Good Family is installed.
2. Change the catalog status from "planned" when it is released.
