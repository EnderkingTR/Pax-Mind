"""Downloads the source data the map pipeline uses.

Usage: .venv/Scripts/python.exe download.py
Files land in data/raw/ (git-ignored). Already downloaded files are skipped.

Sources:
  Natural Earth 10m (public domain): countries, provinces, disputed areas, populated places.
  geoBoundaries gbOpen ADM2 (district level) for countries whose licence allows commercial use
  with attribution (CC BY 3.0 IGO) or that are public domain. Used only to split very large provinces.
"""
import json
import sys
import urllib.request
import zipfile
from pathlib import Path

NE_BASE = "https://naciscdn.org/naturalearth/10m/cultural/"
NE_LAYERS = [
    "ne_10m_admin_0_countries",
    "ne_10m_admin_1_states_provinces",
    "ne_10m_admin_0_disputed_areas",
    "ne_10m_populated_places",
]

# Only datasets with a licence that allows a commercial game (checked 2026-12-17).
# Saudi Arabia and Iran are OpenStreetMap-derived (share-alike), Oman's licence is unclear,
# the UAE has no ADM2 data: those countries are split between towns instead (see build.py).
GB_API = "https://www.geoboundaries.org/api/current/gbOpen/{iso}/ADM2/"
GB_COUNTRIES = ["EGY", "YEM", "IRQ", "SYR", "JOR"]
ALLOWED_LICENCES = ("Creative Commons Attribution 3.0", "Public Domain")

RAW = Path(__file__).parent / "data" / "raw"
HEADERS = {"User-Agent": "pax-mind-mapgen/1.0"}


def fetch(url: str) -> bytes:
    with urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=120) as r:
        return r.read()


def main() -> int:
    RAW.mkdir(parents=True, exist_ok=True)
    for layer in NE_LAYERS:
        target = RAW / layer
        if (target / f"{layer}.shp").exists():
            print(f"skip {layer} (already downloaded)")
            continue
        url = f"{NE_BASE}{layer}.zip"
        zip_path = RAW / f"{layer}.zip"
        print(f"download {url}")
        zip_path.write_bytes(fetch(url))
        with zipfile.ZipFile(zip_path) as z:
            z.extractall(target)
        zip_path.unlink()

    gb_dir = RAW / "geoboundaries"
    gb_dir.mkdir(exist_ok=True)
    for iso in GB_COUNTRIES:
        target = gb_dir / f"{iso}-ADM2.geojson"
        if target.exists():
            print(f"skip geoBoundaries {iso} (already downloaded)")
            continue
        info = json.loads(fetch(GB_API.format(iso=iso)))
        licence = info["boundaryLicense"]
        if not licence.startswith(ALLOWED_LICENCES):
            print(f"REFUSED geoBoundaries {iso}: licence changed to '{licence}'", file=sys.stderr)
            return 1
        print(f"download geoBoundaries {iso} ADM2 ({licence}; {info['boundarySource']})")
        target.write_bytes(fetch(info["gjDownloadURL"]))
        (gb_dir / f"{iso}-ADM2.meta.json").write_text(json.dumps(
            {k: info[k] for k in ("boundaryLicense", "boundarySource", "boundaryYearRepresented",
                                  "licenseSource", "gjDownloadURL")}, indent=1), encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main())
