"""Downloads the source data the map pipeline uses.

Usage: .venv/Scripts/python.exe download.py
Files land in data/raw/ (git-ignored). Already downloaded files are skipped.

Sources:
  Natural Earth 10m (public domain): countries, provinces, disputed areas, populated places,
  rivers, lakes, shaded relief, the sea floor and its depth steps.
  geoBoundaries gbOpen ADM2 (district level) for countries whose licence allows commercial use
  with attribution (CC BY 3.0 IGO) or that are public domain. Used only to split very large provinces.
"""
import json
import sys
import time
import urllib.request
import zipfile
from pathlib import Path

NE_BASE = "https://naciscdn.org/naturalearth/10m/"
NE_LAYERS = [
    "cultural/ne_10m_admin_0_countries",
    "cultural/ne_10m_admin_1_states_provinces",
    "cultural/ne_10m_admin_0_disputed_areas",
    "cultural/ne_10m_populated_places",
    "physical/ne_10m_rivers_lake_centerlines",
    "physical/ne_10m_lakes",
    "raster/SR_HR",
    "raster/OB_LR",
    "physical/ne_10m_bathymetry_all",
    "physical/ne_10m_geography_marine_polys",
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
    for attempt in range(4):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=120) as r:
                return r.read()
        except OSError as e:  # the server drops a connection now and then
            if attempt == 3:
                raise
            print(f"  retry: {e}")
            time.sleep(3 * (attempt + 1))
    raise AssertionError


def main() -> int:
    RAW.mkdir(parents=True, exist_ok=True)
    for path in NE_LAYERS:
        layer = path.split("/")[-1]
        target = RAW / layer
        if any((target / f"{layer}{ending}").exists() for ending in (".shp", ".tif")) or any(target.glob("*.shp")):
            print(f"skip {layer} (already downloaded)")
            continue
        url = f"{NE_BASE}{path}.zip"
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
