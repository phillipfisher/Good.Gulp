# App Store listing

`listing.json` is the source of the English (US) listing. The **Apple App Store Connect Metadata Upload** action compares it with App Store Connect and changes it only with `apply_changes`. It never picks a build, submits for review or releases.

`assets/iphone` and `assets/ipad` hold reviewed pictures from **Screenshot Maker**. Copy chosen files from its `store/` folder unchanged and add `assets/provenance.json`:

```json
{ "version": "1.0", "sourceSha": "…", "reviewedRun": "https://github.com/phillipfisher/Good.Gulp/actions/runs/…", "sha256": { "iphone/1-big-map.png": "…" } }
```

The action uploads only files listed there with the same checksum, and stops if the version already has other pictures.

## Version

App Store Connect has a draft for version 1.0; the game is still 0.2.0. Previews work, but the action refuses to apply anything until `config/version` in `project.godot` (and both presets) is 1.0.0. The owner decides when that is.

## Before the first public release

Only the owner can answer or confirm these in App Store Connect. None has been checked yet.

- [ ] Listing text and pictures reviewed
- [ ] Category (suggested: Games, Casual and Family) and age rating questionnaire
- [ ] Price: free, no in-app purchases; availability
- [ ] Content rights: original artwork, code and sounds; see [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md)
- [ ] App privacy: the app collects no data; see [PRIVACY.md](../PRIVACY.md)
- [ ] The website's Good Gulp privacy section still says "prototype" and has to describe the real app
- [ ] Encryption: the app declares that it uses no non-exempt encryption
- [ ] Build chosen by hand after testing it on a real iPhone and iPad
