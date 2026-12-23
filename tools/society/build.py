"""Builds the starting society data for every playable country.

Usage (from tools/society):  ../mapgen/.venv/Scripts/python.exe build.py
Needs: download.py run once, and the map built (game/assets/map/).

Output: game/assets/society/society.json
  For each playable country:
    population, adults (18+), children (0-17), adults per age band
    education shares per age band (low, mid, high)
    cells: share of the adult population in each age x education x settlement cell (24 numbers)
    provinces: [id, urban population, rural population]
    demography (WPP) and economy (World Bank) indicators, each with its year

How:
  1. The GHSL 1 km population grid is laid over the province id map: each grid cell adds its
     population to the province under its centre (coastal cells falling in the sea go to the nearest
     land). The country's urban share uses its national definition (World Bank); which places are
     urban is decided by density: the cells with the most people around them are urban first.
  2. WPP gives the country total and the age structure for the scenario year. A WPP location shared
     by several game countries (e.g. Cyprus) is divided by their share of the GHSL population.
  3. World Bank attainment (25+) is spread over age bands with fixed age gradients (society_2027.toml).
  4. Each age x education group gets an urban share from fixed odds, shifted so the country total
     matches GHSL. The result is the 24-cell table. Identity groups are added later, by hand.
"""
from __future__ import annotations

import json
import struct
import sys
import tomllib
import zlib
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import numpy as np
import pandas as pd
import rasterio
from pyproj import Transformer
from rasterio.windows import Window

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "world"))
import world  # noqa: E402  (tools/world: drafts for countries not written by hand)

HERE = Path(__file__).parent
ROOT = HERE.parent.parent
RAW = HERE / "data" / "raw"
MAP = ROOT / "game" / "assets" / "map"
OUT = ROOT / "game" / "assets" / "society"

GHS_POP = RAW / "ghsl" / "GHS_POP_E2020_GLOBE_R2023A_54009_1000_V1_0.tif"
WPP_AGE = RAW / "wpp" / "WPP2024_PopulationBySingleAgeSex_Medium_2024-2100.csv.gz"
WPP_IND = RAW / "wpp" / "WPP2024_Demographic_Indicators_Medium.csv.gz"
WDI = RAW / "wb" / "wdi.json"

AGE_BANDS = [(18, 29), (30, 44), (45, 64), (65, 200)]
SEA_FILL_STEPS = 2  # coastal grid cells up to ~10 km out at sea go to the nearest land province
STRIP_ROWS = 1500    # the world grid is read in strips of this many rows (1 km each)

ATTAINMENT = ("SE.SEC.CUAT.LO.ZS", "SE.TER.CUAT.ST.ZS")
WPP_DEMOGRAPHY = {
    "PopGrowthRate": "population growth, % per year",
    "CBR": "births per 1000",
    "CDR": "deaths per 1000",
    "TFR": "births per woman",
    "LEx": "life expectancy at birth",
    "MedianAgePop": "median age",
    "CNMR": "net migration per 1000",
}

ATTRIBUTION = [
    {"tag": "WPP", "name": "United Nations, DESA, Population Division (2024). World Population Prospects 2024",
     "licence": "CC BY 3.0 IGO"},
    {"tag": "WDI", "name": "World Bank, World Development Indicators", "licence": "CC BY 4.0"},
    {"tag": "GHSL", "name": "Schiavina, Freire, Carioli, MacManus (2023). GHS-POP R2023A. "
                            "European Commission, Joint Research Centre",
     "licence": "CC BY 4.0"},
]


class BuildError(Exception):
    pass


def sigmoid(x):
    return 1.0 / (1.0 + np.exp(-x))


def solve_shift(target: float, weights: np.ndarray, offsets: np.ndarray) -> float:
    """Finds s so that sum(w * sigmoid(s + o)) / sum(w) == target (bisection; target in (0, 1))."""
    w = weights / weights.sum()
    lo, hi = -20.0, 20.0
    for _ in range(80):
        mid = (lo + hi) / 2
        if (w * sigmoid(mid + offsets)).sum() < target:
            lo = mid
        else:
            hi = mid
    return (lo + hi) / 2


# ---------------------------------------------------------------- map and GHSL

def load_idmap() -> np.ndarray:
    data = (MAP / "provinces.idmap").read_bytes()
    if data[:4] != b"PXID":
        raise BuildError("provinces.idmap: bad header")
    _, width, height, raw_len = struct.unpack("<IIII", data[4:20])
    raw = zlib.decompress(data[20:])
    if len(raw) != raw_len:
        raise BuildError("provinces.idmap: bad length")
    return np.frombuffer(raw, dtype="<u2").reshape(height, width)


def fill_sea(ids: np.ndarray, steps: int) -> np.ndarray:
    """Grows land ids into the sea by `steps` pixels (any neighbouring land id)."""
    out = ids.copy()
    for _ in range(steps):
        sea = out == 0
        if not sea.any():
            break
        grown = out.copy()
        for shifted in (np.roll(out, 1, 0), np.roll(out, -1, 0), np.roll(out, 1, 1), np.roll(out, -1, 1)):
            take = sea & (grown == 0) & (shifted > 0)
            grown[take] = shifted[take]
        out = grown
    return out


def box_sum(grid: np.ndarray, k: int) -> np.ndarray:
    """Sum over the k x k neighbourhood of every cell (k odd), zero outside the grid."""
    r = k // 2
    out = grid.astype(np.float64)
    for axis in (0, 1):
        c = np.cumsum(np.pad(out, [(r + 1, r) if a == axis else (0, 0) for a in (0, 1)]), axis=axis)
        hi = np.take(c, np.arange(k, c.shape[axis]), axis=axis)
        lo = np.take(c, np.arange(0, c.shape[axis] - k), axis=axis)
        out = hi - lo
    return out


def province_population(meta: dict, neighbourhood: int):
    """GHSL grid cells with people, as arrays: population, neighbourhood population (for ranking
    urban cells) and province id (0 = outside the map's land). Also the share of the population
    that is on land only thanks to the sea fill (coastal cells)."""
    ids = load_idmap()
    land = fill_sea(ids, SEA_FILL_STEPS)
    height, width = ids.shape
    a, _, c, _, e, f = meta["transform"]

    to_map = Transformer.from_crs("ESRI:54009", meta["projection"], always_xy=True)

    r = neighbourhood // 2

    def strip(top: int):
        with rasterio.open(GHS_POP) as src:
            first, last = max(0, top - r), min(src.height, top + STRIP_ROWS + r)
            win = Window(0, first, src.width, last - first)
            pop = src.read(1, window=win).astype(np.float32)
            wt = src.window_transform(win)
        pop[~(pop > 0)] = 0  # nodata and empty
        if not pop.any():
            return None
        dense = box_sum(pop, neighbourhood)
        skip = top - first
        rows, cols = np.nonzero(pop[skip:skip + STRIP_ROWS] > 0)
        rows += skip
        v, d = pop[rows, cols], dense[rows, cols]
        mx, my = to_map.transform(wt.c + (cols + 0.5) * wt.a, wt.f + (rows + 0.5) * wt.e)
        ok = np.isfinite(mx) & np.isfinite(my)
        px = np.floor((np.where(ok, mx, c - 1) - c) / a).astype(np.int64)
        py = np.floor((np.where(ok, my, f + 1) - f) / e).astype(np.int64)
        inside = (px >= 0) & (px < width) & (py >= 0) & (py < height)
        pid = np.zeros(len(v), dtype=np.int32)
        pid[inside] = land[py[inside], px[inside]]
        raw = np.zeros(len(v), dtype=np.int32)
        raw[inside] = ids[py[inside], px[inside]]
        keep = pid > 0
        return v[keep], d[keep], pid[keep], raw[keep]

    with rasterio.open(GHS_POP) as src:
        tops = range(0, src.height, STRIP_ROWS)
    with ThreadPoolExecutor(4) as pool:  # each strip needs about 1 GB
        out = [x for x in pool.map(strip, tops) if x is not None]
    values, density, pid, raw = (np.concatenate(x) for x in zip(*out))
    values = values.astype(np.float64)
    coastal = values[(raw == 0) & (pid > 0)].sum() / max(values[pid > 0].sum(), 1)
    return values, density, pid, coastal


class _Owner:
    """Compares like an array of country tags, but keeps one small number per cell."""

    def __init__(self, numbers: np.ndarray, number: dict[str, int]):
        self.numbers, self.number = numbers, number

    def __eq__(self, tag: str) -> np.ndarray:
        return self.numbers == self.number[tag]


def urban_cells(values: np.ndarray, density: np.ndarray, target: float) -> np.ndarray:
    """Marks the densest cells (by neighbourhood population) as urban until they hold `target` of the people."""
    order = np.argsort(-density, kind="stable")
    cum = np.cumsum(values[order])
    n = int(np.searchsorted(cum, target * cum[-1]))
    mask = np.zeros(len(values), dtype=bool)
    mask[order[:n]] = True
    return mask


# ---------------------------------------------------------------- sources

def load_wpp(year: int, codes: set[str]) -> tuple[dict[str, np.ndarray], dict[str, dict]]:
    """Population by single age (persons, index = age 0..100) and demographic indicators."""
    ages: dict[str, np.ndarray] = {}
    for chunk in pd.read_csv(WPP_AGE, usecols=["ISO3_code", "Time", "AgeGrpStart", "PopTotal"],
                             chunksize=500_000, low_memory=False):
        chunk = chunk[(chunk["Time"] == year) & chunk["ISO3_code"].isin(codes)]
        for iso, g in chunk.groupby("ISO3_code"):
            arr = ages.setdefault(iso, np.zeros(101))
            arr[g["AgeGrpStart"].astype(int).clip(0, 100).values] += g["PopTotal"].values * 1000
    missing = codes - set(ages)
    if missing:
        raise BuildError(f"WPP has no {year} age data for {sorted(missing)}")

    ind = pd.read_csv(WPP_IND, usecols=["ISO3_code", "Time", *WPP_DEMOGRAPHY], low_memory=False)
    ind = ind[(ind["Time"] == year) & ind["ISO3_code"].isin(codes)].set_index("ISO3_code")
    demography = {iso: {k: round(float(ind.loc[iso, k]), 3) for k in WPP_DEMOGRAPHY} for iso in codes}
    return ages, demography


def load_wdi(min_year: int) -> dict[str, dict[str, tuple[float, int]]]:
    """Latest value per indicator and country, from min_year on: {indicator: {country: (value, year)}}."""
    raw = json.loads(WDI.read_text(encoding="utf-8"))
    out: dict[str, dict[str, tuple[float, int]]] = {}
    for ind, block in raw.items():
        if ind.startswith("_"):
            continue
        best: dict[str, tuple[float, int]] = {}
        for r in block["rows"]:
            if ind in ATTAINMENT and r["value"] < 1:
                continue  # a zero here is a gap in the source, not a country without schools
            if r["year"] >= min_year and (r["country"] not in best or r["year"] > best[r["country"]][1]):
                best[r["country"]] = (float(r["value"]), r["year"])
        out[ind] = best
    return out


# ---------------------------------------------------------------- per country

def band_sums(ages: np.ndarray, start_at: int = 0) -> np.ndarray:
    return np.array([ages[max(lo, start_at):hi + 1].sum() for lo, hi in AGE_BANDS])


def education_by_age(ages: np.ndarray, low25: float, high25: float, cfg: dict) -> np.ndarray:
    """[band][low, mid, high] shares, matching the 25+ totals (fractions)."""
    w25 = band_sums(ages, start_at=25)
    lo_off = np.array(cfg["low_age_offset"])
    hi_off = np.array(cfg["high_age_offset"])
    low = sigmoid(solve_shift(low25, w25, lo_off) + lo_off)
    high = sigmoid(solve_shift(high25, w25, hi_off) + hi_off)
    over = low + high > 0.97
    scale = np.where(over, 0.97 / (low + high), 1.0)
    low, high = low * scale, high * scale
    return np.stack([low, 1 - low - high, high], axis=1)


def cell_table(age_pop: np.ndarray, edu: np.ndarray, urban_share: float, cfg: dict) -> np.ndarray:
    """[age][education][urban, rural] shares of the adult population."""
    m = age_pop[:, None] * edu                      # people per age x education
    off = np.array(cfg["age_offset"])[:, None] + np.array(cfg["education_offset"])[None, :]
    s = solve_shift(urban_share, m.ravel(), off.ravel())
    urb = sigmoid(s + off)
    cells = np.stack([m * urb, m * (1 - urb)], axis=2)
    return cells / cells.sum()


MAX_IDENTITIES = 4


def identity_split(tag: str, cfg: dict | None, ids: list[int], names: dict[int, str]) -> tuple[list[dict], np.ndarray]:
    """Identity groups of a country and each province's shares, [province][group] (rows sum to 1).
    The first group takes what the others leave."""
    if cfg is None:
        return [], np.ones((len(ids), 1))
    groups = cfg["groups"]
    if not 2 <= len(groups) <= MAX_IDENTITIES:
        raise BuildError(f"identity {tag}: needs 2..{MAX_IDENTITIES} groups")
    if "source" not in cfg:
        raise BuildError(f"identity {tag}: needs a source")
    known = {names[i] for i in ids}
    shares = np.zeros((len(ids), len(groups)))
    for g, group in enumerate(groups[1:], start=1):
        table = group.get("provinces", {})
        unknown = set(table) - known
        if unknown:
            raise BuildError(f"identity {tag}/{group['key']}: unknown provinces {sorted(unknown)}")
        for row, pid_ in enumerate(ids):
            shares[row, g] = table.get(names[pid_], group.get("elsewhere", 0.0))
    others = shares[:, 1:].sum(axis=1)
    if (others > 1.0 + 1e-9).any():
        bad = [names[ids[r]] for r in np.nonzero(others > 1.0 + 1e-9)[0]]
        raise BuildError(f"identity {tag}: groups add up to more than 100% in {bad}")
    shares[:, 0] = 1.0 - others
    meta = [{k: grp[k] for k in ("key", "name", "name_tr", "note") if k in grp} for grp in groups]
    return meta, shares


CELLS_PER_IDENTITY = 24
SCALARS = ("economy", "values", "authority", "trust", "activism")
OFFSET_KEYS = {
    "age": ["18-29", "30-44", "45-64", "65+"],
    "education": ["low", "mid", "high"],
    "settlement": ["urban", "rural"],
}


def check_fields(where: str, d: dict, media: list[str], issues: list[str]) -> None:
    for k, v in d.items():
        if k == "media":
            bad = set(v) - set(media)
        elif k == "demands":
            bad = set(v) - set(issues)
        elif k in SCALARS:
            continue
        else:
            bad = {k}
        if bad:
            raise BuildError(f"opinion {where}: unknown {sorted(bad)}")


def merged(common: dict, own: dict) -> dict:
    """Country override on top of a common offset, field by field (and channel by channel)."""
    out = {k: (dict(v) if isinstance(v, dict) else v) for k, v in common.items()}
    for k, v in own.items():
        if isinstance(v, dict):
            out.setdefault(k, {}).update(v)
        else:
            out[k] = v
    return out


def opinion_cells(tag: str, cfg: dict, id_meta: list[dict]) -> dict:
    """Starting opinions of every cell of a country (TASARIM.md §6.2): base plus the offsets of
    the cell's age, education, settlement and identity. Cell order as in `cells`."""
    media, common_issues = cfg["media"], cfg["issues"]
    region = next((r for r, rc in cfg["region"].items() if tag in rc["countries"]), None)
    own = cfg.get(tag)
    if own is not None and region is not None:
        raise BuildError(f"opinion {tag}: has its own section and is in region {region}")
    if own is None and region is None:
        raise BuildError(f"opinion {tag}: no section and no region")
    src = own if own is not None else cfg["region"][region]
    issues = common_issues + list(own.get("issues", [])) if own else list(common_issues)
    issue_names = dict(cfg["issue_names"])
    if own:
        issue_names.update(own.get("issue_names", {}))
    missing = [i for i in issues if i not in issue_names]
    if missing:
        raise BuildError(f"opinion {tag}: issues without names {missing}")

    base = {**src["base"], "media": src["media"], "demands": src["demands"]}
    check_fields(f"{tag} base", base, media, issues)
    if set(src["base"]) != set(SCALARS):
        raise BuildError(f"opinion {tag}: base needs exactly {SCALARS}")

    axes = []
    own_offsets = own.get("offsets", {}) if own else {}
    for axis, keys in OFFSET_KEYS.items():
        unknown = set(own_offsets.get(axis, {})) - set(keys)
        if unknown:
            raise BuildError(f"opinion {tag}: unknown {axis} keys {sorted(unknown)}")
        row = []
        for k in keys:
            o = merged(cfg["offsets"][axis].get(k, {}), own_offsets.get(axis, {}).get(k, {}))
            check_fields(f"{tag} {axis}.{k}", o, media, issues)
            row.append(o)
        axes.append(row)
    own_identity = own.get("identity", {}) if own else {}
    keys = [m["key"] for m in id_meta]
    unknown = set(own_identity) - set(keys)
    if unknown:
        raise BuildError(f"opinion {tag}: identity offsets for unknown groups {sorted(unknown)}")
    identity = [own_identity.get(k, cfg["offsets"]["identity"].get(k, {})) for k in keys] or [{}]
    for k, o in zip(keys, identity):
        check_fields(f"{tag} identity.{k}", o, media, issues)

    n = len(identity) * CELLS_PER_IDENTITY
    scal = np.zeros((n, len(SCALARS)))
    med = np.zeros((n, len(media)))
    dem = np.zeros((n, len(issues)))
    i = 0
    for g in range(len(identity)):
        for a in range(4):
            for e in range(3):
                for st in range(2):
                    parts = [base, axes[0][a], axes[1][e], axes[2][st], identity[g]]
                    for part in parts:
                        for j, f in enumerate(SCALARS):
                            scal[i, j] += part.get(f, 0.0)
                        for j, ch in enumerate(media):
                            med[i, j] += part.get("media", {}).get(ch, 0.0)
                        for j, issue in enumerate(issues):
                            dem[i, j] += part.get("demands", {}).get(issue, 0.0)
                    i += 1
    scal[:, :3] = np.clip(scal[:, :3], -1, 1)
    scal[:, 3:] = np.clip(scal[:, 3:], 0, 1)
    med = np.clip(med, 0.01, None)
    med /= med.sum(axis=1, keepdims=True)
    dem = np.clip(dem, 0.0, None)
    dem /= dem.sum(axis=1, keepdims=True)
    r4 = lambda a: [round(float(x), 3) for x in a.ravel()]
    return {
        "source": own["source"] if own else f"regional default ({region}): common offsets only, no country values yet",
        "region_default": region,
        "issues": [{"key": k, **issue_names[k]} for k in issues],
        "ideology": r4(scal[:, :3]),
        "trust": r4(scal[:, 3]),
        "activism": r4(scal[:, 4]),
        "media": r4(med),
        "demands": r4(dem),
    }


def main() -> int:
    sc = tomllib.loads((HERE / "society_2027.toml").read_text(encoding="utf-8"))
    identity_cfg = tomllib.loads((HERE / "identity_2027.toml").read_text(encoding="utf-8"))
    opinion_cfg = tomllib.loads((HERE / "opinion_2027.toml").read_text(encoding="utf-8"))
    for region, tags in world.regions().items():
        opinion_cfg["region"][region].setdefault("countries", []).extend(t for t in tags if t not in opinion_cfg)
    year = int(sc["year"])
    edu_cfg = sc["education"]
    overrides = edu_cfg.get("override", {})

    for p in (GHS_POP, WPP_AGE, WPP_IND, WDI):
        if not p.exists():
            raise BuildError(f"missing {p.relative_to(HERE)}; run download.py first")

    pjson = json.loads((MAP / "provinces.json").read_text(encoding="utf-8"))
    cjson = json.loads((MAP / "countries.json").read_text(encoding="utf-8"))
    meta = pjson["meta"]
    provinces = pjson["provinces"]
    playable = [c["tag"] for c in cjson["countries"] if c["playable"]]
    source = {t: sc["source"].get(t, t) for t in playable}

    # 1. GHSL per province
    values, density, pid, coastal = province_population(meta, int(sc["urban"]["neighbourhood_km"]))
    n = max(p["id"] for p in provinces) + 1
    g_total = np.bincount(pid, weights=values, minlength=n)
    print(f"GHSL: {g_total[1:].sum() / 1e6:.1f} M people on the map's land, "
          f"{100 * coastal:.2f}% of them from coastal cells moved onto land")
    wdi = load_wdi(int(sc["education"]["min_year"]))

    owned: dict[str, list[int]] = {}
    for p in provinces:
        owned.setdefault(p["owner"], []).append(p["id"])
    key_to_id = {p["key"]: p["id"] for p in provinces}
    owner_of = np.full(n, "", dtype=object)
    for p in provinces:
        owner_of[p["id"]] = p["owner"]
    number = {t: i for i, t in enumerate(playable)}
    owner_no = np.array([number.get(t, -1) for t in owner_of])
    cell_no = owner_no[pid]
    by_owner = np.argsort(cell_no, kind="stable")
    edges = np.searchsorted(cell_no[by_owner], np.arange(len(playable) + 1))
    cells_of = {t: by_owner[edges[i]:edges[i + 1]] for t, i in number.items()}
    owner_no = None
    cell_owner = _Owner(cell_no, number)
    empty = [p["key"] for p in provinces if p["playable"] and g_total[p["id"]] == 0]
    if empty:
        print(f"note: {len(empty)} playable provinces have no GHSL population: {empty[:8]}")

    # 2. WPP totals; a location shared by several game countries is split by GHSL share
    codes = set(source.values())
    combined = sc.get("combined", {})
    fixed_total = {t: float(o["population"]) for t, o in sc.get("population", {}).get("override", {}).items()}
    ages_by_code, demography = load_wpp(year, codes | {x for more in combined.values() for x in more})
    for code, more in combined.items():
        for x in more:
            ages_by_code[code] = ages_by_code[code] + ages_by_code[x]
    group_total = {code: sum(g_total[owned.get(t, [])].sum() for t in playable if source[t] == code)
                   for code in codes}
    share_of = {t: g_total[owned.get(t, [])].sum() / group_total[source[t]] for t in playable}
    for t in playable:
        if share_of[t] <= 0:
            raise BuildError(f"{t}: no GHSL population in its provinces")
    for t, people in fixed_total.items():
        share_of[t] = people / ages_by_code[source[t]].sum()
    population_of = {t: ages_by_code[source[t]].sum() * share_of[t] for t in playable}
    raw_ghs_of = {t: g_total[owned[t]].sum() for t in playable}

    # 3. turn the grid into people, country by country:
    #    a. scale every cell so the country matches its WPP total
    #    b. calibration: groups of provinces listed with official figures get the official shares
    #       (of the population the grid gives all listed groups together); the grid only spreads
    #       people inside each group
    #    c. override: single provinces with a hand figure get exactly it; the rest of the country
    #       shares what is left
    calibration = sc.get("calibration", {})
    prov_override = sc.get("province", {}).get("override", {})
    for key, o in prov_override.items():
        if key not in key_to_id:
            raise BuildError(f"[province.override] unknown province '{key}'")
        if "note" not in o:
            raise BuildError(f"[province.override] '{key}' needs a note")
    calibrated = {}
    for tag in playable:
        values[cells_of[tag]] *= population_of[tag] / raw_ghs_of[tag]
        if tag not in calibration and not any(k.startswith(tag + ":") for k in prov_override):
            continue
        sel = cell_owner == tag

        if tag in calibration:
            cal = calibration[tag]
            groups, seen = [], set()
            for g in cal["groups"]:
                gids = []
                for name in g["provinces"]:
                    key = f"{tag}:{name}"
                    if key not in key_to_id:
                        raise BuildError(f"[calibration.{tag}] unknown province '{name}'")
                    if key in seen:
                        raise BuildError(f"[calibration.{tag}] '{name}' is in two groups")
                    seen.add(key)
                    gids.append(key_to_id[key])
                groups.append((gids, float(g["population"])))
            masks = [np.isin(pid, gids) for gids, _ in groups]
            pool = sum(values[m].sum() for m in masks)
            ref_sum = sum(r for _, r in groups)
            for (gids, ref), m in zip(groups, masks):
                values[m] *= pool * ref / ref_sum / values[m].sum()
            calibrated[tag] = f"{len(groups)} province groups calibrated to {cal['source']}"
            print(f"calibrate {tag}: {len(groups)} groups, {100 * pool / population_of[tag]:.0f}% of the population")

        fixed = {key_to_id[k]: float(o["population"]) for k, o in prov_override.items()
                 if owner_of[key_to_id[k]] == tag}
        if fixed:
            is_fixed = np.isin(pid, list(fixed)) & sel
            rest = population_of[tag] - sum(fixed.values())
            rest_now = values[sel & ~is_fixed].sum()
            if rest <= 0 or rest_now <= 0:
                raise BuildError(f"{tag}: province overrides leave no population for the rest")
            values[sel & ~is_fixed] *= rest / rest_now
            for fid, target in fixed.items():
                cells = pid == fid
                print(f"override {provinces[fid - 1]['key']}: {values[cells].sum() / 1e6:.2f} M from the grid "
                      f"-> {target / 1e6:.2f} M")
                values[cells] *= target / values[cells].sum()
    g_total = np.bincount(pid, weights=values, minlength=n)

    # 4. urban: the national share, placed on the densest cells
    g_urban = np.zeros(n)
    urban_hand = sc["urban"].get("override", {})
    urban_src = {}
    for tag in playable:
        code = source[tag]
        if tag in urban_hand:
            share, yr = float(urban_hand[tag]), "hand"
        elif code in wdi["SP.URB.TOTL.IN.ZS"]:
            share, yr = wdi["SP.URB.TOTL.IN.ZS"][code]
        else:
            raise BuildError(f"{tag}: no national urban share for {code}; add [urban.override] {tag}")
        sel = cells_of[tag]
        mask = urban_cells(values[sel], density[sel], share / 100)
        g_urban += np.bincount(pid[sel][mask], weights=values[sel][mask], minlength=n)
        urban_src[tag] = f"{'hand estimate' if yr == 'hand' else f'WDI {yr} national definition'} ({share:.1f}%)"

    # suspicious spots for a human to check: the densest single grid cells
    top = np.argsort(-values)[:8]
    print("densest grid cells:", ", ".join(
        f"{provinces[pid[i] - 1]['key'] if pid[i] else '-'} {values[i] / 1e3:.0f}k" for i in top))

    unknown_tags = set(identity_cfg) - set(playable)
    if unknown_tags:
        raise BuildError(f"identity_2027.toml: unknown countries {sorted(unknown_tags)}")

    # where the World Bank has no attainment: a line through the countries that have it, by income
    income_hand = edu_cfg.get("income", {})
    pcap = wdi["NY.GDP.PCAP.PP.CD"]

    def income_of(tag: str) -> float:
        code = source[tag]
        if tag in income_hand:
            return float(np.log(income_hand[tag]))
        if code in pcap:
            return float(np.log(pcap[code][0]))
        raise BuildError(f"{tag}: no income for the education estimate; add [education.income] {tag}")

    def by_income(ind: str, flip: bool):
        have = [c for c in wdi[ind] if c in pcap]
        ys = [wdi[ind][c][0] / 100 for c in have]
        return world.logit_line([float(np.log(pcap[c][0])) for c in have], [1 - y if flip else y for y in ys])

    guess_low, guess_high = by_income("SE.SEC.CUAT.LO.ZS", True), by_income("SE.TER.CUAT.ST.ZS", False)
    out_countries = []
    rows = []
    id_lines = []
    op_lines = []
    for tag in playable:
        code = source[tag]
        ids = owned.get(tag, [])
        ghs = g_total[ids].sum()
        ages = ages_by_code[code] * share_of[tag]
        population = ages.sum()
        age_pop = band_sums(ages, start_at=18)
        adults = age_pop.sum()
        children = population - adults
        urban_share = g_urban[ids].sum() / ghs

        # education (25+ attainment): World Bank, value by value replaced by hand overrides
        low25 = high25 = None
        notes = []
        if code in wdi["SE.SEC.CUAT.LO.ZS"]:
            v, y = wdi["SE.SEC.CUAT.LO.ZS"][code]
            low25 = 1 - v / 100
            notes.append(f"low: WDI {y}")
        if code in wdi["SE.TER.CUAT.ST.ZS"]:
            v, y = wdi["SE.TER.CUAT.ST.ZS"][code]
            high25 = v / 100
            notes.append(f"high: WDI {y}")
        o = overrides.get(code, {})
        if "low" in o or "high" in o:
            if "note" not in o:
                raise BuildError(f"[education.override.{code}] needs a note")
            if "low" in o:
                low25 = o["low"] / 100
            if "high" in o:
                high25 = o["high"] / 100
            notes = [n for n in notes if n.split(":")[0] not in o]
            notes.append(f"{'/'.join(k for k in ('low', 'high') if k in o)}: hand estimate ({o['note']})")
        if low25 is None:
            low25 = float(guess_low(income_of(tag)))
            notes.append("low: estimated from income")
        if high25 is None:
            high25 = min(float(guess_high(income_of(tag))), 0.95 - low25)
            notes.append("high: estimated from income")
        edu_src = "; ".join(notes)
        edu = education_by_age(ages, low25, high25, edu_cfg)
        cells = cell_table(age_pop, edu, urban_share, sc["urban"])

        # identity: each group's urban and rural people follow its province shares; within a
        # settlement type, groups are assumed to have the country's age and education mix
        sorted_ids = sorted(ids)
        id_meta, id_shares = identity_split(tag, identity_cfg.get(tag), sorted_ids,
                                            {p["id"]: p["name"] for p in provinces})
        urb = g_urban[sorted_ids]
        rur = g_total[sorted_ids] - urb
        by_settlement = np.stack([urb @ id_shares, rur @ id_shares], axis=1)   # [group][urban, rural]
        totals = by_settlement.sum(axis=0)
        frac = np.divide(by_settlement, totals, out=np.zeros_like(by_settlement), where=totals > 0)
        full_cells = frac[:, None, None, :] * cells[None, :, :, :]               # [group][age][edu][settlement]

        prov_rows = []
        for row, pid_ in enumerate(sorted_ids):
            r = [pid_, round(float(urb[row])), round(float(rur[row]))]
            if id_meta:
                r += [round(float(x), 4) for x in id_shares[row]]
            prov_rows.append(r)
        op = opinion_cells(tag, opinion_cfg, id_meta)
        w = full_cells.ravel()
        ideo = np.array(op["ideology"]).reshape(-1, 3)
        top = sorted(zip(np.array(op["demands"]).reshape(len(w), -1).T @ w, [i["key"] for i in op["issues"]]), reverse=True)[:3]
        op_lines.append(f"{tag:4} {'(' + op['region_default'] + ')' if op['region_default'] else '':14} "
                        f"eco {w @ ideo[:, 0]:+.2f} val {w @ ideo[:, 1]:+.2f} aut {w @ ideo[:, 2]:+.2f} "
                        f"trust {w @ np.array(op['trust']):.2f} act {w @ np.array(op['activism']):.2f} | "
                        + ", ".join(f"{k} {100 * v:.0f}%" for v, k in top))
        if id_meta:
            nat = by_settlement.sum(axis=1) / by_settlement.sum()
            id_lines.append(f"{tag}: " + ", ".join(f"{m['key']} {100 * x:.1f}%" for m, x in zip(id_meta, nat)))

        economy = {}
        for ind in ("NY.GDP.PCAP.PP.CD", "NY.GDP.MKTP.CD", "SL.UEM.TOTL.ZS", "SL.UEM.1524.ZS",
                    "FP.CPI.TOTL.ZG", "IT.NET.USER.ZS", "SE.TER.ENRR"):
            v = wdi.get(ind, {}).get(code)
            economy[ind] = None if v is None else {"value": round(v[0], 3), "year": v[1]}

        out_countries.append({
            "tag": tag,
            "source": code,
            "population": round(float(population)),
            "adults": round(float(adults)),
            "children": round(float(children)),
            "age": [round(float(x)) for x in age_pop],
            "education": [[round(float(x), 4) for x in band] for band in edu],
            "education_source": edu_src,
            "urban_share": round(float(urban_share), 4),
            "urban_source": urban_src[tag],
            "province_source": "; ".join(x for x in [
                "GHSL GHS-POP 2020 grid",
                calibrated.get(tag),
                ", ".join(f"{k} by hand" for k in prov_override if k.startswith(tag + ":")) or None] if x),
            "identities": id_meta,
            "identity_source": identity_cfg[tag]["source"] if tag in identity_cfg else None,
            "cells": [round(float(x), 6) for x in full_cells.ravel()],
            "provinces": prov_rows,
            "opinion": op,
            "demography": demography[code],
            "economy": economy,
        })
        wb_urban = wdi.get("SP.URB.TOTL.IN.ZS", {}).get(code)
        rows.append((tag, population / 1e6, 100 * urban_share, None if wb_urban is None else wb_urban[0],
                     100 * low25, 100 * high25, 100 * edu[0, 2], 100 * edu[3, 2], raw_ghs_of[tag] / population))

    OUT.mkdir(parents=True, exist_ok=True)
    doc = {
        "meta": {
            "scenario": meta["scenario"],
            "year": year,
            "axes": sc["axes"],
            "cell_order": "identity-major: index = identity * 24 + (age * 3 + education) * 2 + settlement; "
                          "countries without identities have one implicit group",
            "opinion": {
                "ideology": "per cell [economy, values, authority], each -1..1: statist..market, "
                            "religious-traditional..secular-liberal, order-authoritarian..libertarian",
                "trust": "per cell, 0..1 trust in the government",
                "activism": "per cell, 0..1 tendency to vote, protest and organise",
                "media": "per cell, weights of " + ", ".join(opinion_cfg["media"]) + " (sum 1)",
                "demands": "per cell, weights of the country's issues in order (sum 1)",
            },
            "province_row": "[id, urban, rural] or, with identities, [id, urban, rural, share of each identity]",
            "attribution": ATTRIBUTION,
            "economy_labels": {k: v["label"] for k, v in json.loads(WDI.read_text(encoding="utf-8")).items()
                               if not k.startswith("_")},
            "demography_labels": WPP_DEMOGRAPHY,
        },
        "countries": out_countries,
    }
    (OUT / "society.json").write_text(json.dumps(doc, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")

    print(f"{'tag':4} {'pop M':>7} {'urb%':>5} {'WB%':>5} {'low25':>6} {'hi25':>5} {'hi18':>5} {'hi65':>5} {'ghs/wpp':>7}")
    for t, pm, u, wbu, l25, h25, h18, h65, ratio in rows:
        wbs = "  -  " if wbu is None else f"{wbu:5.0f}"
        print(f"{t:4} {pm:7.2f} {u:5.0f} {wbs} {l25:6.0f} {h25:5.0f} {h18:5.0f} {h65:5.0f} {ratio:7.2f}")
    print(f"total {sum(r[1] for r in rows):.1f} M people in {len(rows)} countries")
    print("identity, national shares:")
    for line in id_lines:
        print("  " + line)
    print("opinion, national averages:")
    for line in op_lines:
        print("  " + line)
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    try:
        sys.exit(main())
    except BuildError as e:
        print(f"BUILD ERROR: {e}", file=sys.stderr)
        sys.exit(1)
