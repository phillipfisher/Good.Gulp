#!/usr/bin/env bash
# Photographs the real game on a new simulator and lays the pictures out for the App Store.
# The game itself walks through its screens (scripts/StoreTour.cs, left out of release builds) with invented players.
set -euo pipefail
source .github/scripts/good-games/app.sh
: "${CAPTURE_DEVICE:?}" "${CAPTURE_DIR:?}"
mkdir -p "$CAPTURE_DIR/raw" "$CAPTURE_DIR/store"
source $here/setup.sh godot
python3 -m venv "$tools/venv"
"$tools/venv/bin/pip" install -q --disable-pip-version-check pillow==12.0.0

python3 $here/ios-preset.py application/export_project_only=true
bash $here/ios-export.sh debug build/simulator/GoodGulp.ipa
bash $here/ios-accesskit-stub.sh build/simulator build/accesskit-stub.o
xcodebuild -project build/simulator/GoodGulp.xcodeproj -scheme GoodGulp -configuration Debug \
  -sdk iphonesimulator -destination 'generic/platform=iOS Simulator' -derivedDataPath build/derived \
  ARCHS=x86_64 CODE_SIGN_STYLE=Manual CODE_SIGN_IDENTITY=- PROVISIONING_PROFILE= PROVISIONING_PROFILE_SPECIFIER= DEVELOPMENT_TEAM= \
  OTHER_LDFLAGS="\$(inherited) $PWD/build/accesskit-stub.o" -quiet build 2>&1 | grep -v 'ld: warning: ignoring file' | tail -60
app=$(find build/derived/Build/Products -maxdepth 2 -name '*.app' | head -1)

# macOS has no timeout command.
limit() { perl -e 'alarm shift; exec @ARGV or die "$!"' "$@"; }
step() { echo "== $(date +%T) $*"; }
sim= stream=
finish() {
  [ -z "$stream" ] || kill "$stream" 2>/dev/null || true
  [ -z "$sim" ] || limit 90 xcrun simctl delete "$sim" || true
}
trap finish EXIT

# The simulator library in Godot 4.8 is Intel only; Rosetta runs it on iOS 18, not on newer systems.
picked=$(xcrun simctl list runtimes ios available -j | python3 -c '
import json, re, sys
wanted = {"iphone": r"iPhone 16 Pro Max", "ipad-13": r"iPad Pro 13-inch \(M4\)"}[sys.argv[1]]
runtimes = [r for r in json.load(sys.stdin)["runtimes"] if "iOS-18" in r["identifier"]]
found = [(r, d) for r in runtimes for d in r["supportedDeviceTypes"] if re.match(wanted, d["name"])]
if not found:
    sys.exit(f"No iOS 18 simulator for {wanted}; choose another runner.")
runtime, device = found[-1]
print(runtime["identifier"], device["identifier"], runtime["version"], device["name"], sep="\t")' "$CAPTURE_DEVICE")
IFS=$'\t' read -r runtime type version name <<<"$picked"
step "$name, iOS $version"
sim=$(limit 120 xcrun simctl create GoodGulpStore "$type" "$runtime")
limit 600 xcrun simctl bootstatus "$sim" -b > /dev/null
xcrun simctl ui "$sim" appearance light
step install
limit 300 xcrun simctl install "$sim" "$app"

log="$CAPTURE_DIR/game.log"
# Godot prints to the system log on iOS (at info level), not to the console.
xcrun simctl spawn "$sim" log stream --level debug --style compact --predicate "subsystem == '$APP_BUNDLE_ID'" > "$log" 2>&1 &
stream=$!
sleep 3
start() { limit 120 xcrun simctl launch --terminate-running-process "$sim" "$APP_BUNDLE_ID" --accessibility disabled "$@"; }
failed() {
  echo "::error::$1"; grep -vE 'RGBAFloat|backtrace|\[0\]' "$log" | tail -60
  limit 60 xcrun simctl io "$sim" screenshot "$CAPTURE_DIR/failed.png" || true
  exit 1
}

if [ "$CAPTURE_DEVICE" = iphone ]; then
  step "normal start with the shared family"
  start
  for ((i = 0; ; i++)); do
    grep -q 'Family: Playing, Shared' "$log" && break
    [ $i -lt 400 ] || failed "The game did not reach its menu."
    sleep 1
  done
  find "$(limit 60 xcrun simctl get_app_container "$sim" "$APP_BUNDLE_ID" "$APP_GROUP_ID")" -name family.db | grep -q . || failed "No shared family store in the App Group."
fi

step "tour"
start -- --self-test=store
data=$(limit 60 xcrun simctl get_app_container "$sim" "$APP_BUNDLE_ID" data)
for ((i = 0; ; i++)); do
  while IFS= read -r ready; do
    shot=$(basename "$ready" .ready); shot=${shot#capture-}
    sleep 1
    limit 60 xcrun simctl io "$sim" screenshot --type=png "$CAPTURE_DIR/raw/$shot.png"
    rm "$ready"
    step "$shot"
  done < <(find "$data" -name 'capture-*.ready')
  grep -q 'SELF-TEST PASSED' "$log" && break
  ! grep -qE 'SELF-TEST FAILED' "$log" || failed "The tour failed."
  [ $i -lt 3000 ] || failed "The tour did not finish."
  sleep 1
done
"$tools/venv/bin/python" $here/store-pictures.py "$CAPTURE_DIR" "$CAPTURE_DEVICE" "$name" "iOS $version"
