"""Assemble the web portion of a staged release and probe static files on loopback."""
import hashlib
from http.client import HTTPConnection
import json
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
import re
import shutil
import sys
from threading import Thread
from xml.etree import ElementTree
from zipfile import ZipFile

web = Path("dist")
site = Path(sys.argv[1])
channel = site / "blink/android"
latest = (channel / "latest.txt").read_bytes()
tag, code, name, size, digest = latest.decode("ascii").split()
manifest = ElementTree.parse("android/AndroidManifest.xml").getroot()
ns = "{http://schemas.android.com/apk/res/android}"


def require(valid, detail):
    if not valid:
        raise ValueError(detail)


require(tag == "blink-v1" and code == manifest.get(ns + "versionCode")
        and name == manifest.get(ns + "versionName"), "release does not match manifest")
apk = channel / f"Blink-{code}.apk"
require(set(channel.iterdir()) == {apk, channel / "latest.txt"}, "unexpected channel file")
with ZipFile(apk) as archive:
    require(archive.read("assets/index.html") == (web / "index.html").read_bytes(), "web/APK build mismatch")
    for asset in (web / "assets").iterdir():
        require(asset.is_file() and not asset.is_symlink() and
                archive.read("assets/assets/" + asset.name) == asset.read_bytes(), "web asset mismatch")

# Do not package arbitrary files copied by Vite from public/, or old release artifacts.
required = {"index.html", "manifest.webmanifest", "sw.js", "version.json", "_headers",
            "apple-touch-icon.png", "blink-192.png", "blink-512.png", "blink.svg"}
for path in web.rglob("*"):
    relative = path.relative_to(web).as_posix()
    require(not path.is_symlink(), "unexpected symlink")
    if relative == "assets" and path.is_dir():
        continue
    require(path.is_file() and (relative in required or
            re.fullmatch(r"assets/[a-zA-Z0-9_-]+[.](js|css)|workbox-[a-zA-Z0-9_-]+[.]js", relative)),
            "unexpected file in web output")
    (site / relative).parent.mkdir(exist_ok=True)
    shutil.copyfile(path, site / relative)
require(all((site / f).is_file() for f in required), "missing web output")
require((site / "_headers").read_bytes() == Path("public/_headers").read_bytes(), "headers missing")
lines = (site / "_headers").read_text().strip().splitlines()
metadata = "/blink/android/latest.txt"
require(lines[0] == metadata, "wrong metadata route")
headers = {}
for line in lines[1:]:
    key, value = line.strip().split(":", 1)
    require(line.startswith("  ") and key not in headers, "invalid header")
    headers[key] = value.strip()


class Static(SimpleHTTPRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=str(site), **kwargs)

    def log_message(self, *_):
        pass

    def end_headers(self):
        if self.path == metadata:
            for key, value in headers.items():
                if key.lower() != "content-type":
                    self.send_header(key, value)
        super().end_headers()


# Local static simulation only. No DNS or public requests, no redirect following.
with ThreadingHTTPServer(("127.0.0.1", 0), Static) as http:
    Thread(target=http.serve_forever, daemon=True).start()

    def get(path, expected=200):
        conn = HTTPConnection(*http.server_address, timeout=10)
        try:
            conn.request("GET", path)
            response = conn.getresponse()
            require(response.status == expected and not response.getheader("Location"), path)
            if path == metadata:
                for key in ("Cache-Control", "Netlify-CDN-Cache-Control"):
                    require(response.getheader(key) == "no-store", key)
            print(f"PASS local HTTP {response.status} {path}")
            return response.read()
        finally:
            conn.close()

    try:
        require(get(metadata) == latest, "metadata")
        body = get("/blink/android/" + apk.name)
        require(len(body) == int(size) and hashlib.sha256(body).hexdigest() == digest, "digest mismatch")
        get("/blink/android/Blink-0.apk", 404)
        require(get("/") == (web / "index.html").read_bytes(), "homepage")
        require(json.loads(get("/version.json?latest")) == json.loads(get("/version.json")), "web version")
        require(get("/sw.js") == (web / "sw.js").read_bytes(), "worker")
    finally:
        http.shutdown()
