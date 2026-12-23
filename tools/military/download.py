"""Downloads the World Bank indicator the military pipeline uses (TASARIM.md §6.17).

Usage (from tools/military):  ../mapgen/.venv/Scripts/python.exe download.py
The file lands in data/raw/wdi_military.json (git-ignored). Delete it to refresh.

Source (licence checked 2026-12-20 in the World Bank series metadata):
  MS.MIL.TOTL.P1  armed forces personnel, total (active and paramilitary), from the IISS
                  Military Balance; World Bank licence CC BY 4.0.
Not used: MS.MIL.XPND.GD.ZS (military expenditure). Its licence is SIPRI's own terms, not CC BY.
"""
import sys
from pathlib import Path

HERE = Path(__file__).parent

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "world"))
import wdi  # noqa: E402  (tools/world)

INDICATORS = {"MS.MIL.TOTL.P1": "armed forces personnel, total"}


def main() -> int:
    return wdi.download(INDICATORS, HERE / "data" / "raw" / "wdi_military.json")


if __name__ == "__main__":
    sys.exit(main())
