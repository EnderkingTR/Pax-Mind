"""Downloads the World Bank indicators the economy pipeline uses.

Usage (from tools/economy):  ../mapgen/.venv/Scripts/python.exe download.py
The file lands in data/raw/wdi_economy.json (git-ignored). Delete it to refresh.

Source (licence checked 2026-12-18): World Bank World Development Indicators, CC BY 4.0.
The IMF World Economic Outlook was considered and not used: its terms ask for written
permission for commercial reuse of IMF data.
"""
import csv
import io
import json
import sys
import urllib.request
import zipfile
from pathlib import Path

HERE = Path(__file__).parent
RAW = HERE / "data" / "raw"
HEADERS = {"User-Agent": "pax-mind-datagen/1.0"}

# World Bank codes; Kosovo is XKX there. De facto states have no data of their own.
COUNTRIES = ["ALB", "ARE", "BGR", "BHR", "BIH", "CYP", "EGY", "GRC", "HRV", "IRN", "IRQ", "ISR", "JOR",
             "XKX", "KWT", "LBN", "MDA", "MKD", "MNE", "OMN", "PSE", "QAT", "ROU", "SAU", "SRB", "SVN",
             "SYR", "TUR", "YEM"]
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
# The per-indicator CSV download is more reliable than the JSON API (seen 2026-12-17).
URL = "https://api.worldbank.org/v2/en/indicator/{i}?downloadformat=csv"


def fetch(url: str, timeout: int = 120) -> bytes:
    with urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=timeout) as r:
        return r.read()


def main() -> int:
    RAW.mkdir(parents=True, exist_ok=True)
    target = RAW / "wdi_economy.json"
    if target.exists():
        print(f"skip {target.name} (delete it to refresh)")
        return 0
    wanted = set(COUNTRIES)
    out = {}
    for ind, label in INDICATORS.items():
        print(f"World Bank {ind} ({label})", flush=True)
        with zipfile.ZipFile(io.BytesIO(fetch(URL.format(i=ind)))) as z:
            member = next(m for m in z.namelist() if m.startswith(f"API_{ind}_"))
            lines = z.read(member).decode("utf-8-sig").splitlines()
        reader = csv.reader(lines[4:])
        header = next(reader)
        years = {i: int(h) for i, h in enumerate(header) if h.isdigit()}
        code_col = header.index("Country Code")
        rows = []
        for r in reader:
            if len(r) <= code_col or r[code_col] not in wanted:
                continue
            for i, y in years.items():
                if i < len(r) and r[i].strip():
                    rows.append({"country": r[code_col], "year": y, "value": float(r[i])})
        if not rows:
            print("  no rows for our countries", file=sys.stderr)
            return 1
        out[ind] = {"label": label, "rows": rows}
    target.write_text(json.dumps(out, indent=0), encoding="utf-8")
    print(f"wrote {target}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
