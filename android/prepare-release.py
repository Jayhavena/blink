"""Create a local release directory only. Never sign, upload or fetch a key."""
import hashlib
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

PACKAGE = "io.github.jayhavena.blink"
TOOLS = Path(os.environ["ANDROID_HOME"]) / "build-tools" / "35.0.0"


def inspect(apk):
    def run(tool, *args):
        return subprocess.check_output([TOOLS / tool, *args, apk], text=True)

    if not 0 < apk.stat().st_size <= 64 * 1024 * 1024:
        raise ValueError("APK size outside client limits")
    certificates = run("apksigner", "verify", "--verbose", "--print-certs")
    signers = re.findall(r"^Signer #\d+ certificate SHA-256 digest: ([0-9a-f]{64})$", certificates, re.M)
    if len(signers) != 1:
        raise ValueError("expected one signing certificate")
    run("zipalign", "-c", "4")
    manifest = run("aapt2", "dump", "badging")
    match = re.match(r"package: name='([^']+)' versionCode='([1-9][0-9]{0,9})' versionName='([0-9]{1,4}(?:[.][0-9]{1,4}){2})'", manifest)
    if not match or match[1] != PACKAGE or int(match[2]) > 2_100_000_000:
        raise ValueError("unexpected package or version")
    return int(match[2]), match[3], signers[0]


def prepare(previous, candidate, destination):
    old_code, _, signer = inspect(previous)
    if destination.exists():
        raise ValueError("use a new output directory")
    with tempfile.TemporaryDirectory(dir=destination.parent) as tmp:
        staging = Path(tmp) / "android"
        staging.mkdir()
        apk = staging / "candidate.apk"
        shutil.copyfile(candidate, apk)
        code, name, new_signer = inspect(apk)
        if signer != new_signer or code <= old_code:
            raise ValueError("wrong signing certificate or non-increasing versionCode")
        digest = hashlib.sha256(apk.read_bytes()).hexdigest()
        record = f"blink-v1 {code} {name} {apk.stat().st_size} {digest}\n"
        apk.rename(staging / f"Blink-{code}.apk")
        (staging / "latest.txt").write_bytes(record.encode("ascii"))
        staging.rename(destination)
        print(record, end="")


if __name__ == "__main__":
    if len(sys.argv) != 4:
        sys.exit("Usage: python3 prepare-release.py TRUSTED_PREVIOUS.apk NEW.apk NEW_OUTPUT_DIR")
    try:
        prepare(*map(Path, sys.argv[1:]))
    except (ValueError, OSError, subprocess.CalledProcessError) as error:
        sys.exit(str(error))
