#!/usr/bin/env bash
# Simulator check only. Godot 4.8 has an Intel engine library but no Intel AccessKit for the simulator,
# so this makes empty functions with the same names. The check runs with accessibility off.
# Usage: ios-accesskit-stub.sh exported-project-folder output.o
set -euo pipefail
source="$RUNNER_TEMP/accesskit-stub.c"
# nm reports an error for archive members it cannot read, after listing the others.
{ nm -gU "$1/AccessKit.xcframework/ios-arm64-simulator/libaccesskit.a" 2>/dev/null || true; } \
  | awk '$3 ~ /^_accesskit_/ { print "void *" substr($3, 2) "(void) { return 0; }" }' | sort -u > "$source"
echo "$(wc -l < "$source") functions"
test -s "$source"
xcrun --sdk iphonesimulator clang -arch x86_64 -mios-simulator-version-min=15.0 -w -c "$source" -o "$2"
