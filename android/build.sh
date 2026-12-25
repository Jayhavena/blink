#!/usr/bin/env bash
# Requires Node 22, JDK 17+, Android SDK 35, Build Tools 35.0.0 and zip.
# Pass paths to a private PKCS12 keystore and its password file outside the repo.
set -euo pipefail
: "${ANDROID_HOME:?Set ANDROID_HOME}"
mode=${1:-local}
case "$mode" in
  local)
    : "${BLINK_KEYSTORE:?Set BLINK_KEYSTORE}"
    : "${BLINK_PASSWORD_FILE:?Set BLINK_PASSWORD_FILE}"
    ;;
  --unsigned|--unsigned-smoke) ;;
  *) echo 'Unexpected build mode' >&2; exit 2 ;;
esac
export PATH="$ANDROID_HOME/build-tools/35.0.0:$PATH"
platform="$ANDROID_HOME/platforms/android-35/android.jar"
cd "$(dirname "$0")/.."
npm run verify
if [[ "$mode" != --unsigned-smoke ]] && { ! grep -qE 'sb_publishable_[A-Za-z0-9_-]{15,}' dist/assets/*.js || ! grep -qE 'https://[a-z0-9]+[.]supabase[.]co' dist/assets/*.js; }; then
  echo 'Missing bundled Supabase configuration. Check .env.local.' >&2
  exit 1
fi

work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
mkdir -p "$work"/{classes,dex,web,generated}
cp -r dist/{index.html,assets} android/registerSW.js "$work/web/"
aapt2 compile --dir android/res -o "$work/res.zip"
aapt2 link -I "$platform" --manifest android/AndroidManifest.xml \
  -A "$work/web" --java "$work/generated" -o "$work/base.apk" "$work/res.zip"
javac --release 11 -encoding UTF-8 -classpath "$platform" -d "$work/classes" \
  "$work/generated/io/github/jayhavena/blink/R.java" android/src/*.java
jar cf "$work/classes.jar" -C "$work/classes" .
d8 --release --min-api 28 --lib "$platform" --output "$work/dex" "$work/classes.jar"
zip -qj "$work/base.apk" "$work/dex/classes.dex"
zipalign -f 4 "$work/base.apk" "$work/aligned.apk"
if [[ "$mode" != local ]]; then
  mkdir -p android/dist
  cp "$work/aligned.apk" android/dist/unsigned.apk
  exit 0
fi
apksigner sign --ks "$BLINK_KEYSTORE" --ks-pass "file:$BLINK_PASSWORD_FILE" \
  --v4-signing-enabled false --out "$work/Blink.apk" "$work/aligned.apk"
apksigner verify --verbose --print-certs "$work/Blink.apk"
zipalign -c 4 "$work/Blink.apk"
mkdir -p android/dist
cp "$work/Blink.apk" android/dist/Blink.apk
sha256sum android/dist/Blink.apk
