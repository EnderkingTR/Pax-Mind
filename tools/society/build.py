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
from pathlib import Path

import numpy as np
import pandas as pd
import rasterio
from pyproj import Transformer
from rasterio.windows import from_bounds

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
SEA_FILL_STEPS = 6  # coastal grid cells up to ~9 km out at sea go to the nearest land province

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
    to_grid = Transformer.from_crs(meta["projection"], "ESRI:54009", always_xy=True)

    # the map frame in the grid's projection (edges densified; the projections bend differently)
    t = np.linspace(0, 1, 200)
    fx = np.concatenate([c + t * a * width, c + t * a * width, np.full_like(t, c), np.full_like(t, c + a * width)])
    fy = np.concatenate([np.full_like(t, f), np.full_like(t, f + e * height), f + t * e * height, f + t * e * height])
    gx, gy = to_grid.transform(fx, fy)
    bounds = (gx.min() - 5000, gy.min() - 5000, gx.max() + 5000, gy.max() + 5000)

    with rasterio.open(GHS_POP) as src:
        win = from_bounds(*bounds, transform=src.transform).round_offsets().round_lengths()
        pop = src.read(1, window=win).astype(np.float32)
        wt = src.window_transform(win)
    pop[pop < 0] = 0  # nodata
    dense = box_sum(pop, neighbourhood)

    rows, cols = np.nonzero(pop > 0)
    values = pop[rows, cols].astype(np.float64)
    density = dense[rows, cols]
    x = wt.c + (cols + 0.5) * wt.a
    y = wt.f + (rows + 0.5) * wt.e
    mx, my = to_map.transform(x, y)
    px = np.floor((mx - c) / a).astype(np.int64)
    py = np.floor((my - f) / e).astype(np.int64)
    inside = (px >= 0) & (px < width) & (py >= 0) & (py < height)
    pid = np.zeros(len(values), dtype=np.int64)
    pid[inside] = land[py[inside], px[inside]]
    raw = np.zeros(len(values), dtype=np.int64)
    raw[inside] = ids[py[inside], px[inside]]
    coastal = values[(raw == 0) & (pid > 0)].sum() / max(values[pid > 0].sum(), 1)
    return values, density, pid, coastal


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
        best: dict[str, tuple[float, int]] = {}
        for r in block["rows"]:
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


def main() -> int:
    sc = tomllib.loads((HERE / "society_2027.toml").read_text(encoding="utf-8"))
    identity_cfg = tomllib.loads((HERE / "identity_2027.toml").read_text(encoding="utf-8"))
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
    cell_owner = owner_of[pid]
    empty = [p["key"] for p in provinces if p["playable"] and g_total[p["id"]] == 0]
    if empty:
        print(f"note: {len(empty)} playable provinces have no GHSL population: {empty[:8]}")

    # 2. WPP totals; a location shared by several game countries is split by GHSL share
    codes = set(source.values())
    ages_by_code, demography = load_wpp(year, codes)
    group_total = {code: sum(g_total[owned.get(t, [])].sum() for t in playable if source[t] == code)
                   for code in codes}
    share_of = {t: g_total[owned.get(t, [])].sum() / group_total[source[t]] for t in playable}
    for t in playable:
        if share_of[t] <= 0:
            raise BuildError(f"{t}: no GHSL population in its provinces")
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
        sel = cell_owner == tag
        values[sel] *= population_of[tag] / raw_ghs_of[tag]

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
    urban_src = {}
    for tag in playable:
        code = source[tag]
        if code not in wdi["SP.URB.TOTL.IN.ZS"]:
            raise BuildError(f"{tag}: no national urban share for {code}")
        share, yr = wdi["SP.URB.TOTL.IN.ZS"][code]
        sel = np.nonzero(cell_owner == tag)[0]
        mask = urban_cells(values[sel], density[sel], share / 100)
        g_urban += np.bincount(pid[sel][mask], weights=values[sel][mask], minlength=n)
        urban_src[tag] = f"WDI {yr} national definition ({share:.1f}%)"

    # suspicious spots for a human to check: the densest single grid cells
    top = np.argsort(-values)[:8]
    print("densest grid cells:", ", ".join(
        f"{provinces[pid[i] - 1]['key'] if pid[i] else '-'} {values[i] / 1e3:.0f}k" for i in top))

    unknown_tags = set(identity_cfg) - set(playable)
    if unknown_tags:
        raise BuildError(f"identity_2027.toml: unknown countries {sorted(unknown_tags)}")
    out_countries = []
    rows = []
    id_lines = []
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
        if low25 is None or high25 is None:
            raise BuildError(f"{tag}: no education attainment for {code}; add [education.override] {code} = ...")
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
            "province_row": "[id, urban, rural] or, with identities, [id, urban, rural, share of each identity]",
            "attribution": ATTRIBUTION,
            "economy_labels": {k: v["label"] for k, v in json.loads(WDI.read_text(encoding="utf-8")).items()},
            "demography_labels": WPP_DEMOGRAPHY,
        },
        "countries": out_countries,
    }
    (OUT / "society.json").write_text(json.dumps(doc, ensure_ascii=False, indent=1), encoding="utf-8")

    print(f"{'tag':4} {'pop M':>7} {'urb%':>5} {'WB%':>5} {'low25':>6} {'hi25':>5} {'hi18':>5} {'hi65':>5} {'ghs/wpp':>7}")
    for t, pm, u, wbu, l25, h25, h18, h65, ratio in rows:
        wbs = "  -  " if wbu is None else f"{wbu:5.0f}"
        print(f"{t:4} {pm:7.2f} {u:5.0f} {wbs} {l25:6.0f} {h25:5.0f} {h18:5.0f} {h65:5.0f} {ratio:7.2f}")
    print(f"total {sum(r[1] for r in rows):.1f} M people in {len(rows)} countries")
    print("identity, national shares:")
    for line in id_lines:
        print("  " + line)
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    try:
        sys.exit(main())
    except BuildError as e:
        print(f"BUILD ERROR: {e}", file=sys.stderr)
        sys.exit(1)
