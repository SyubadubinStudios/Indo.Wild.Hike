"""Publishes the game and makes the package for one system.

    python packaging/package.py win-x64 | linux-x64 | osx-arm64 | osx-x64 [--published <folder>] [--out <folder>]

win-x64      setup.exe          needs Windows and Inno Setup 6
linux-x64    .deb and .tar.gz   can be made anywhere
osx-*        .dmg on a Mac, elsewhere a .zip with the same application

Needs Python 3.10 with Pillow. The version comes from Directory.Build.props.
"""
import argparse, gzip, io, os, plistlib, re, shutil, stat, subprocess, sys, tarfile, tempfile, time, zipfile
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
VERSION = re.search(r"<Version>(.+?)</Version>", (ROOT / "Directory.Build.props").read_text("utf-8")).group(1)
CREDIT = "Dibuat oleh Ariana Mischa Fadhila dan Raihanna Feyza Jasmine dari Syubadubin Studios"
HOME = "https://github.com/SyubadubinStudios/Indo.Wild.Hike"
ICON = ROOT / "assets/source/art/icon.png"
PROGRAM = "IndoWildHike.Photino"
NOW = int(os.environ.get("SOURCE_DATE_EPOCH", time.time()))


def run(*command):
    print(">", *command, flush=True)
    subprocess.run([str(c) for c in command], check=True)


def publish(rid, folder):
    project = "Desktop.WPF" if rid.startswith("win") else "Desktop.Photino"
    run("dotnet", "publish", ROOT / f"src/IndoWildHike.{project}", "-c", "Release", "-r", rid, "--self-contained", "-p:DebugType=none", "-v", "q", "-o", folder)


def icon(size):
    data = io.BytesIO()
    Image.open(ICON).convert("RGBA").resize((size, size), Image.LANCZOS).save(data, "PNG")
    return data.getvalue()


# ---- Windows -------------------------------------------------------------------------------------------------------

def windows(app, out, _):
    places = [Path(os.environ.get(v, "")) / tail for v, tail in
              (("ProgramFiles(x86)", "Inno Setup 6/ISCC.exe"), ("ProgramFiles", "Inno Setup 6/ISCC.exe"), ("LOCALAPPDATA", "Programs/Inno Setup 6/ISCC.exe"))]
    compiler = shutil.which("ISCC") or next((p for p in places if p.is_file()), None)
    if not compiler:
        sys.exit("Inno Setup 6 was not found. Get it from https://jrsoftware.org/isinfo.php")
    run(compiler, "/Q", f"/DVersion={VERSION}", f"/DSource={app}", f"/DOutput={out}", ROOT / "packaging/windows/setup.iss")


# ---- Linux ---------------------------------------------------------------------------------------------------------

class Tar:
    """A tar archive with owners and permissions set on purpose, so it comes out the same on every system."""

    def __init__(self, target, mode):
        self.tar = tarfile.open(fileobj=target, mode=mode, format=tarfile.GNU_FORMAT)
        self.folders = set()

    def _add(self, name, kind, mode, data=b"", link=""):
        parent = os.path.dirname(name)
        if parent and parent != "." and parent not in self.folders:
            self._add(parent, tarfile.DIRTYPE, 0o755)
        if kind == tarfile.DIRTYPE:
            self.folders.add(name)
        info = tarfile.TarInfo(name)
        info.type, info.mode, info.mtime, info.linkname = kind, mode, NOW, link
        info.uname = info.gname = "root"
        if kind == tarfile.REGTYPE:
            info.size = len(data)
        self.tar.addfile(info, io.BytesIO(data) if kind == tarfile.REGTYPE else None)

    def file(self, name, data, mode=0o644):
        self._add(name, tarfile.REGTYPE, mode, data.encode() if isinstance(data, str) else data)

    def link(self, name, target):
        self._add(name, tarfile.SYMTYPE, 0o777, link=target)

    def tree(self, name, folder):
        for path in sorted(folder.rglob("*")):
            if path.is_file():
                self.file(f"{name}/{path.relative_to(folder).as_posix()}", path.read_bytes(), 0o755 if path.name == PROGRAM else 0o644)

    def close(self):
        self.tar.close()


def deb(app, target):
    control, data = io.BytesIO(), io.BytesIO()
    tar = Tar(data, "w:xz")
    tar.tree("./opt/indo-wild-hike", app)
    tar.link("./usr/bin/indo-wild-hike", f"/opt/indo-wild-hike/{PROGRAM}")
    tar.file("./usr/share/applications/indo-wild-hike.desktop", (ROOT / "packaging/linux/indo-wild-hike.desktop").read_bytes())
    for size in (128, 256, 512):
        tar.file(f"./usr/share/icons/hicolor/{size}x{size}/apps/indo-wild-hike.png", icon(size))
    tar.file("./usr/share/doc/indo-wild-hike/copyright", (ROOT / "LICENSE").read_text("utf-8"))
    tar.close()

    size = sum(p.stat().st_size for p in app.rglob("*") if p.is_file()) // 1024
    tar = Tar(control, "w:gz")
    tar.file("./control", f"""Package: indo-wild-hike
Version: {VERSION}
Architecture: amd64
Section: games
Priority: optional
Maintainer: Syubadubin Studios <noreply@github.com>
Homepage: {HOME}
Installed-Size: {size}
Depends: libc6 (>= 2.38), libstdc++6, libwebkit2gtk-4.1-0, libgtk-3-0t64 | libgtk-3-0, libnotify4
Recommends: gstreamer1.0-plugins-good
Description: Hiking, survival and mystery in the mountains of West Java
 A photographer is missing in the Valley of Mist. Follow three photographs from 1979,
 keep the old manners, and find your way before the mist closes.
 .
 {CREDIT}
""")
    tar.close()

    with target.open("wb") as f:  # an "ar" archive: three members, each with a 60-byte header
        f.write(b"!<arch>\n")
        for name, content in (("debian-binary", b"2.0\n"), ("control.tar.gz", control.getvalue()), ("data.tar.xz", data.getvalue())):
            f.write(f"{name:<16}{NOW:<12}{0:<6}{0:<6}{'100644':<8}{len(content):<10}`\n".encode() + content + b"\n" * (len(content) % 2))


def linux(app, out, _):
    deb(app, out / f"IndoWildHike-{VERSION}-linux-x64.deb")
    top = f"IndoWildHike-{VERSION}"
    with (out / f"IndoWildHike-{VERSION}-linux-x64.tar.gz").open("wb") as f:
        with gzip.GzipFile(filename="", fileobj=f, mode="wb", compresslevel=6, mtime=NOW) as packed:
            tar = Tar(packed, "w")
            tar.tree(f"{top}/app", app)
            tar.file(f"{top}/install.sh", (ROOT / "packaging/linux/install.sh").read_text("utf-8"), 0o755)
            tar.file(f"{top}/indo-wild-hike.desktop", (ROOT / "packaging/linux/indo-wild-hike.desktop").read_bytes())
            tar.file(f"{top}/indo-wild-hike.png", icon(512))
            tar.file(f"{top}/LICENSE", (ROOT / "LICENSE").read_text("utf-8"))
            tar.close()


# ---- macOS ---------------------------------------------------------------------------------------------------------

def macos(app, out, rid):
    name = f"IndoWildHike-{VERSION}-macos-{rid.removeprefix('osx-')}"
    with tempfile.TemporaryDirectory() as work:
        stage = Path(work) / "stage"
        bundle = stage / "Indo Wild Hike.app"
        shutil.copytree(app, bundle / "Contents/MacOS")
        # Signing takes folders with a dot in their name for programs, so the web files live in Resources. The game looks there.
        (bundle / "Contents/Resources").mkdir()
        shutil.move(bundle / "Contents/MacOS/wwwroot", bundle / "Contents/Resources/wwwroot")
        Image.open(ICON).convert("RGBA").resize((1024, 1024), Image.LANCZOS).save(bundle / "Contents/Resources/icon.icns")
        (bundle / "Contents/Info.plist").write_bytes(plistlib.dumps({
            "CFBundleName": "Indo Wild Hike", "CFBundleDisplayName": "Indo Wild Hike", "CFBundleIdentifier": "com.syubadubin.indowildhike",
            "CFBundleVersion": VERSION, "CFBundleShortVersionString": VERSION, "CFBundlePackageType": "APPL", "CFBundleExecutable": PROGRAM,
            "CFBundleIconFile": "icon", "CFBundleLocalizations": ["id", "en"], "LSMinimumSystemVersion": "14.0",
            "LSApplicationCategoryType": "public.app-category.adventure-games", "NSHighResolutionCapable": True, "NSHumanReadableCopyright": CREDIT,
        }))
        if sys.platform == "darwin":
            (bundle / "Contents/MacOS" / PROGRAM).chmod(0o755)
            run("codesign", "--force", "--deep", "--sign", "-", bundle)
            run("codesign", "--verify", "--deep", "--strict", bundle)
            (stage / "Applications").symlink_to("/Applications")
            run("hdiutil", "create", "-volname", "Indo Wild Hike", "-srcfolder", stage, "-ov", "-format", "UDZO", out / f"{name}.dmg")
            return
        with zipfile.ZipFile(out / f"{name}.zip", "w", zipfile.ZIP_DEFLATED) as archive:
            for path in sorted(bundle.rglob("*")):
                if path.is_file():
                    info = zipfile.ZipInfo(path.relative_to(stage).as_posix(), time.localtime(NOW)[:6])
                    info.create_system, info.compress_type = 3, zipfile.ZIP_DEFLATED  # 3: Unix, so permissions count
                    info.external_attr = (stat.S_IFREG | (0o755 if path.name == PROGRAM else 0o644)) << 16
                    archive.writestr(info, path.read_bytes())


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("rid", choices=["win-x64", "linux-x64", "osx-arm64", "osx-x64"])
    parser.add_argument("--published", type=Path, help="use this published folder instead of publishing")
    parser.add_argument("--out", type=Path, default=ROOT / "artifacts/installers")
    options = parser.parse_args()
    out = options.out.resolve()
    out.mkdir(parents=True, exist_ok=True)
    app = options.published
    if not app:
        app = ROOT / "artifacts/published" / options.rid
        shutil.rmtree(app, ignore_errors=True)
        publish(options.rid, app)
    {"win": windows, "linux": linux, "osx": macos}[options.rid.split("-")[0]](app.resolve(), out, options.rid)
    for made in sorted(out.glob(f"IndoWildHike-{VERSION}-*")):
        print(f"{made.stat().st_size / 1e6:7.1f} MB  {made}")


if __name__ == "__main__":
    main()
