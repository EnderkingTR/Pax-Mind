"""World Bank indicators for every playable country (World Development Indicators, CC BY 4.0).

The JSON API often answers 502 or hangs (seen 2026-12-17); the per-indicator CSV download is reliable. It is a
zip holding API_<indicator>_DS2_*.csv: 4 header lines, then one row per country, a column per year.
"""
import csv
import io
import json
import sys
import urllib.request
import zipfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent.parent
HEADERS = {"User-Agent": "pax-mind-datagen/1.0"}
URL = "https://api.worldbank.org/v2/en/indicator/{i}?downloadformat=csv"
CODES = {"KOS": "XKX", "SDS": "SSD"}  # our tag -> World Bank code; de facto states have no data of their own


def wanted() -> set[str]:
    doc = json.loads((ROOT / "game" / "assets" / "map" / "countries.json").read_text(encoding="utf-8"))
    return {CODES.get(c["tag"], c["tag"]) for c in doc["countries"] if c["playable"]}


def rows(indicator: str, codes: set[str]) -> list[dict]:
    with urllib.request.urlopen(urllib.request.Request(URL.format(i=indicator), headers=HEADERS), timeout=180) as r:
        data = r.read()
    with zipfile.ZipFile(io.BytesIO(data)) as z:
        member = next(m for m in z.namelist() if m.startswith(f"API_{indicator}_"))
        lines = z.read(member).decode("utf-8-sig").splitlines()
    reader = csv.reader(lines[4:])
    header = next(reader)
    years = {i: int(h) for i, h in enumerate(header) if h.isdigit()}
    code = header.index("Country Code")
    return [{"country": r[code], "year": y, "value": float(r[i])}
            for r in reader if len(r) > code and r[code] in codes
            for i, y in years.items() if i < len(r) and r[i].strip()]


def download(indicators: dict[str, str], target: Path) -> int:
    """Adds the countries the file does not have yet and keeps the rest as they are; delete the file to refresh all."""
    out = json.loads(target.read_text(encoding="utf-8")) if target.exists() else {}
    asked = set(out.get("_countries", [])) or {r["country"] for b in out.values() for r in b["rows"]}
    todo = wanted() - asked
    if not todo:
        print(f"skip {target.name}: every country is there (delete it to refresh)")
        return 0
    print(f"World Bank: {len(indicators)} indicators for {len(todo)} countries", flush=True)
    with ThreadPoolExecutor(4) as pool:
        new = dict(zip(indicators, pool.map(lambda i: rows(i, todo), indicators)))
    for ind, label in indicators.items():
        if not new[ind] and ind not in out:
            print(f"  no rows for {ind}", file=sys.stderr)
            return 1
        if not new[ind]:
            print(f"  {ind}: nothing for the new countries")
        out.setdefault(ind, {"label": label, "rows": []})["rows"] += new[ind]
    out["_countries"] = sorted(asked | todo)
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(json.dumps(out, indent=0), encoding="utf-8")
    print(f"wrote {target.name}")
    return 0
