"""Downloads the World Bank indicators the economy pipeline uses.

Usage (from tools/economy):  ../mapgen/.venv/Scripts/python.exe download.py
The file lands in data/raw/wdi_economy.json (git-ignored). Delete it to refresh.

Source (licence checked 2026-12-18): World Bank World Development Indicators, CC BY 4.0.
The IMF World Economic Outlook was considered and not used: its terms ask for written
permission for commercial reuse of IMF data.
"""
import sys
from pathlib import Path

HERE = Path(__file__).parent

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "world"))
import wdi  # noqa: E402  (tools/world)

INDICATORS = {
    "NY.GDP.MKTP.CD": "GDP, current US$",
    "NY.GDP.MKTP.KD.ZG": "GDP growth, annual %",
    "FP.CPI.TOTL.ZG": "inflation, consumer prices, annual %",
    "SL.UEM.TOTL.ZS": "unemployment, % of labour force (ILO estimate)",
    "SL.UEM.1524.ZS": "youth unemployment 15-24, % (ILO estimate)",
    "GC.REV.XGRT.GD.ZS": "central government revenue excluding grants, % of GDP",
    "GC.XPN.TOTL.GD.ZS": "central government expense, % of GDP",
    "GC.DOD.TOTL.GD.ZS": "central government debt, % of GDP",
}


def main() -> int:
    return wdi.download(INDICATORS, HERE / "data" / "raw" / "wdi_economy.json")


if __name__ == "__main__":
    sys.exit(main())
