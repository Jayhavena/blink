#!/usr/bin/env bash
set -eu
cd "$(dirname "$0")"
out=$(mktemp -d)
here=$PWD
dotnet run --project Checks -c Release
dotnet publish App -c Release -r win-x64 --self-contained true -o "$out/app"
cp README.md "$out/app/README.md"
cd "$out/app"
for f in Blink.exe Blink.dll PresentationFramework.dll coreclr.dll; do test -s "$f"; done
zip -qr ../Blink-win-x64.zip .
cd ..
unzip -tq Blink-win-x64.zip
python3 "$here/check-package.py" Blink-win-x64.zip
sha256sum "$out/Blink-win-x64.zip"
