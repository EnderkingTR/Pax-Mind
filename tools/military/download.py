"""Downloads the World Bank indicator the military pipeline uses (TASARIM.md §6.17).

Usage (from tools/military):  ../mapgen/.venv/Scripts/python.exe download.py
The file lands in data/raw/wdi_military.json (git-ignored). Delete it to refresh.

Source (licence checked 2026-12-20 in the World Bank series metadata):
  MS.MIL.TOTL.P1  armed forces personnel, total (active and paramilitary), from the IISS
                  Military Balance; World Bank licence CC BY 4.0.
Not used: MS.MIL.XPND.GD.ZS (military expenditure). Its licence is SIPRI's own terms, not CC BY.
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
INDICATORS = {"MS.MIL.TOTL.P1": "armed forces personnel, total"}
URL = "https://api.worldbank.org/v2/en/indicator/{i}?downloadformat=csv"


def fetch(url: str, timeout: int = 120) -> bytes:
    with urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=timeout) as r:
        return r.read()


def main() -> int:
    RAW.mkdir(parents=True, exist_ok=True)
    target = RAW / "wdi_military.json"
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
