#!/usr/bin/env bash
# Compares the listing with App Store Connect and, only when asked, applies it. Never submits or releases.
set -euo pipefail
source .github/scripts/good-games/app.sh
mode=preview
[ "${APPLY_CHANGES:-false}" != true ] || mode=apply
if [ "${UPLOAD_SCREENSHOTS:-false}" = true ] && [ $mode != apply ]; then
  echo "::error::Uploading screenshots requires apply_changes."; exit 1
fi
python3 $here/app-store-listing.py $mode
if [ "${UPLOAD_SCREENSHOTS:-false}" = true ]; then
  python3 $here/app-store-assets.py apply
fi
echo "Not managed here, see appstore/README.md: categories, price, availability, age rating, content rights, privacy answers, build selection."
