"""Local APK verification and interactive RG DS deployment. No firmware writes."""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile

PACKAGE = "com.rgds.pokesavemanager"
OP = "MANAGE_EXTERNAL_STORAGE"
TARGET = ("anbernicrgds", "core", "1.5.2")


def run(*args):
    result = subprocess.run(args, capture_output=True, text=True, timeout=120)
    if result.returncode:
        # Avoid logging ADB identifiers or raw diagnostics.
        raise RuntimeError(f"{Path(args[0]).name} failed (exit {result.returncode}).")
    return result.stdout.strip()


def verify(apk):
    sdk = Path(os.getenv("ANDROID_HOME") or os.getenv("ANDROID_SDK_ROOT") or Path.home() / "Android/Sdk")
    versions = [p for p in (sdk / "build-tools").iterdir() if re.fullmatch(r'\d+\.\d+\.\d+', p.name)]
    if not versions:
        raise RuntimeError("Install Android SDK Build Tools.")
    tools = max(versions, key=lambda p: tuple(map(int, p.name.split('.'))))
    signer = tools / ("apksigner.bat" if os.name == "nt" else "apksigner")
    cert = run(signer, "verify", "--print-certs", apk)
    digest = re.search(r"Signer #1 certificate SHA-256 digest: ([0-9a-fA-F]{64})", cert)
    info = run(tools / ("aapt.exe" if os.name == "nt" else "aapt"), "dump", "badging", apk)
    if not digest or f"package: name='{PACKAGE}'" not in info or "native-code: 'arm64-v8a'" not in info:
        raise RuntimeError("Expected a signed PokéSaveManager ARM64 APK.")
    return digest[1]


def inspect(adb):
    def prop(name):
        return adb("shell", "getprop", name)

    target = tuple(prop("ro.gammaos." + key) for key in ("device", "variant", "build.version"))
    if target != TARGET:
        raise RuntimeError("Expected RG DS running GammaOS Core 1.5.2.")
    displays = sorted(set(re.findall(r'\bmDisplayId=(\d+)\b', adb("shell", "dumpsys", "display"))))
    if not {"0", "2"}.issubset(displays):
        raise RuntimeError("Unexpected display configuration. Check the RG DS panels.")
    installed = f"package:{PACKAGE}" in adb("shell", "pm", "list", "packages", PACKAGE).splitlines()
    mode = None
    if installed:
        response = adb("shell", "appops", "get", PACKAGE, OP)
        match = re.search(r'MANAGE_EXTERNAL_STORAGE: (\w+)', response)
        mode = match[1] if match else ("default" if "No operations" in response else "unknown")
    windows = adb("shell", "dumpsys", "window", "displays")
    upper = re.search(r'(?ms)^\s*Display: mDisplayId=2\b(.*?)(?=^\s*Display: mDisplayId=|\Z)', windows)
    focused = bool(upper and re.search(r'mCurrentFocus=Window\{[^\n]*\s' + re.escape(PACKAGE) + '/', upper[1]))
    return dict(target=list(target), displays=displays, installed=installed, storage=mode,
                upper_focus=focused, menu=prop("sys.gammaos.nano.menu_active"),
                control_center=prop("sys.gammaos.nano.cc.active"), drop_input=prop("sys.gammaos.nano.drop_input"))


def deploy(adb, action, apk):
    before = inspect(adb)
    print(json.dumps(before, indent=2))
    if action == "status":
        return
    if action == "grant":
        if not before["installed"] or before["storage"] not in ("default", "ignore", "deny"):
            raise RuntimeError("Storage access is already allowed, unavailable or unknown.")
        print(f"Allow all-files access. To revert, restore {OP} to {before['storage']} with appops.")
    folder = Path(tempfile.mkdtemp(prefix="pokesave-rgds-", dir=Path.home()))
    (folder / "before.json").write_text(json.dumps(before, indent=2))
    print(f"Saved preflight in {folder}")
    if action == "install":
        signer = verify(apk)
        if before["installed"]:
            paths = adb("shell", "pm", "path", PACKAGE).splitlines()
            if len(paths) != 1 or not paths[0].startswith("package:/"):
                raise RuntimeError("Cannot back up this installation as a single APK.")
            previous = folder / "previous.apk"
            adb("pull", paths[0][8:], str(previous))
            if verify(previous) != signer:
                raise RuntimeError("Signing key mismatch. Existing app left intact.")
            print("Update will stop the app. Save your work first. Reinstall previous.apk to revert if Android permits. App data is not backed up.")
        else:
            print("Install a new app. Uninstalling it later removes its private data.")
    if input(f"Type {action.upper()} to proceed: ") != action.upper():
        raise RuntimeError("Cancelled.")
    if inspect(adb) != before:
        raise RuntimeError("Device state changed. Repeat the preflight.")
    if action == "install":
        if verify(apk) != signer:
            raise RuntimeError("APK signer changed.")
        if "Success" not in adb("install", *(["-r"] if before["installed"] else []), str(apk)):
            raise RuntimeError("Android did not confirm installation.")
    else:
        adb("shell", "appops", "set", PACKAGE, OP, "allow")
    after = inspect(adb)
    (folder / "after.json").write_text(json.dumps(after, indent=2))
    if not after["installed"] or (action == "grant" and after["storage"] != "allow"):
        raise RuntimeError("Could not confirm the requested change.")
    print("Confirmed. Open PokéSaveManager from Nano > Game > Applications and run status.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["verify", "status", "install", "grant"])
    parser.add_argument("--apk", type=Path)
    parser.add_argument("--serial")
    args = parser.parse_args()
    if args.action in ("verify", "install") and not args.apk:
        parser.error("--apk is required")
    if args.action == "verify":
        verify(args.apk)
        return
    # Pin the transport without persisting a serial or silently switching devices.
    devices = [line.split() for line in run("adb", "devices", "-l").splitlines()[1:] if line.strip()]
    matches = [d for d in devices if len(d) >= 2 and (not args.serial or d[0] == args.serial)]
    if len(matches) != 1 or matches[0][1] != "device":
        raise RuntimeError("Select one authorized ADB device with --serial.")
    transport = next((f.split(":")[1] for f in matches[0] if f.startswith("transport_id:")), "")
    if not transport.isdigit():
        raise RuntimeError("ADB transport unavailable. Check platform-tools.")
    deploy(lambda *cmd: run("adb", "-t", transport, *cmd), args.action, args.apk)


if __name__ == "__main__":
    try:
        main()
    except (RuntimeError, OSError, EOFError) as exc:
        raise SystemExit(str(exc)) from None
    except subprocess.TimeoutExpired:
        raise SystemExit("Command timed out. Check device status before retrying.") from None
