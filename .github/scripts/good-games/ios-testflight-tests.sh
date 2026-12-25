#!/usr/bin/env bash
# Tests the release source: rules, saves, the family client, the store listing and the version numbers.
set -euo pipefail
source .github/scripts/good-games/app.sh
source $here/setup.sh
GITHUB_ENV=/dev/null python3 $here/ios-version.py
dotnet run -c Release --project tests/GoodGulp.Tests
bash $here/app-store-metadata-validate.sh
