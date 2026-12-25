#!/usr/bin/env bash
# Checks appstore/listing.json, the reviewed pictures if they are to be uploaded, and the App Store client. No credentials.
set -euo pipefail
source .github/scripts/good-games/app.sh
python3 $here/app-store-listing.py validate
python3 $here/test-app-store-listing.py
python3 $here/test-app-store-assets.py
if [ "${UPLOAD_SCREENSHOTS:-false}" = true ] || [ -f appstore/assets/provenance.json ]; then
  python3 $here/app-store-assets.py validate
fi
