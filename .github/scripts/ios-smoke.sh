#!/usr/bin/env bash
# Runs the simulator build: the game has to reach its menu with the shared family store, then pass its family self-test.
set -euo pipefail
cd "$(dirname "$0")/../.."
id=com.phillipfisher.goodgulp
group=group.com.phillipfisher.goodgames
app=$1
out=build/ios-smoke; mkdir -p "$out"
# macOS has no timeout command.
limit() { perl -e 'alarm shift; exec @ARGV or die "$!"' "$@"; }
sim=
trap '[ -z "$sim" ] || limit 60 xcrun simctl delete "$sim" || true' EXIT
step() { echo "== $(date +%T) $*"; }

picked=$(xcrun simctl list runtimes ios available -j | python3 -c '
import json, re, sys
runtimes = json.load(sys.stdin)["runtimes"]
print([r["identifier"] for r in runtimes], file=sys.stderr)
runtime = [r for r in runtimes if sys.argv[1] in r["identifier"]][-1]
phones = [(int(m[1]), d["identifier"]) for d in runtime["supportedDeviceTypes"] if (m := re.fullmatch(r"iPhone (\d+)( Pro)?", d["name"]))]
print(runtime["identifier"], max(phones)[1])' "${SIM_RUNTIME:-iOS}")
read -r runtime type <<<"$picked"
step "$runtime $type"
sim=$(limit 120 xcrun simctl create GoodGulpSmoke "$type" "$runtime")
step boot
limit 420 xcrun simctl bootstatus "$sim" -b
step install
limit 300 xcrun simctl install "$sim" "$app"

launch() { # log name, seconds, text to wait for, arguments
  local log="$out/$1.txt" left=$2 text=$3; shift 3
  xcrun simctl terminate "$sim" "$id" 2>/dev/null || true
  # Godot prints to the system log on iOS (at info level), not to the console.
  xcrun simctl spawn "$sim" log stream --level debug --style compact --predicate "subsystem == '$id'" > "$log" 2>&1 &
  local stream=$!
  sleep 3
  limit 120 xcrun simctl launch "$sim" "$id" "$@"
  until grep -qE "$text" "$log"; do
    left=$((left - 1))
    if [ $left -le 0 ]; then
      limit 60 xcrun simctl io "$sim" screenshot "$out/failed.png" || true
      limit 60 sample GoodGulp 3 -file "$out/sample.txt" > /dev/null 2>&1 || echo "The game is not running."
      kill $stream 2>/dev/null || true
      echo "::error::Not reached in time: $text"; tail -60 "$log"
      find "$HOME/Library/Logs/DiagnosticReports" -name 'GoodGulp*' -exec head -c 6000 {} \; || true
      return 1
    fi
    sleep 1
  done
  kill $stream 2>/dev/null || true
}
step "normal start"
launch start 300 'Family: Playing, Shared' --accessibility disabled
sleep 4
limit 60 xcrun simctl io "$sim" screenshot "$out/menu.png"
container=$(limit 60 xcrun simctl get_app_container "$sim" "$id" "$group")
find "$container" -name family.db | grep . || { echo "::error::No shared store in the App Group"; exit 1; }
step "family self-test"
launch family 400 'SELF-TEST (PASSED|FAILED)' --accessibility disabled -- --self-test=family --no-3d
grep -E 'PASS|FAIL' "$out/family.txt"
grep -q 'SELF-TEST PASSED' "$out/family.txt"
