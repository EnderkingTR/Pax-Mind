"""Makes the flags of the countries (TASARIM.md §12.24).

Downloads the flag set of hampusborgos/country-flags (public domain) and, for the countries without
a code of their own, single files from Wikimedia Commons, matches them with the countries on the map
and draws each as a small picture (PNG named .dat, so that Godot does not import it) into
game/assets/flags. Run after the map: ../mapgen/.venv/Scripts/python.exe build.py --godot <console exe>
"""
import argparse, io, json, re, subprocess, sys, time, tomllib, urllib.parse, urllib.request, zipfile
from pathlib import Path, PurePosixPath

import pyogrio
from PIL import Image

HERE = Path(__file__).parent
ROOT = HERE.parents[1]
RAW = HERE / "data" / "raw"
OUT = ROOT / "game" / "assets" / "flags"
NATURAL_EARTH = ROOT / "tools/mapgen/data/raw/ne_10m_admin_0_countries/ne_10m_admin_0_countries.shp"
ARCHIVE = "https://codeload.github.com/hampusborgos/country-flags/zip/refs/heads/main"
API = "https://commons.wikimedia.org/w/api.php?"
HEADERS = {"User-Agent": "flag-pipeline/1.0 (script)"}
HEIGHT = 112  # pixels; the largest flag on the screen is half of it
ACTIVE = re.compile(rb"<script|<foreignObject|<image|<!ENTITY", re.I)
sys.stdout.reconfigure(encoding="utf-8")


def fetch(url: str) -> bytes:
    with urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=90) as r:
        return r.read()


def download(commons: dict[str, str]) -> None:
    archive, single = RAW / "archive", RAW / "commons"
    archive.mkdir(parents=True, exist_ok=True)
    single.mkdir(parents=True, exist_ok=True)
    if not any(archive.glob("*.svg")):
        with zipfile.ZipFile(io.BytesIO(fetch(ARCHIVE))) as z:
            for item in z.infolist():
                parts = PurePosixPath(item.filename).parts
                if len(parts) == 3 and parts[1] == "svg" and parts[2].endswith(".svg") and item.file_size < 1_000_000:
                    (archive / PurePosixPath(parts[2]).name).write_bytes(z.read(item))
    for tag, title in commons.items():
        file = single / f"{tag}.svg"
        if file.exists():
            continue
        query = dict(action="query", format="json", prop="imageinfo", iiprop="url|extmetadata", titles="File:" + title)
        info = next(iter(json.loads(fetch(API + urllib.parse.urlencode(query)))["query"]["pages"].values()))["imageinfo"][0]
        licence = info["extmetadata"]["LicenseShortName"]["value"]
        if licence.lower() != "public domain":
            raise SystemExit(f"{title}: licence is {licence}, only the public domain is used")
        file.write_bytes(fetch(info["url"]))
        time.sleep(2)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--godot", required=True, help="Godot console executable, draws the SVG files")
    godot = parser.parse_args().godot
    choice = tomllib.loads((HERE / "flags_2027.toml").read_text(encoding="utf-8"))
    download(choice["commons"])

    ne = pyogrio.read_dataframe(NATURAL_EARTH, columns=["ADM0_A3", "ISO_A2_EH"], read_geometry=False)
    codes = {a3: a2.lower() for a3, a2 in zip(ne.ADM0_A3, ne.ISO_A2_EH) if a2 != "-99"} | choice["codes"]
    countries = json.loads((ROOT / "game/assets/map/countries.json").read_text(encoding="utf-8"))["countries"]
    files, missing = {}, []
    for tag in (c["tag"] for c in countries):
        if tag in choice["none"]["tags"]:
            continue
        file = RAW / "commons" / f"{tag}.svg" if tag in choice["commons"] else RAW / "archive" / f"{codes.get(tag, '?')}.svg" if tag in codes else None
        if file is None or not file.exists():
            missing.append(tag)
        elif ACTIVE.search(file.read_bytes()):
            raise SystemExit(f"{file.name} holds more than a drawing")
        else:
            files[tag] = file
    if missing:
        raise SystemExit(f"no flag for {missing}: write them into flags_2027.toml")

    drawn = RAW / "drawn"
    drawn.mkdir(exist_ok=True)
    for old in drawn.glob("*.png"):
        old.unlink()
    # twice the size, then halved: cleaner edges on the small emblems
    book = RAW / "list.txt"
    book.write_text("".join(f"{f.as_posix()}\t{(drawn / tag).as_posix()}.png\n" for tag, f in files.items()), encoding="utf-8")
    subprocess.run([godot, "--headless", "--path", str(ROOT / "game"), "--script", str(HERE / "render.gd"), "--", str(book), str(HEIGHT * 2)], check=True)

    OUT.mkdir(parents=True, exist_ok=True)
    total = 0
    for tag in files:
        with Image.open(drawn / f"{tag}.png") as flag:
            flag = flag.convert("RGBA")
            small = flag.resize((round(flag.width * HEIGHT / flag.height), HEIGHT), Image.LANCZOS)
        # a flag that fills its rectangle needs no transparency; its edge must not let the paper through
        if small.crop((3, 3, small.width - 3, HEIGHT - 3)).getchannel("A").getextrema()[0] > 250:
            small = small.convert("RGB")
        small.save(OUT / f"{tag}.dat", "PNG", optimize=True)
        total += (OUT / f"{tag}.dat").stat().st_size
    print(f"{len(files)} flags, {total / 1024:.0f} KB; none for {', '.join(choice['none']['tags'])}")


if __name__ == "__main__":
    main()
