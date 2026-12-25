#!/usr/bin/env bash
# Exports the iOS preset: ios-export.sh debug|release output.ipa
# Godot exits successfully even when the C# code was left out, so its log is checked too.
set -euo pipefail
mkdir -p "$(dirname "$2")"
"$GODOT" --headless --path . --import
"$GODOT" --headless --path . "--export-$1" iOS "$2" 2>&1 | tee "$RUNNER_TEMP/export.log"
if grep -q 'Export .NET Project' "$RUNNER_TEMP/export.log"; then
  echo "::error::Godot could not export the C# code."
  exit 1
fi
