#!/usr/bin/env python3
"""Install Agora's desktop native plug-ins and repair local macOS builds."""

import argparse
from contextlib import contextmanager
from hashlib import sha256
from pathlib import Path, PurePosixPath
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import zipfile

ZIP_NAME = "Agora-RTC-Plugin.unitypackage"
ZIP_SHA256 = "be76609e3a3bcab6de99d2d397117050b53954d50e7aeb5d4565fcd542a2e53d"
PACKAGE_SHA256 = "d030534a202e9a8aa5e3d3aeb10680aab85eaaae019d11506e6e009b70970d61"
VENDOR_PLUGINS = "Assets/Agora-RTC-Plugin/Agora-Unity-RTC-SDK/Plugins/"
MAC_BUNDLE = "AgoraRtcWrapperUnity.bundle"
TARGETS = {
    "macos": ("macOS", "OSXUniversal", "AnyCPU", {MAC_BUNDLE}),
    "windows-x64": ("x86_64", "Win64", "x86_64", {"AgoraRtcWrapper.dll", "agora_rtc_sdk.dll"}),
}


def digest(path):
    """Compute the SHA-256 of the archive without loading it into memory."""
    with path.open("rb") as source:
        return sha256_file(source)


def sha256_file(source):
    """Hash an open binary file in bounded chunks."""
    result = sha256()
    for chunk in iter(lambda: source.read(1024 * 1024), b""):
        result.update(chunk)
    return result.hexdigest()


@contextmanager
def package_stream(path):
    """Open the validated Unity package directly or through its vendor ZIP."""
    if path.suffix.lower() == ".zip":
        with zipfile.ZipFile(path) as archive, archive.open(ZIP_NAME) as stream:
            yield stream
    else:
        with path.open("rb") as stream:
            yield stream


def plugin_paths(path, platform):
    """Index only the requested platform paths by their archive asset IDs."""
    prefix = VENDOR_PLUGINS + TARGETS[platform][0] + "/"
    assets = {}
    with package_stream(path) as stream, tarfile.open(fileobj=stream, mode="r|gz") as archive:
        for member in archive:
            asset_id, _, name = member.name.rpartition("/")
            if name != "pathname":
                continue
            relative = archive.extractfile(member).read().decode().strip()
            if not relative.startswith(prefix):
                continue
            relative = PurePosixPath(relative.removeprefix(prefix))
            if relative.is_absolute() or ".." in relative.parts:
                raise ValueError("Invalid plug-in path in archive")
            if not relative.parts:
                continue
            if platform == "macos" and relative.parts[0] == MAC_BUNDLE:
                # The vendor package stores aliases as full copies. Keep the canonical version.
                framework = next((i for i, part in enumerate(relative.parts) if part.endswith(".framework")), None)
                parts = relative.parts
                if framework is not None and len(parts) > framework + 1:
                    if parts[framework + 1:framework + 3] != ("Versions", "A"):
                        continue
                assets[asset_id] = relative
            elif platform == "windows-x64" and len(relative.parts) == 1 and relative.suffix.lower() == ".dll":
                assets[asset_id] = relative
    return assets


def write_metadata(path, data, platform):
    """Write metadata for a native plug-in enabled only in its standalone player."""
    match = re.search(rb"^guid: ([0-9a-f]{32})\s*$", data, re.MULTILINE)
    if not match:
        raise ValueError(f"Missing vendor GUID for {path.name}")
    guid = match[1].decode()
    _, target, cpu, _ = TARGETS[platform]
    folder_asset = "folderAsset: yes\n" if platform == "macos" else ""
    path.write_text(f"""fileFormatVersion: 2
guid: {guid}
{folder_asset}PluginImporter:
  externalObjects: {{}}
  serializedVersion: 2
  iconMap: {{}}
  executionOrder: {{}}
  isPreloaded: 0
  isOverridable: 0
  platformData:
  - first:
      '': Any
    second:
      enabled: 0
      settings: {{}}
  - first:
      Editor: Editor
    second:
      enabled: 0
      settings: {{}}
  - first:
      Standalone: {target}
    second:
      enabled: 1
      settings:
        CPU: {cpu}
""", encoding="utf-8")


def extract_plugins(path, platform, destination):
    """Copy native binaries and their player-only metadata into a staging directory."""
    assets = plugin_paths(path, platform)
    with package_stream(path) as stream, tarfile.open(fileobj=stream, mode="r|gz") as archive:
        for member in archive:
            asset_id, _, name = member.name.rpartition("/")
            if asset_id not in assets or not member.isfile():
                continue
            relative = assets[asset_id]
            output = destination.joinpath(*relative.parts)
            if name == "asset":
                output.parent.mkdir(parents=True, exist_ok=True)
                with output.open("wb") as target:
                    shutil.copyfileobj(archive.extractfile(member), target)
                output.chmod(0o755 if member.mode & 0o111 else 0o644)
            elif name == "asset.meta" and len(relative.parts) == 1:
                write_metadata(output.with_name(output.name + ".meta"), archive.extractfile(member).read(), platform)

    for name in TARGETS[platform][3]:
        if not (destination / name).exists() or not (destination / (name + ".meta")).is_file():
            raise ValueError(f"Native plug-in {name} is missing from the archive")

    if platform == "macos":
        for framework in (destination / MAC_BUNDLE / "Contents/Frameworks").glob("*.framework"):
            versions = framework / "Versions"
            (versions / "Current").symlink_to("A", target_is_directory=True)
            for entry in (versions / "A").iterdir():
                (framework / entry.name).symlink_to("Versions/Current/" + entry.name, target_is_directory=entry.is_dir())


def plugin_directory(project, platform):
    """Resolve the native plug-in directory for a Unity project."""
    if not (project / "Assets").is_dir() or not (project / "Packages/manifest.json").is_file():
        raise ValueError("The project must contain Assets/ and Packages/manifest.json.")
    return project.resolve() / "Assets/Plugins/XmaxAgoraDesktop" / platform


def install(args):
    """Validate the vendor archive and install one platform's native plug-ins."""
    if args.platform == "macos" and sys.platform != "darwin":
        raise ValueError("Run the macOS installer on a Mac to create native framework links.")
    destination = plugin_directory(args.project, args.platform)
    if destination.exists() or destination.is_symlink():
        raise ValueError(f"Desktop plug-ins are already installed at {destination}")

    expected = ZIP_SHA256 if args.archive.suffix.lower() == ".zip" else PACKAGE_SHA256
    if digest(args.archive) != expected:
        raise ValueError("Expected the original Agora Unity 4.6.2 build.1 archive.")

    with tempfile.TemporaryDirectory(dir=args.project) as temporary:
        staging = Path(temporary) / args.platform
        staging.mkdir()
        extract_plugins(args.archive, args.platform, staging)
        destination.parent.mkdir(parents=True, exist_ok=True)
        staging.rename(destination)
    print(f"Installed {args.platform} plug-ins in {destination}")


def fix_macos_build(args):
    """Restore Agora framework links and ad-hoc sign a local macOS build."""
    if sys.platform != "darwin":
        raise ValueError("Run the macOS build repair on a Mac.")
    app = args.app.resolve(strict=True)
    if app.suffix != ".app" or not (app / "Contents/Info.plist").is_file():
        raise ValueError("Expected a built macOS .app with a Contents/Info.plist.")
    source = plugin_directory(args.project, "macos") / MAC_BUNDLE
    target = app / "Contents/PlugIns" / MAC_BUNDLE
    if not (source / "Contents/Frameworks").is_dir() or not target.is_dir() or target.is_symlink():
        raise ValueError("Install the macOS plug-in in the project and build the app before repairing it.")

    signature = subprocess.run(
        ["/usr/bin/codesign", "--display", "--verbose=2", str(app)],
        capture_output=True,
        text=True,
    )
    if signature.returncode == 0 and "Signature=adhoc" not in signature.stderr.splitlines():
        raise ValueError("Run this repair before applying a distribution signature.")

    with tempfile.TemporaryDirectory(dir=app.parent) as temporary:
        original = Path(temporary) / "original"
        restored = Path(temporary) / MAC_BUNDLE
        subprocess.run(["/usr/bin/ditto", str(source), str(restored)], check=True)
        subprocess.run(["/usr/bin/codesign", "--force", "--deep", "--sign", "-", str(restored)], check=True)
        target.rename(original)
        try:
            restored.rename(target)
            subprocess.run(["/usr/bin/codesign", "--force", "--sign", "-", str(app)], check=True)
        except (OSError, subprocess.CalledProcessError):
            if target.exists():
                target.rename(restored)
            original.rename(target)
            raise
    subprocess.run(["/usr/bin/codesign", "--verify", "--deep", "--strict", str(app)], check=True)
    print(f"Restored Agora frameworks and verified the local signature for {app}")


def main():
    """Dispatch to the desktop installer or macOS local build repair."""
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    installer = commands.add_parser("install", help="Install desktop native plug-ins into a Unity project")
    installer.add_argument("archive", type=Path, help="Agora Unity 4.6.2 build.1 ZIP or .unitypackage")
    installer.add_argument("project", type=Path, help="Unity project directory")
    installer.add_argument("--platform", required=True, choices=TARGETS)
    installer.set_defaults(run=install)
    repair = commands.add_parser("fix-macos-build", help="Repair and ad-hoc sign a local macOS .app")
    repair.add_argument("project", type=Path, help="Unity project directory used to build the app")
    repair.add_argument("app", type=Path, help="Built macOS .app to repair")
    repair.set_defaults(run=fix_macos_build)

    try:
        args = parser.parse_args()
        args.run(args)
    except (OSError, ValueError, tarfile.TarError, zipfile.BadZipFile, subprocess.CalledProcessError) as error:
        parser.exit(1, f"{error}\n")


if __name__ == "__main__":
    main()
