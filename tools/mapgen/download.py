"""Downloads the Natural Earth (public domain) layers the map pipeline uses.

Usage: .venv/Scripts/python.exe download.py
Files land in data/raw/ (git-ignored). Already downloaded files are skipped.
"""
import sys
import urllib.request
import zipfile
from pathlib import Path

BASE = "https://naciscdn.org/naturalearth/10m/cultural/"
LAYERS = [
    "ne_10m_admin_0_countries",
    "ne_10m_admin_1_states_provinces",
    "ne_10m_admin_0_disputed_areas",
]

RAW = Path(__file__).parent / "data" / "raw"


def main() -> int:
    RAW.mkdir(parents=True, exist_ok=True)
    for layer in LAYERS:
        target = RAW / layer
        if (target / f"{layer}.shp").exists():
            print(f"skip {layer} (already downloaded)")
            continue
        url = f"{BASE}{layer}.zip"
        zip_path = RAW / f"{layer}.zip"
        print(f"download {url}")
        urllib.request.urlretrieve(url, zip_path)
        with zipfile.ZipFile(zip_path) as z:
            z.extractall(target)
        zip_path.unlink()
        print(f"  -> {target}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
