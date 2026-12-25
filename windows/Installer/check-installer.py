"""Offline checks of installer inputs/config and optional freshly published payload.

These checks don't compile Inno Setup or exercise Windows Explorer, shortcuts,
pinning, the running-app guard or Windows WPF UI.
"""
from __future__ import annotations

import argparse
import configparser
import json
from pathlib import Path
import re
import struct

HERE = Path(__file__).resolve().parent
TRIAL = HERE.parent / "Trial"
REQUIRED = {
    "BlinkTrial.exe", "BlinkTrial.dll", "Core.dll", "BlinkTrial.deps.json",
    "BlinkTrial.runtimeconfig.json", "PresentationFramework.dll", "PresentationCore.dll",
    "WindowsBase.dll", "System.Windows.Forms.dll", "hostfxr.dll", "hostpolicy.dll",
    "coreclr.dll", "wpfgfx_cor3.dll", "README.md", "SYNC.md", "Lucide-LICENSE.txt",
}


def require(condition: bool, message: str) -> None:
    if not condition:
        raise ValueError(message)


def check_definition() -> None:
    iss = (HERE / "Blink.iss").read_text(encoding="utf-8-sig")
    app_id = re.search(r'^#define BlinkAppId "([^"]+)"$', iss, re.M).group(1)
    identity = (TRIAL / "DesktopIdentity.cs").read_text(encoding="utf-8-sig")
    entry = (TRIAL / "TrialCapture.cs").read_text(encoding="utf-8-sig")
    properties = configparser.ConfigParser(interpolation=None, comment_prefixes=(";",))
    # Inno sections after [Setup] use a different syntax from INI.
    setup = iss.split("[Setup]", 1)[1].split("[Languages]", 1)[0]
    properties.read_string("[Setup]" + setup)
    props = properties["Setup"]

    require(f'AppUserModelId = "{app_id}"' in identity, "app and shortcut AppUserModelIDs differ")
    require(props["appid"] == "{#BlinkAppId}", "installer identity not stable")
    require(props["defaultdirname"] == r"{localappdata}\Programs\Blink", "unexpected install directory")
    require(props["privilegesrequired"] == "lowest", "installer requests elevated privileges")
    require(props["usepreviousappdir"] == props["useprevioustasks"] == "yes", "upgrade does not preserve choices")
    require(props["closeapplications"] == props["restartapplications"] == "no", "installer can close/restart app")
    require(props["architecturesallowed"] == "x64compatible", "package architecture not constrained")
    require(props["minversion"] == "10.0.22000", "installer is not constrained to Windows 11")
    require(f'RunningMutex = @"{props["appmutex"]}"' in identity, "running app guard does not match")
    wake = re.search(r'WakeEvent = @"([^"]+)"', identity).group(1)
    require("DesktopIdentity.WakeEvent" in entry and f"'{wake}'" in iss, "old portable guard does not match")
    require(entry.index("DesktopIdentity.Register();") < entry.index("RunResident("),
            "shell identity must be set before WPF starts")
    require("using var running = DesktopIdentity.MarkRunning();" in entry, "installer mutex not held")
    require("SetCurrentProcessExplicitAppUserModelID(AppUserModelId)" in identity, "shell identity not applied")

    icons = iss.split("[Icons]", 1)[1].split("[Run]", 1)[0]
    shortcut_lines = [line for line in icons.splitlines() if line.strip()]
    require(len(shortcut_lines) == 2, "unexpected shortcut count")
    require(all('Filename: "{app}\\{#BlinkExe}"' in line and 'AppUserModelID: "{#BlinkAppId}"' in line
                for line in shortcut_lines), "shortcut executable or AppUserModelID differs")
    require('Name: "{userprograms}\\Blink"' in shortcut_lines[0] and "Tasks:" not in shortcut_lines[0],
            "Start shortcut must always exist")
    require('Name: "{userdesktop}\\Blink"' in shortcut_lines[1] and "Tasks: desktopicon" in shortcut_lines[1],
            "desktop shortcut task missing")
    tasks = iss.split("[Tasks]", 1)[1].split("[Files]", 1)[0]
    require('Name: "desktopicon"' in tasks and "unchecked" not in tasks, "desktop shortcut not default-on")
    files = iss.split("[Files]", 1)[1].split("[Icons]", 1)[0]
    require('Source: "{#PublishDir}\\*"; DestDir: "{app}"' in files, "unexpected payload mapping")
    require("[UninstallDelete]" not in iss and "[InstallDelete]" not in iss and "[Registry]" not in iss,
            "installer contains an unexpected deletion or registry mutation")
    require("InfoAfterFile=Pin-guide.txt" in iss and (HERE / "Pin-guide.txt").is_file(), "pin guidance missing")
    require("taskbarpin" not in iss.lower() and "Taskband" not in iss, "unsupported automatic pinning")
    require("function PrepareToInstall" in iss and "function InitializeUninstall" in iss
            and iss.count("TrialRunning") >= 3, "running-portable guard omitted")
    print("PASS installer configuration, x64 per-user scope, data preservation, entry identity and shortcut policy")


def check_payload(payload: Path) -> None:
    require(payload.is_dir(), "publish payload not found")
    for file in REQUIRED:
        path = payload / file
        require(path.is_file() and path.stat().st_size > 0, f"missing or empty publish file: {file}")
    for path in payload.rglob("*"):
        require(not path.is_symlink(), f"unexpected symlink: {path.name}")
        if path.is_file():
            name = path.name.lower()
            require(not (name.endswith((".draft", ".pfx", ".p12", ".keystore", ".jks"))
                         or (name.startswith("trial-") and name.endswith(".json"))
                         or name.startswith(".env") or name in ("desktop.json", "local.json", "account.json", "session.json")),
                    f"unexpected data or secret-like file: {path.name}")
    defaults = payload / "blink-cloud-defaults.json"
    if defaults.is_file():
        cfg = json.loads(defaults.read_text(encoding="utf-8-sig"))
        require(set(cfg) == {"Project", "PublicKey"}
                and re.fullmatch(r"https://[a-z0-9-]+\.supabase\.co", cfg["Project"]) is not None
                and re.fullmatch(r"sb_publishable_[A-Za-z0-9_-]{10,512}", cfg["PublicKey"]) is not None,
                "packaged cloud defaults must contain only public client settings")
    app = (payload / "BlinkTrial.exe").read_bytes()
    pe = struct.unpack_from("<I", app, 60)[0]
    require(app[:2] == b"MZ" and app[pe:pe + 6] == b"PE\0\0\x64\x86"
            and b"BlinkTrial.dll\0" in app, "not the x64 BlinkTrial apphost")
    runtime = json.loads((payload / "BlinkTrial.runtimeconfig.json").read_text(encoding="utf-8-sig"))["runtimeOptions"]
    names = {framework["name"] for framework in runtime["includedFrameworks"]}
    require({"Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App"} <= names, "not self-contained")
    deps = json.loads((payload / "BlinkTrial.deps.json").read_text(encoding="utf-8-sig"))
    target = deps["runtimeTarget"]["name"]
    require(target.endswith("/win-x64"), "wrong dependency target")
    for library in deps["targets"][target].values():
        for group in ("runtime", "native"):
            for path in library.get(group, {}):
                name = Path(path).name
                require(name == "_._" or (payload / name).is_file(), f"missing dependency: {path}")
    print("PASS published x64 Windows apphost, full desktop runtime, dependency manifest and data exclusions")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--payload", type=Path)
    args = parser.parse_args()
    check_definition()
    if args.payload is not None:
        check_payload(args.payload)
