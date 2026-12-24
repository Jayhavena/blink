#!/usr/bin/env bash
# Run after build.sh. All HTTPS requests terminate in an in-process fixture.
set -euo pipefail
cd "$(dirname "$0")"
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
apk=${1:-dist/Blink.apk}
sed 's|static final String ORIGIN = .*;|static final String ORIGIN = "https://fixture.invalid";|' src/ApkRelease.java >"$work/ApkRelease.java"
javac --release 11 -d "$work" "$work/ApkRelease.java" src/UpdateGate.java tests/ReleaseTest.java
if [[ $# -eq 2 ]]; then
  cp "$2" "$work/latest.txt"
else
  python3 - "$apk" "$work/latest.txt" <<'PYTHON'
import hashlib, runpy, sys
from pathlib import Path
apk = Path(sys.argv[1])
code, version, _ = runpy.run_path("prepare-release.py")["inspect"](apk)
record = f"blink-v1 {code} {version} {apk.stat().st_size} {hashlib.sha256(apk.read_bytes()).hexdigest()}"
Path(sys.argv[2]).write_bytes(record.encode("ascii"))
PYTHON
fi
java -cp "$work" io.github.jayhavena.blink.ReleaseTest "$work/cache" "$apk" "$work/latest.txt"
