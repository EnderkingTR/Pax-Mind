"""Builds the Pax Mind province map from Natural Earth + scenario_2027.toml.

Usage (from tools/mapgen):  .venv/Scripts/python.exe build.py

Outputs, in game/assets/map/:
  provinces.idmap  binary: b"PXID", u32 version, u32 width, u32 height, u32 raw_length,
                   then zlib-compressed width*height little-endian u16 province ids (0 = sea)
  provinces_fine.idmap  the same at FINE times the resolution, only for drawing smooth shores and borders
  provinces.json   map metadata and the province list
  countries.json   country list (playable, de facto, off-map)
  seas.idmap       sea zones, same format, on a grid seas.step times coarser (0 = land or ice)
  provinces.json also lists the sea zones
And tools/mapgen/out/preview.png, a country-coloured preview for a quick look.
"""
from __future__ import annotations

import json
import math
import struct
import sys
import time
import tomllib
import zlib
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import geopandas as gpd
import numpy as np
import pandas as pd
from PIL import Image
from rasterio import features
from rasterio.transform import from_origin
from scipy import ndimage
from shapely import voronoi_polygons
from shapely.geometry import MultiPoint, Point
from shapely.ops import nearest_points, unary_union

import seas
import world

HERE = Path(__file__).parent
RAW = HERE / "data" / "raw"
OUT_GAME = HERE.parent.parent / "game" / "assets" / "map"
OUT_DEBUG = HERE / "out"
START = time.perf_counter()
FINE = 2  # finer grid for drawing; the game itself counts in pixels of the plain one
EQUAL_AREA = 6933  # for km2

# Muted, print-like palette (no neon). Neighbouring countries get different colours.
PALETTE = ["#C8B48E", "#A9B892", "#D3A28F", "#9EB0C2", "#C9A1A6",
           "#D6C27A", "#8FAEA6", "#B7A58C", "#BFC79A", "#D9B69A"]
OFFMAP_COLOR = "#D6D1C4"


class BuildError(Exception):
    pass


def load(layer: str) -> gpd.GeoDataFrame:
    return gpd.read_file(RAW / layer / f"{layer}.shp")


def require_all(wanted, found, what: str):
    missing = sorted(set(wanted) - set(found))
    if missing:
        raise BuildError(f"{what}: not found in data: {missing}")


def fill_missing_regions(rows: gpd.GeoDataFrame, mask: pd.Series) -> None:
    """Gives units without a NE region the region of the neighbour they share the longest border with."""
    for _ in range(20):
        todo = rows.index[mask & rows["region"].isna()]
        if len(todo) == 0:
            return
        known = rows[mask & rows["region"].notna()]
        changed = False
        for i in todo:
            g = rows.at[i, "geometry"]
            best, best_len = None, 0.0
            for j, other in known.iterrows():
                shared = g.boundary.intersection(other.geometry.boundary).length if g.touches(other.geometry) or g.intersects(other.geometry) else 0.0
                if shared > best_len:
                    best, best_len = other["region"], shared
            if best is not None:
                rows.at[i, "region"] = best
                changed = True
        if not changed:
            break
    left = rows.loc[mask & rows["region"].isna(), "ne_name"].tolist()
    if left:
        raise BuildError(f"could not assign a region to: {left}")


def polygons(g):
    """The polygons of a (multi)polygon or collection, ignoring lines and points."""
    if g.is_empty:
        return []
    if g.geom_type == "Polygon":
        return [g]
    if hasattr(g, "geoms"):
        return [p for part in g.geoms for p in polygons(part)]
    return []


def attach(piece, parts: dict, skip: str | None = None) -> str:
    """Name of the part a loose piece belongs to: the one it shares the longest border with, else the nearest."""
    best, best_len = None, 0.0
    for name, g in parts.items():
        if name == skip:
            continue
        shared = piece.boundary.intersection(g.buffer(1.0)).length
        if shared > best_len:
            best, best_len = name, shared
    if best is None:
        best = min((n for n in parts if n != skip), key=lambda n: piece.distance(parts[n]))
    return best


def split_geometry(P, seeds: list[tuple[str, Point]], adm2: gpd.GeoDataFrame | None, label: str) -> dict:
    """Splits province P (projected) into one part per seed.

    With district (ADM2) data, every district goes whole to the nearest seed, so the new borders are
    real district borders; only a district that contains two or more seeds is cut between them.
    Without it, P is cut between the seeds (Voronoi).
    """
    names = [n for n, _ in seeds]
    if len(set(names)) != len(names):
        raise BuildError(f"split {label}: duplicate part names")
    for k, (n, p) in enumerate(seeds):
        if P.contains(p):
            continue
        # coastal towns can fall just offshore on the generalised Natural Earth coast
        if P.distance(p) > 20_000:
            raise BuildError(f"split {label}: seed '{n}' is outside the province")
        seeds[k] = (n, nearest_points(P.buffer(-1_000), p)[0])

    if adm2 is not None:
        cand = adm2[adm2.intersects(P)]
        inter = cand.geometry.intersection(P)
        share = inter.area / cand.geometry.area
        cells = [g for g, s in zip(inter, share) if s >= 0.5 and not g.is_empty]
        if not cells:
            raise BuildError(f"split {label}: no districts found")
    else:
        cells = [P]

    pieces: dict[str, list] = {n: [] for n in names}
    for cell in cells:
        inside = [k for k, (_, p) in enumerate(seeds) if cell.contains(p)]
        if len(inside) == 1:
            pieces[names[inside[0]]].append(cell)
        elif len(inside) >= 2:
            pts = [seeds[k][1] for k in inside]
            vor = voronoi_polygons(MultiPoint(pts), extend_to=cell.envelope.buffer(1e6))
            for v in vor.geoms:
                k = next(k for k in inside if v.contains(seeds[k][1]))
                pieces[names[k]].append(v.intersection(cell))
        else:
            rp = cell.representative_point()
            pieces[min(names, key=lambda n: rp.distance(dict(seeds)[n]))].append(cell)

    empty = [n for n, v in pieces.items() if not v]
    if empty:
        raise BuildError(f"split {label}: parts without land: {empty}")
    parts = {n: unary_union(v) for n, v in pieces.items()}

    # land of P that no district covered (data sets never match exactly), and small stray pieces of a
    # part that touch another part, go to the part they share the longest border with.
    # Large pieces and islands stay (a seed can sit on an island, e.g. Abu Dhabi city).
    loose = polygons(P.difference(unary_union(list(parts.values()))))
    for n in names:
        polys = polygons(parts[n])
        total = sum(p.area for p in polys)
        main = max(polys, key=lambda p: p.area)
        others = [g.buffer(1.0) for o, g in parts.items() if o != n]
        keep = []
        for p in polys:
            stray = p is not main and p.area < 0.25 * total and any(p.intersects(g) for g in others)
            (loose if stray else keep).append(p)
        parts[n] = unary_union(keep)
    for p in sorted(loose, key=lambda g: -g.area):
        target = attach(p, parts)
        parts[target] = unary_union([parts[target], p])
    return parts


def grow_small(ids: np.ndarray, fine: np.ndarray, counts: np.ndarray, least: int) -> None:
    """Lets provinces of a few pixels (islands, city states on the shore) grow into the sea until they can be clicked."""
    grown = 0
    boxes = ndimage.find_objects(ids.astype(np.int32))
    for pid in range(1, len(counts)):
        if counts[pid] >= least or boxes[pid - 1] is None:
            continue
        sy, sx = boxes[pid - 1]
        y0, y1 = max(0, sy.start - 5), min(ids.shape[0], sy.stop + 5)
        x0, x1 = max(0, sx.start - 5), min(ids.shape[1], sx.stop + 5)
        if (y1 - y0) * (x1 - x0) > 60 * 60:   # scattered over an ocean: grow around its largest island only
            lab, n = ndimage.label(ids[y0:y1, x0:x1] == pid)
            big = 1 + int(np.argmax(ndimage.sum(lab > 0, lab, range(1, n + 1))))
            oy, ox = ndimage.find_objects(lab)[big - 1]
            y0, y1, x0, x1 = max(0, y0 + oy.start - 5), y0 + oy.stop + 5, max(0, x0 + ox.start - 5), x0 + ox.stop + 5
        for grid, k in ((ids, 1), (fine, FINE)):
            win = grid[y0 * k:y1 * k, x0 * k:x1 * k]
            dist = ndimage.distance_transform_edt(win != pid)
            reach = 0.0
            while (win == pid).sum() < least * k * k and reach < 4 * k:
                reach += 0.5
                win[(win == 0) & (dist <= reach)] = pid
        grown += 1
    print(f"{grown} small provinces grown into the sea")


def step(name: str) -> None:
    print(f"[{time.perf_counter() - START:5.0f} s] {name}", flush=True)


def main() -> int:
    sc = tomllib.loads((HERE / "scenario_2027.toml").read_text(encoding="utf-8"))
    m = sc["map"]
    a0 = load("ne_10m_admin_0_countries")
    a1 = load("ne_10m_admin_1_states_provinces")
    dz = load("ne_10m_admin_0_disputed_areas")
    places = load("ne_10m_populated_places")
    wc = sc["world"]
    proj = world.Miller(m["lon_0"])
    auto, deps = world.countries(a0, sc)
    sc["countries"] += auto

    a1["geometry"] = a1.geometry.make_valid()
    countries = {c["tag"]: c for c in sc["countries"]}
    ne_to_tag = {ne: c["tag"] for c in sc["countries"] for ne in c["ne"]}
    ne_to_tag |= {ne: d["owner"] for ne, d in deps.items()} | wc["join"]

    # ---- 1. base units from admin-1
    step("base units")
    base = a1[a1.adm0_a3.isin(list(ne_to_tag))]
    nameless = base["name"].isna() & base["name_alt"].isna()   # specks of land nobody lives on
    base = base[~(nameless & (base.to_crs(EQUAL_AREA).area < 100e6) & (base.groupby("adm0_a3")["name"].transform("size") > 1))]
    rows = gpd.GeoDataFrame({
        "tag": base["adm0_a3"].map(ne_to_tag).values,
        "ne_code": base["adm0_a3"].values,
        "ne_name": base["name"].fillna(base["name_alt"]).fillna(base["admin"]).values,
        "ne_name_tr": base["name_tr"].values,
        "region": base["region"].values,
        "geometry": base.geometry.values,
    }, crs=base.crs)
    # names the source gives to the wrong unit
    for tag, names in wc.get("rename", {}).items():
        mask = rows["tag"] == tag
        require_all(list(names), rows.loc[mask, "ne_name"], f"world.rename.{tag}")
        tr = dict(zip(rows.loc[mask, "ne_name"], rows.loc[mask, "ne_name_tr"]))
        rows.loc[mask, "ne_name_tr"] = [tr.get(names.get(n, n)) for n in rows.loc[mask, "ne_name"]]
        rows.loc[mask, "ne_name"] = [names.get(n, n) for n in rows.loc[mask, "ne_name"]]
    rows["region"] = rows["region"].where(rows["region"].notna() & (rows["region"] != ""), None)
    rows["group"] = rows["ne_name"]
    rows["name_tr"] = None
    rows["controller"] = None
    rows["occupied_share"] = 0.0

    # ---- 2. carve disputed areas out into their own provinces
    carved = []
    for cv in sc.get("carve", []):
        if "disputed_adm0" in cv:
            area = dz[dz["ADM0_A3"].isin(cv["disputed_adm0"])]
        else:
            require_all(cv["disputed_names"], dz["NAME"], f"carve {cv['name']}")
            area = dz[dz["NAME"].isin(cv["disputed_names"])]
        g = unary_union(area.geometry.values)
        rows["geometry"] = rows.geometry.difference(g)
        carved.append({"tag": cv["owner"], "ne_name": cv["name"], "region": None, "group": cv["name"],
                       "controller": cv["controller"], "occupied_share": float(cv["occupied_share"]), "geometry": g})
    rows = rows[~rows.geometry.is_empty].copy()

    # ---- 3. breakaway regions (at least half of a unit inside the area -> new owner)
    for br in sc.get("breakaway", []):
        d = br["disputed"]
        sel = dz[((dz["ADM0_A3"] == d["adm0"]) if "adm0" in d else (dz["NAME"] == d["name"])) & (dz["TYPE"] == d["type"])]
        if sel.empty:
            raise BuildError(f"breakaway area not found: {br['disputed']}")
        area = gpd.GeoSeries([unary_union(sel.geometry.values)], crs=dz.crs).to_crs(EQUAL_AREA).iloc[0]
        mask = rows["tag"] == br["from"]
        eq = rows.loc[mask].to_crs(EQUAL_AREA)
        share = eq.geometry.intersection(area).area / eq.geometry.area
        moved = share[share >= 0.5].index
        rows.loc[moved, "tag"] = br["to"]
        print(f"breakaway {br['from']} -> {br['to']}: {sorted(rows.loc[moved, 'ne_name'])}")

    # ---- 4. reassign by name (de facto control)
    for ra in sc.get("reassign", []):
        mask = (rows["tag"] == ra["from"]) & rows["ne_name"].isin(ra["provinces"])
        require_all(ra["provinces"], rows.loc[mask, "ne_name"], f"reassign {ra['from']}->{ra['to']}")
        rows.loc[mask, "tag"] = ra["to"]
        if "controller" in ra:
            rows.loc[mask, "controller"] = ra["controller"]
            rows.loc[mask, "occupied_share"] = 1.0

    # ---- 5. grouping
    step("grouping")
    groups_cfg = sc.get("groups", {})
    overseas = rows["ne_code"].isin(list(deps))
    for ne, d in deps.items():  # a land beyond the sea is one province of the state it belongs to
        dm = rows["ne_code"] == ne
        rows.loc[dm, ["group", "name_tr"]] = [d["name"], d["name_tr"]]
    pool = ProcessPoolExecutor(max_workers=6)
    merged = {tag: pool.submit(world.merge_units, rows[(rows["tag"] == tag) & ~overseas], tag, places, wc)
              for tag, c in countries.items() if c["merge"] == "auto"}
    for tag, c in countries.items():
        mask = (rows["tag"] == tag) & ~overseas
        if c["merge"] == "auto":
            for i, (gname, gtr) in merged[tag].result().items():
                rows.loc[i, ["group", "name_tr"]] = [gname, gtr]
        elif c["merge"] == "all":
            rows.loc[mask, "group"] = c["name"]
        elif c["merge"] == "region":
            fill_missing_regions(rows, mask)
            rows.loc[mask, "group"] = rows.loc[mask, "region"]
        for gname, names in groups_cfg.get(tag, {}).items():
            gm = mask & rows["ne_name"].isin(names)
            require_all(names, rows.loc[gm, "ne_name"], f"group {tag}/{gname}")
            rows.loc[gm, "group"] = gname

    if carved:
        rows = pd.concat([rows, gpd.GeoDataFrame(carved, crs=rows.crs)], ignore_index=True)

    rows["geometry"] = rows.geometry.make_valid()
    prov = rows.dissolve(by=["tag", "group"], aggfunc={"controller": "first", "occupied_share": "max", "name_tr": "first"}).reset_index()
    prov = prov.rename(columns={"group": "name"})
    prov["playable"] = True
    prov["controller"] = prov["controller"].where(prov["controller"].notna(), prov["tag"])

    def find(country: str, name: str) -> int:
        hit = prov.index[(prov["tag"] == country) & (prov["name"] == name)]
        if len(hit) != 1:
            raise BuildError(f"province not found: {country}/{name}")
        return hit[0]

    # ---- 5b. split very large provinces
    step("split")
    attribution = []
    adm2_cache: dict[str, gpd.GeoDataFrame | None] = {}

    def adm2_for(tag: str) -> gpd.GeoDataFrame | None:
        if tag not in adm2_cache:
            path = RAW / "geoboundaries" / f"{tag}-ADM2.geojson"
            adm2_cache[tag] = gpd.read_file(path).to_crs(m["split_projection"]) if path.exists() else None
            if path.exists():
                info = json.loads(path.with_name(f"{tag}-ADM2.meta.json").read_text(encoding="utf-8"))
                attribution.append(f"{tag} districts: geoBoundaries ({info['boundarySource']}), "
                                   f"{info['boundaryLicense']}")
        return adm2_cache[tag]

    split_rows, split_done = [], []
    for sp in sc.get("split", []):
        label = f"{sp['country']}/{sp['province']}"
        i = find(sp["country"], sp["province"])
        P = gpd.GeoSeries([prov.at[i, "geometry"]], crs=prov.crs).to_crs(m["split_projection"]).iloc[0]
        pts = gpd.GeoSeries([Point(s["at"]) for s in sp["parts"]], crs=prov.crs).to_crs(m["split_projection"])
        seeds = [(s["name"], p) for s, p in zip(sp["parts"], pts)]
        adm2 = adm2_for(sp["country"])
        parts = split_geometry(P, seeds, adm2, label)
        back = gpd.GeoSeries(list(parts.values()), crs=m["split_projection"]).to_crs(prov.crs).make_valid()
        for name, g in zip(parts, back):
            row = prov.loc[i].to_dict()
            row.update(name=name, geometry=g)
            split_rows.append(row)
        split_done.append(i)
        how = "districts" if adm2 is not None else "between towns"
        print(f"split {label} -> {len(parts)} parts ({how})")

    hand = {c["tag"] for c in sc["countries"] if c["merge"] != "auto"}
    prov["km2"] = prov.to_crs(EQUAL_AREA).geometry.area / 1e6
    cut = 0
    for i in prov.index[(prov["km2"] > wc["split_over_km2"]) & ~prov["tag"].isin(hand)]:
        if prov.at[i, "tag"] in wc["no_split"] or prov.at[i, "name"] in {d["name"] for d in deps.values()}:
            continue
        g, name = prov.at[i, "geometry"], prov.at[i, "name"]
        towns = places[places.intersects(g.envelope)]
        seeds = world.split_seeds(g, prov.at[i, "km2"], name, towns, wc)
        if seeds is None:
            print(f"note: {prov.at[i, 'tag']}/{name} is {prov.at[i, 'km2']:.0f} km2 and has no towns to be cut between")
            continue
        crs = world.local_crs(g)
        P = gpd.GeoSeries([g], crs=prov.crs).to_crs(crs).make_valid().buffer(0).iloc[0]
        pts = gpd.GeoSeries([p for _, _, p in seeds], crs=prov.crs).to_crs(crs)
        parts = split_geometry(P, [(n, p) for (n, _, _), p in zip(seeds, pts)], None, f"{prov.at[i, 'tag']}/{name}")
        back = [world.back(pg, crs, prov.crs) for pg in parts.values()]
        turkish = {n: tr for n, tr, _ in seeds}
        for n, pg in zip(parts, back):
            row = prov.loc[i].to_dict()
            row.update(name=n, geometry=pg)
            if n != name:
                row["name_tr"] = turkish[n]
            split_rows.append(row)
        split_done.append(i)
        cut += len(parts)
    print(f"cut {cut} parts out of very large provinces")
    if split_rows:
        prov = pd.concat([prov.drop(index=split_done), gpd.GeoDataFrame(split_rows, crs=prov.crs)],
                         ignore_index=True)
        prov = gpd.GeoDataFrame(prov, crs=a1.crs)
    dup = prov[prov.duplicated(["tag", "name"], keep=False)]
    if not dup.empty:
        raise BuildError(f"duplicate province names: {sorted(set(zip(dup['tag'], dup['name'])))}")

    # ---- 6. partial occupations and power centres
    prov["occupier"] = None
    prov["occupation_note"] = None
    for oc in sc.get("occupation", []):
        i = find(oc["country"], oc["province"])
        prov.at[i, "occupier"] = oc["occupier"]
        prov.at[i, "occupied_share"] = float(oc["share"])
        prov.at[i, "occupation_note"] = oc.get("note")
    full = prov["controller"] != prov["tag"]
    prov.loc[full, "occupier"] = prov.loc[full, "controller"]

    prov["power_center"] = None
    power_centers = []
    for pc in sc.get("power_center", []):
        for name in pc["provinces"]:
            prov.at[find(pc["country"], name), "power_center"] = pc["key"]
        power_centers.append({k: pc[k] for k in ("key", "name", "country", "level")})

    # ---- 7. small lands shown for context only
    # Hand-written countries split before may now hold a name twice
    names = prov.groupby(["tag", "name"]).cumcount()
    if (names > 0).any():
        raise BuildError(f"duplicate province names: {prov[names > 0][['tag', 'name']].values.tolist()}")
    off = a0[a0["ADM0_A3"].isin(wc["context"])]
    off_rows = gpd.GeoDataFrame({
        "tag": off["ADM0_A3"].values, "name": off["NAME"].values, "name_tr": off["NAME_TR"].values, "geometry": off.geometry.values}, crs=a0.crs)
    off_rows["playable"] = False
    off_rows["controller"] = off_rows["tag"]
    off_rows["occupied_share"] = 0.0
    for col in ("occupier", "occupation_note", "power_center"):
        off_rows[col] = None

    allp = gpd.GeoDataFrame(pd.concat([prov, off_rows], ignore_index=True), crs=a0.crs)
    allp = allp[~allp.geometry.is_empty].copy()
    allp["area_km2"] = allp.to_crs(EQUAL_AREA).geometry.area / 1e6

    # stable ids: playable first, then the rest; sorted by tag and name
    allp = allp.sort_values(by=["playable", "tag", "name"], ascending=[False, True, True]).reset_index(drop=True)
    allp["id"] = np.arange(1, len(allp) + 1)
    if allp["id"].max() > 65535:
        raise BuildError("too many provinces for u16 ids")

    # ---- 8. project and rasterise
    step("project")
    flat_geo = allp.copy()
    flat_geo["geometry"] = proj.project(allp.geometry)
    xmin, xmax = proj.xy(proj.cut, 0)[0], proj.xy(proj.cut + 360, 0)[0]
    ymin, ymax = proj.xy(0, m["lat_min"])[1], proj.xy(0, m["lat_max"])[1]
    width = int(m["width"])
    px = float(xmax - xmin) / width
    height = int((ymax - ymin) / px) // 4 * 4
    transform = from_origin(xmin, ymax, px, px)

    order = list(flat_geo[~flat_geo["playable"]].itertuples()) + list(flat_geo[flat_geo["playable"]].itertuples())
    shapes = [(r.geometry, int(r.id)) for r in order]
    ids = features.rasterize(shapes, out_shape=(height, width), transform=transform, fill=0, dtype="uint16")

    fine = features.rasterize(shapes, out_shape=(height * FINE, width * FINE), transform=from_origin(xmin, ymax, px / FINE, px / FINE),
                              fill=0, dtype="uint16")
    # tiny provinces must still own pixels
    thin = []
    counts = np.bincount(ids.ravel(), minlength=int(allp["id"].max()) + 1)
    for r in flat_geo.itertuples():
        if counts[r.id] == 0:
            mask = features.rasterize([(r.geometry, 1)], out_shape=(height, width), transform=transform,
                                      fill=0, dtype="uint8", all_touched=True).astype(bool)
            ids[mask] = r.id
            thin.append(r.id)
            print(f"note: {r.tag}/{r.name} needed all_touched rasterisation ({mask.sum()} px)")
    counts = np.bincount(ids.ravel(), minlength=int(allp["id"].max()) + 1)
    lost = [f"{r.tag}/{r.name}" for r in flat_geo.itertuples() if counts[r.id] == 0]
    if lost:
        raise BuildError(f"provinces without pixels: {lost}")

    for r in flat_geo[flat_geo["id"].isin(thin)].itertuples():
        fine[features.rasterize([(r.geometry, 1)], out_shape=fine.shape, transform=from_origin(xmin, ymax, px / FINE, px / FINE),
                                fill=0, dtype="uint8", all_touched=True) > 0] = r.id
    grow_small(ids, fine, counts, wc["min_pixels"])
    counts = np.bincount(ids.ravel(), minlength=int(allp["id"].max()) + 1)

    # ---- 9. adjacency and label positions from the raster
    step("adjacency")
    def pairs(a, b):
        mask = (a != b) & (a > 0) & (b > 0)
        p = np.stack([a[mask], b[mask]], axis=1)
        p.sort(axis=1)
        return p

    adj = np.unique(np.concatenate([pairs(ids[:, :-1], ids[:, 1:]), pairs(ids[:-1, :], ids[1:, :])]), axis=0)
    neighbours: dict[int, set[int]] = {}
    for a, b in adj:
        neighbours.setdefault(int(a), set()).add(int(b))
        neighbours.setdefault(int(b), set()).add(int(a))

    yy, xx = np.indices(ids.shape)
    flat = ids.ravel()
    cx = np.bincount(flat, weights=xx.ravel(), minlength=len(counts)) / np.maximum(counts, 1)
    cy = np.bincount(flat, weights=yy.ravel(), minlength=len(counts)) / np.maximum(counts, 1)

    # ---- 10. countries and colours
    step("countries")
    # "Near" countries (touching, or across a narrow sea up to ~180 km) must not share a colour.
    tags_by_id = dict(zip(allp["id"], allp["tag"]))
    tag_index = {t: i for i, t in enumerate(sorted(set(allp["tag"])))}
    id_to_tagidx = np.zeros(len(counts), dtype=np.int32) - 1
    for pid, t in tags_by_id.items():
        if t in countries:
            id_to_tagidx[pid] = tag_index[t]
    coarse = id_to_tagidx[ids[::4, ::4]]
    near_pairs = set()
    for s in range(1, 31):
        for a, b in ((coarse[:, :-s], coarse[:, s:]), (coarse[:-s, :], coarse[s:, :])):
            mask = (a != b) & (a >= 0) & (b >= 0)
            if mask.any():
                near_pairs.update(map(tuple, np.unique(np.stack([a[mask], b[mask]], 1), axis=0)))
    idx_to_tag = {i: t for t, i in tag_index.items()}
    country_adj: dict[str, set[str]] = {}
    for a, b in near_pairs:
        ta, tb = idx_to_tag[int(a)], idx_to_tag[int(b)]
        country_adj.setdefault(ta, set()).add(tb)
        country_adj.setdefault(tb, set()).add(ta)
    colors: dict[str, str] = {}
    used_count = {c: 0 for c in PALETTE}
    playable_tags = sorted(countries, key=lambda t: (-len(country_adj.get(t, ())), t))
    for t in playable_tags:
        taken = {colors.get(n) for n in country_adj.get(t, ())}
        free = [c for c in PALETTE if c not in taken] or PALETTE
        pick = min(free, key=lambda c: (used_count[c], PALETTE.index(c)))  # balance the palette
        colors[t] = pick
        used_count[pick] += 1

    country_list = []
    for t in sorted(countries):
        c = countries[t]
        country_list.append({"tag": t, "name": c["name"], "name_tr": c["name_tr"], "kind": c["kind"],
                             "playable": True, "color": colors[t]})
    for t, name, name_tr in sorted(set(zip(off_rows["tag"], off_rows["name"], off_rows["name_tr"]))):
        if t in countries or any(cl["tag"] == t for cl in country_list):
            continue
        country_list.append({"tag": t, "name": name, "name_tr": name_tr,
                             "kind": "offmap", "playable": False, "color": OFFMAP_COLOR})
    # great powers (TASARIM §9.2): one on the map keeps its provinces, the others have none
    for p in sc.get("powers", []):
        known = next((cl for cl in country_list if cl["tag"] == p["tag"]), None)
        if known is not None:
            known.update({"name": p["name"], "name_tr": p["name_tr"], "kind": "power"})
        else:
            country_list.append({"tag": p["tag"], "name": p["name"], "name_tr": p["name_tr"],
                                 "kind": "power", "playable": False, "color": OFFMAP_COLOR})

    # ---- 11. sea zones
    step("sea zones")
    zone_grid, zones, canals = seas.build(ids, transform, px, proj, load("ne_10m_geography_marine_polys"), sc["seas"], int(allp["playable"].sum()),
                                         {int(i) for i in allp.loc[allp["playable"], "id"] if not neighbours.get(int(i))})

    # ---- 12. write outputs
    step("write")
    OUT_GAME.mkdir(parents=True, exist_ok=True)
    OUT_DEBUG.mkdir(parents=True, exist_ok=True)

    for file, grid in (("provinces.idmap", ids), ("provinces_fine.idmap", fine), ("seas.idmap", zone_grid)):
        raw = grid.astype("<u2").tobytes()
        with open(OUT_GAME / file, "wb") as f:
            f.write(b"PXID")
            f.write(struct.pack("<IIII", 1, grid.shape[1], grid.shape[0], len(raw)))
            f.write(zlib.compress(raw, 9))

    def clean(v):
        return None if v is None or (isinstance(v, float) and math.isnan(v)) else v

    lon, lat = proj.lonlat(transform.c + (cx + 0.5) * px, transform.f - (cy + 0.5) * px)
    provinces_out = []
    for r in allp.itertuples():
        provinces_out.append({
            "id": int(r.id),
            "key": f"{r.tag}:{r.name}",
            "name": r.name,
            "owner": r.tag,
            "controller": r.controller,
            "occupier": clean(r.occupier),
            "occupied_share": round(float(r.occupied_share), 3),
            "occupation_note": clean(r.occupation_note),
            "power_center": clean(r.power_center),
            "playable": bool(r.playable),
            "area_km2": round(float(r.area_km2), 1),
            "pixels": int(counts[r.id]),
            "center": [round(float(cx[r.id]), 1), round(float(cy[r.id]), 1)],
            "lon": round(float(lon[r.id]), 3), "lat": round(float(lat[r.id]), 3),
            "neighbors": sorted(neighbours.get(int(r.id), set())),
        })

    meta = {
        "scenario": "2027-01-01",
        "width": width, "height": height,
        "projection": proj.crs,
        "transform": [transform.a, transform.b, transform.c, transform.d, transform.e, transform.f],
        "source": "Natural Earth 10m (public domain), with Pax Mind scenario edits",
        "attribution": attribution,
        "power_centers": power_centers,
    }
    (OUT_GAME / "provinces.json").write_text(
        json.dumps({"meta": meta, "provinces": provinces_out, "seas": zones, "canals": canals}, ensure_ascii=False, indent=1), encoding="utf-8")
    (OUT_GAME / "countries.json").write_text(
        json.dumps({"countries": country_list}, ensure_ascii=False, indent=1), encoding="utf-8")

    # preview
    lut = np.zeros((len(counts), 3), dtype=np.uint8)
    lut[0] = (201, 214, 216)
    color_of = {cl["tag"]: cl["color"] for cl in country_list}
    for r in allp.itertuples():
        h = color_of.get(r.tag, OFFMAP_COLOR).lstrip("#")
        lut[r.id] = tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))
    img = lut[ids]
    border = np.zeros(ids.shape, dtype=bool)
    border[:, 1:] |= ids[:, 1:] != ids[:, :-1]
    border[1:, :] |= ids[1:, :] != ids[:-1, :]
    img[border] = (img[border] * 0.6).astype(np.uint8)
    Image.fromarray(img).save(OUT_DEBUG / "preview.png")

    # summary
    n_play = int(allp["playable"].sum())
    print(f"map {width}x{height}, {px / 1000:.2f} km/px, {n_play} playable provinces, {len(allp) - n_play} other")
    print(f"idmap {(OUT_GAME / 'provinces.idmap').stat().st_size / 1e6:.2f} MB, fine {(OUT_GAME / 'provinces_fine.idmap').stat().st_size / 1e6:.2f} MB")
    small = allp[allp["playable"]].nsmallest(5, "area_km2")[["tag", "name", "area_km2"]]
    large = allp[allp["playable"]].nlargest(5, "area_km2")[["tag", "name", "area_km2"]]
    print("smallest:", [(t, n, round(a)) for t, n, a in small.itertuples(index=False)])
    print("largest :", [(t, n, round(a)) for t, n, a in large.itertuples(index=False)])
    per = allp[allp["playable"]].groupby("tag").size().to_dict()
    print(f"{len(per)} countries; provinces each, most first:", dict(sorted(per.items(), key=lambda kv: -kv[1])[:40]))
    print(f"{len(zones)} sea zones, {len({p for z in zones for p in z['coast']})} provinces on them")
    # Turkish names for the provinces nobody named by hand
    drafts = {f"{r.tag}:{r.name}": r.name_tr for r in allp.itertuples() if isinstance(r.name_tr, str) and r.name_tr}
    (OUT_DEBUG / "names_tr_draft.json").write_text(json.dumps(drafts, ensure_ascii=False, indent=1), encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    try:
        sys.exit(main())
    except BuildError as e:
        print(f"BUILD ERROR: {e}", file=sys.stderr)
        sys.exit(1)
