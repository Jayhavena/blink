#!/usr/bin/env bash
# Prepare one complete static deploy locally. Never invoke a deploy client.
set -euo pipefail
cd "$(dirname "$0")/.."
: "${TRUSTED_PREVIOUS_APK:?Set the absolute path to the trusted previous Blink APK}"
: "${BLINK_KEYSTORE:?Run in the original signing environment}"
: "${BLINK_PASSWORD_FILE:?Use the original signing environment}"
: "${ANDROID_HOME:?Set ANDROID_HOME}"
[[ "$TRUSTED_PREVIOUS_APK" = /* && -f "$TRUSTED_PREVIOUS_APK" ]] || { echo 'Previous APK unavailable' >&2; exit 1; }
[[ "$(node -p 'process.versions.node.split(".")[0]')" == 22 ]] || { echo 'Node 22 required' >&2; exit 1; }
# Verify the production source and correct WebView URL without opening either.
grep -Fq 'String ORIGIN = "https://cheerful-halva-5a1150.netlify.app";' android/src/ApkRelease.java
grep -Fq 'String HOME = "https://cheerful-halva-5a1150.netlify.app/";' android/src/MainActivity.java
node --test android/tests/retain-check.mjs
if [[ ! -d node_modules ]]; then npm ci; fi
bash android/build.sh
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
site="$work/site"
mkdir -p "$site/blink"
python3 android/prepare-release.py "$TRUSTED_PREVIOUS_APK" android/dist/Blink.apk "$site/blink/android"
read -r _ code _ < "$site/blink/android/latest.txt"
bash android/test-updates.sh "$site/blink/android/Blink-$code.apk" "$site/blink/android/latest.txt"
python3 android/check-site.py "$site"
# Keep generated JS out of the source tree and never overwrite a prior handoff.
out="$PWD/android/dist/Blink-site-$code-${work##*.}.zip"
test ! -e "$out"
(cd "$site" && zip -qr "$work/site.zip" .)
python3 -m zipfile -t "$work/site.zip"
mv "$work/site.zip" "$out"
printf 'Local review only. Nothing uploaded. Static site archive: %s\n' "$out"
