"""Downloads the source data the society pipeline uses.

Usage (from tools/society):  ../mapgen/.venv/Scripts/python.exe download.py
Files land in data/raw/ (git-ignored). Already downloaded files are skipped; delete a file to refresh it.

Sources (licences checked 2026-12-17; all allow a commercial game with attribution):
  UN World Population Prospects 2024 (CC BY 3.0 IGO): population by single age, demographic indicators.
  World Bank World Development Indicators (CC BY 4.0): education attainment, economy, internet use.
  GHSL, European Commission JRC (CC BY 4.0): 1 km population grid (GHS-POP), epoch 2020.
  Epoch 2020 is used, not 2025: 2025 is extrapolated from built-up growth and was worse against
  official province figures (Turkey: mean error 14% vs 9%). Only the spread inside countries is
  used; country totals come from WPP.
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

WPP = "https://population.un.org/wpp/assets/Excel%20Files/1_Indicator%20(Standard)/CSV_FILES/"
WPP_FILES = [
    "WPP2024_PopulationBySingleAgeSex_Medium_2024-2100.csv.gz",
    "WPP2024_Demographic_Indicators_Medium.csv.gz",
]

GHSL = "https://jeodpp.jrc.ec.europa.eu/ftp/jrc-opendata/GHSL/"
GHSL_FILES = [
    "GHS_POP_GLOBE_R2023A/GHS_POP_E2020_GLOBE_R2023A_54009_1000/V1-0/GHS_POP_E2020_GLOBE_R2023A_54009_1000_V1_0.zip",
]

# World Bank country codes differ from ours for Kosovo; de facto states have no data of their own.
WB_COUNTRIES = ["ALB", "ARE", "BGR", "BHR", "BIH", "CYP", "EGY", "GRC", "HRV", "IRN", "IRQ", "ISR", "JOR",
                "XKX", "KWT", "LBN", "MDA", "MKD", "MNE", "OMN", "PSE", "QAT", "ROU", "SAU", "SRB", "SVN",
                "SYR", "TUR", "YEM"]
WB_INDICATORS = {
    "SE.SEC.CUAT.LO.ZS": "completed lower secondary, % of 25+",
    "SE.TER.CUAT.ST.ZS": "completed short-cycle tertiary or more, % of 25+",
    "SE.TER.ENRR": "tertiary gross enrolment ratio, %",
    "SE.SEC.ENRR": "secondary gross enrolment ratio, %",
    "NY.GDP.PCAP.PP.CD": "GDP per capita, PPP, current international $",
    "NY.GDP.MKTP.CD": "GDP, current US$",
    "SL.UEM.TOTL.ZS": "unemployment, % of labour force (ILO estimate)",
    "SL.UEM.1524.ZS": "youth unemployment 15-24, % (ILO estimate)",
    "FP.CPI.TOTL.ZG": "inflation, consumer prices, annual %",
    "IT.NET.USER.ZS": "internet users, % of population",
    "SP.URB.TOTL.IN.ZS": "urban population, % (national definitions)",
}
# The JSON API often answers 502 or hangs (seen 2026-12-17); the per-indicator CSV download is reliable.
# It is a zip holding API_<indicator>_DS2_*.csv: 4 header lines, then one row per country, a column per year.
WB_URL = "https://api.worldbank.org/v2/en/indicator/{i}?downloadformat=csv"


def fetch(url: str, timeout: int = 300) -> bytes:
    with urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=timeout) as r:
        return r.read()


def fetch_to(url: str, target: Path) -> None:
    """Streams a large file to disk, printing progress every ~10%."""
    tmp = target.with_suffix(target.suffix + ".part")
    with urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=300) as r, open(tmp, "wb") as f:
        total = int(r.headers.get("Content-Length") or 0)
        done, step = 0, max(total // 10, 1)
        while chunk := r.read(1 << 20):
            f.write(chunk)
            if total and (done // step) != ((done + len(chunk)) // step):
                print(f"  {100 * (done + len(chunk)) // total}%", flush=True)
            done += len(chunk)
    tmp.replace(target)


def main() -> int:
    for sub in ("wpp", "ghsl", "wb"):
        (RAW / sub).mkdir(parents=True, exist_ok=True)

    for name in WPP_FILES:
        target = RAW / "wpp" / name
        if target.exists():
            print(f"skip {name}")
            continue
        print(f"download {name}")
        fetch_to(WPP + name, target)

    for path in GHSL_FILES:
        name = path.rsplit("/", 1)[1]
        tif = RAW / "ghsl" / name.replace(".zip", ".tif")
        if tif.exists():
            print(f"skip {tif.name}")
            continue
        zip_path = RAW / "ghsl" / name
        print(f"download {name}")
        fetch_to(GHSL + path, zip_path)
        with zipfile.ZipFile(zip_path) as z:
            member = next(m for m in z.namelist() if m.endswith(".tif"))
            with z.open(member) as src, open(tif, "wb") as dst:
                while chunk := src.read(1 << 20):
                    dst.write(chunk)
        zip_path.unlink()

    return download_wb()


def download_wb() -> int:
    (RAW / "wb").mkdir(parents=True, exist_ok=True)
    target = RAW / "wb" / "wdi.json"
    if target.exists():
        print("skip World Bank indicators")
        return 0
    out = {}
    wanted = set(WB_COUNTRIES)
    for ind, label in WB_INDICATORS.items():
        print(f"World Bank {ind} ({label})")
        with zipfile.ZipFile(io.BytesIO(fetch(WB_URL.format(i=ind), timeout=120))) as z:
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
            print(f"  no rows for our countries", file=sys.stderr)
            return 1
        out[ind] = {"label": label, "rows": rows}
    target.write_text(json.dumps(out, indent=0), encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main())
