"""Builds game/assets/economy/economy.json from World Bank data and economy_2027.toml (TASARIM.md §6.9).

Usage (from tools/economy):  ../mapgen/.venv/Scripts/python.exe build.py
Run download.py first. Prints a summary table to check by eye.
"""
import json
import sys
import tomllib
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "world"))
import world  # noqa: E402  (tools/world: drafts for countries not written by hand)

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
OUT = ROOT / "game" / "assets" / "economy" / "economy.json"
COUNTRIES = ROOT / "game" / "assets" / "map" / "countries.json"
RAW = HERE / "data" / "raw" / "wdi_economy.json"

WB_CODE = {"KOS": "XKX", "SDS": "SSD"}  # World Bank code where it differs from ours
OLDEST = 2023              # older World Bank values are not used; an override is required
TREND_YEARS = [y for y in range(2016, 2026) if y not in (2020, 2021)]
DRAFT_TREND = (-1.0, 7.0)  # a drafted country's past ten years (a war, a new oil field) say too much about its next ten
DRAFT_GROWTH = (-6.0, 9.0)
FIELDS = ("gdp", "growth", "trend", "inflation", "unemployment", "youth_unemployment")


class BuildError(Exception):
    pass


def series(wdi: dict, ind: str, code: str) -> dict[int, float]:
    return {r["year"]: r["value"] for r in wdi[ind]["rows"] if r["country"] == code}


def hard(wdi: dict, tag: str, override: dict) -> tuple[dict, dict]:
    """Returns values and their source years ("override" where hand-written)."""
    code = WB_CODE.get(tag, tag)
    vals, years = {}, {}

    def latest(field: str, ind: str, scale: float = 1.0) -> None:
        if field in override:
            vals[field], years[field] = float(override[field]), "override"
            return
        s = series(wdi, ind, code)
        if not s or max(s) < OLDEST:
            raise BuildError(f"{tag}: no recent {ind} (latest {max(s) if s else 'none'}); add override.{tag}.{field}")
        y = max(s)
        vals[field], years[field] = s[y] * scale, y

    latest("gdp", "NY.GDP.MKTP.CD", 1e-9)
    latest("growth", "NY.GDP.MKTP.KD.ZG")
    latest("inflation", "FP.CPI.TOTL.ZG")
    latest("unemployment", "SL.UEM.TOTL.ZS")
    latest("youth_unemployment", "SL.UEM.1524.ZS")
    if "trend" in override:
        vals["trend"], years["trend"] = float(override["trend"]), "override"
    else:
        s = series(wdi, "NY.GDP.MKTP.KD.ZG", code)
        pts = [s[y] for y in TREND_YEARS if y in s]
        if len(pts) < 5:
            raise BuildError(f"{tag}: too few years for trend growth; add override.{tag}.trend")
        vals["trend"], years["trend"] = sum(pts) / len(pts), f"{TREND_YEARS[0]}-{TREND_YEARS[-1]}"
    return vals, years


def main() -> int:
    if not RAW.exists():
        raise BuildError(f"missing {RAW}; run download.py first")
    wdi = json.loads(RAW.read_text(encoding="utf-8"))
    cfg = tomllib.loads((HERE / "economy_2027.toml").read_text(encoding="utf-8"))
    playable = [c["tag"] for c in json.loads(COUNTRIES.read_text(encoding="utf-8"))["countries"] if c["playable"]]
    budget, overrides = cfg["budget"], cfg.get("override", {})
    drafts = world.drafts()
    drafted = set(drafts) - set(budget)
    for t in drafted:
        budget[t] = {k: drafts[t][k] for k in ("revenue", "spending", "debt")}
    for name, table in (("budget", budget), ("override", overrides)):
        unknown = set(table) - set(playable)
        if unknown:
            raise BuildError(f"{name}: unknown countries {sorted(unknown)}")
    if set(playable) - set(budget):
        raise BuildError(f"budget: missing {sorted(set(playable) - set(budget))}")
    for tag, o in overrides.items():
        if set(o) - set(FIELDS):
            raise BuildError(f"override.{tag}: unknown fields {sorted(set(o) - set(FIELDS))}")

    out = []
    for tag in playable:
        b = budget[tag]
        if set(b) != {"revenue", "spending", "debt"}:
            raise BuildError(f"budget.{tag}: needs revenue, spending, debt")
        if not (0 < b["revenue"] < 80 and 0 < b["spending"] < 80 and 0 <= b["debt"] < 400):
            raise BuildError(f"budget.{tag}: implausible {b}")
        vals, years = hard(wdi, tag, overrides.get(tag, {}))
        if tag in drafted:
            vals["trend"] = min(max(vals["trend"], DRAFT_TREND[0]), DRAFT_TREND[1])
            vals["growth"] = min(max(vals["growth"], DRAFT_GROWTH[0]), DRAFT_GROWTH[1])
        if vals["gdp"] <= 0:
            raise BuildError(f"{tag}: GDP must be positive")
        out.append({
            "tag": tag,
            "gdp": round(vals["gdp"], 2),
            "growth": round(vals["growth"], 2),
            "trend": round(vals["trend"], 2),
            "inflation": round(vals["inflation"], 2),
            "unemployment": round(vals["unemployment"], 2),
            "youth_unemployment": round(vals["youth_unemployment"], 2),
            "revenue": float(b["revenue"]),
            "spending": float(b["spending"]),
            "debt": float(b["debt"]),
            "years": years,
        })

    doc = {
        "meta": {
            "scenario": "2027",
            "units": "gdp: billion US$ at the latest year's prices; growth, trend, inflation, unemployment: %; "
                     "revenue, spending, debt: % of GDP",
            "sources": "World Bank WDI (CC BY 4.0) for gdp, growth, trend, inflation, unemployment; "
                       "budget hand-written (tools/economy/economy_2027.toml)",
        },
        "countries": out,
    }
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(json.dumps(doc, ensure_ascii=False, indent=1), encoding="utf-8")

    print(f"{'tag':4} {'gdp bn':>7} {'grow':>5} {'trend':>5} {'infl':>5} {'unem':>5} {'rev':>4} {'spend':>5} {'bal':>5} {'debt':>4}")
    for c in out:
        print(f"{c['tag']:4} {c['gdp']:7.1f} {c['growth']:5.1f} {c['trend']:5.1f} {c['inflation']:5.1f} {c['unemployment']:5.1f} "
              f"{c['revenue']:4.0f} {c['spending']:5.0f} {c['revenue'] - c['spending']:5.0f} {c['debt']:4.0f}")
    print(f"wrote {OUT.relative_to(ROOT)} ({len(out)} countries)")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except BuildError as e:
        print(f"error: {e}", file=sys.stderr)
        sys.exit(1)
