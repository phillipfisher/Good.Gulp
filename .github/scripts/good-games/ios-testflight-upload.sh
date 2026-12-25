#!/usr/bin/env bash
# Builds, signs, checks and uploads the iPhone app to TestFlight. Nothing is submitted for review or released.
set -euo pipefail
umask 077
source .github/scripts/good-games/app.sh
for name in APPLE_CERTIFICATE_BASE64 APPLE_CERTIFICATE_PASSWORD APPLE_PROVISIONING_PROFILE_BASE64 \
    APP_STORE_CONNECT_ISSUER_ID APP_STORE_CONNECT_KEY_ID APP_STORE_CONNECT_PRIVATE_KEY; do
  [ -n "${!name:-}" ] || { echo "::error::Missing secret $name."; exit 1; }
done
[[ "$APP_STORE_CONNECT_KEY_ID" =~ ^[A-Za-z0-9]+$ ]] || { echo "::error::Invalid App Store Connect key ID."; exit 1; }
source $here/setup.sh godot

# The helpers hand values on through this file.
GITHUB_ENV="$RUNNER_TEMP/good-gulp.env"; export GITHUB_ENV; : > "$GITHUB_ENV"
python3 $here/ios-version.py
bash $here/ios-signing.sh
while IFS= read -r line; do export "${line?}"; done < "$GITHUB_ENV"
unset APPLE_CERTIFICATE_BASE64 APPLE_CERTIFICATE_PASSWORD APPLE_PROVISIONING_PROFILE_BASE64

python3 $here/ios-preset.py "application/version=$APP_BUILD_NUMBER" \
  "application/code_sign_identity_release=$SIGNING_IDENTITY" "application/provisioning_profile_uuid_release=$PROFILE_UUID"
bash $here/ios-export.sh release build/ios/GoodGulp.ipa
python3 $here/ios-verify-ipa.py

key="$HOME/.appstoreconnect/private_keys/AuthKey_$APP_STORE_CONNECT_KEY_ID.p8"
mkdir -p "$(dirname "$key")"
trap 'rm -f "$key"' EXIT
printf '%s\n' "$APP_STORE_CONNECT_PRIVATE_KEY" | tr -d '\r' > "$key"
unset APP_STORE_CONNECT_PRIVATE_KEY
xcrun altool --upload-app --type ios --file build/ios/GoodGulp.ipa \
  --apiKey "$APP_STORE_CONNECT_KEY_ID" --apiIssuer "$APP_STORE_CONNECT_ISSUER_ID" --output-format json | tee "$RUNNER_TEMP/receipt.json"
mkdir -p artifacts/ios
cp build/ios/GoodGulp.ipa artifacts/ios/
python3 $here/ios-delivery.py "$RUNNER_TEMP/receipt.json" artifacts/ios/delivery.json
