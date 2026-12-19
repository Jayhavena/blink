"""Validate the actual archive after compression, including runtime and app host."""
from pathlib import Path
import json
import struct
import sys
import zipfile

with zipfile.ZipFile(Path(sys.argv[1])) as package:
    files = set(package.namelist())
    required = {"Blink.exe", "Blink.dll", "Core.dll", "Blink.runtimeconfig.json",
                "Blink.deps.json", "PresentationFramework.dll", "PresentationCore.dll",
                "System.Windows.Forms.dll", "hostfxr.dll", "hostpolicy.dll", "coreclr.dll",
                "WindowsBase.dll", "wpfgfx_cor3.dll", "README.md"}
    if required - files:
        raise ValueError(f"missing files: {required-files}")
    app = package.read("Blink.exe")
    offset = struct.unpack_from("<I", app, 60)[0]
    if app[offset:offset+6] != b"PE\0\0\x64\x86" or b"Blink.dll\0" not in app:
        raise ValueError("not an x64 Blink app host")
    runtime = json.loads(package.read("Blink.runtimeconfig.json"))["runtimeOptions"]
    frameworks = {item["name"] for item in runtime["includedFrameworks"]}
    if not {"Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App"} <= frameworks:
        raise ValueError("runtime is not self-contained")
    graph = json.loads(package.read("Blink.deps.json"))
    target = graph["runtimeTarget"]["name"]
    if not target.endswith("/win-x64"):
        raise ValueError(target)
    for library in graph["targets"][target].values():
        for group in ("runtime", "native"):
            for path in library.get(group, {}):
                if Path(path).name not in files and Path(path).name != "_._":
                    raise ValueError(f"missing {path}")
    print("PASS packaged x64 host, self-contained runtime and dependency manifest")
