"""Builds the Pax Mind province map from Natural Earth + scenario_2027.toml.

Usage (from tools/mapgen):  .venv/Scripts/python.exe build.py

Outputs, in game/assets/map/:
  provinces.idmap  binary: b"PXID", u32 version, u32 width, u32 height, u32 raw_length,
                   then zlib-compressed width*height little-endian u16 province ids (0 = sea)
  provinces_fine.idmap  the same at FINE times the resolution, only for drawing smooth shores and borders
  provinces.json   map metadata and the province list
  countries.json   country list (playable, de facto, off-map)
And tools/mapgen/out/preview.png, a country-coloured preview for a quick look.
"""
from __future__ import annotations

import json
import math
import struct
import sys
import tomllib
import zlib
from pathlib import Path

import geopandas as gpd
import numpy as np
import pandas as pd
from PIL import Image
from rasterio import features
from rasterio.transform import from_origin
from shapely import voronoi_polygons
from shapely.geometry import MultiPoint, Point, box
from shapely.ops import nearest_points, unary_union

HERE = Path(__file__).parent
RAW = HERE / "data" / "raw"
OUT_GAME = HERE.parent.parent / "game" / "assets" / "map"
OUT_DEBUG = HERE / "out"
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


def main() -> int:
    sc = tomllib.loads((HERE / "scenario_2027.toml").read_text(encoding="utf-8"))
    m = sc["map"]
    a0 = load("ne_10m_admin_0_countries")
    a1 = load("ne_10m_admin_1_states_provinces")
    dz = load("ne_10m_admin_0_disputed_areas")

    countries = {c["tag"]: c for c in sc["countries"]}
    ne_to_tag = {ne: c["tag"] for c in sc["countries"] for ne in c["ne"]}

    # ---- 1. base units from admin-1
    base = a1[a1.adm0_a3.isin(list(ne_to_tag))]
    rows = gpd.GeoDataFrame({
        "tag": base["adm0_a3"].map(ne_to_tag).values,
        "ne_name": base["name"].fillna(base["name_alt"]).fillna("?").values,
        "region": base["region"].values,
        "geometry": base.geometry.values,
    }, crs=base.crs)
    rows["region"] = rows["region"].where(rows["region"].notna() & (rows["region"] != ""), None)
    rows["group"] = rows["ne_name"]
    rows["controller"] = None
    rows["occupied_share"] = 0.0

    # ---- 2. carve disputed areas out into their own provinces
    carved = []
    for cv in sc.get("carve", []):
        require_all(cv["disputed_names"], dz["NAME"], f"carve {cv['name']}")
        g = unary_union(dz[dz["NAME"].isin(cv["disputed_names"])].geometry.values)
        rows["geometry"] = rows.geometry.difference(g)
        carved.append({"tag": cv["owner"], "ne_name": cv["name"], "region": None, "group": cv["name"],
                       "controller": cv["controller"], "occupied_share": float(cv["occupied_share"]), "geometry": g})
    rows = rows[~rows.geometry.is_empty].copy()

    # ---- 3. breakaway regions (at least half of a unit inside the area -> new owner)
    for br in sc.get("breakaway", []):
        sel = dz[(dz["NAME"] == br["disputed"]["name"]) & (dz["TYPE"] == br["disputed"]["type"])]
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

    # ---- 5. grouping
    groups_cfg = sc.get("groups", {})
    for tag, c in countries.items():
        mask = rows["tag"] == tag
        if c["merge"] == "all":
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

    prov = rows.dissolve(by=["tag", "group"], aggfunc={"controller": "first", "occupied_share": "max"}).reset_index()
    prov = prov.rename(columns={"group": "name"})
    prov["playable"] = True
    prov["controller"] = prov["controller"].where(prov["controller"].notna(), prov["tag"])

    def find(country: str, name: str) -> int:
        hit = prov.index[(prov["tag"] == country) & (prov["name"] == name)]
        if len(hit) != 1:
            raise BuildError(f"province not found: {country}/{name}")
        return hit[0]

    # ---- 5b. split very large provinces
    attribution = []
    adm2_cache: dict[str, gpd.GeoDataFrame | None] = {}

    def adm2_for(tag: str) -> gpd.GeoDataFrame | None:
        if tag not in adm2_cache:
            path = RAW / "geoboundaries" / f"{tag}-ADM2.geojson"
            adm2_cache[tag] = gpd.read_file(path).to_crs(m["projection"]) if path.exists() else None
            if path.exists():
                info = json.loads(path.with_name(f"{tag}-ADM2.meta.json").read_text(encoding="utf-8"))
                attribution.append(f"{tag} districts: geoBoundaries ({info['boundarySource']}), "
                                   f"{info['boundaryLicense']}")
        return adm2_cache[tag]

    split_rows, split_done = [], []
    for sp in sc.get("split", []):
        label = f"{sp['country']}/{sp['province']}"
        i = find(sp["country"], sp["province"])
        P = gpd.GeoSeries([prov.at[i, "geometry"]], crs=prov.crs).to_crs(m["projection"]).iloc[0]
        pts = gpd.GeoSeries([Point(s["at"]) for s in sp["parts"]], crs=prov.crs).to_crs(m["projection"])
        seeds = [(s["name"], p) for s, p in zip(sp["parts"], pts)]
        adm2 = adm2_for(sp["country"])
        parts = split_geometry(P, seeds, adm2, label)
        back = gpd.GeoSeries(list(parts.values()), crs=m["projection"]).to_crs(prov.crs).make_valid()
        for name, g in zip(parts, back):
            row = prov.loc[i].to_dict()
            row.update(name=name, geometry=g)
            split_rows.append(row)
        split_done.append(i)
        how = "districts" if adm2 is not None else "between towns"
        print(f"split {label} -> {len(parts)} parts ({how})")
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

    # ---- 7. off-map context land and dependencies
    bbox_ll = box(m["lon_min"], m["lat_min"], m["lon_max"], m["lat_max"])
    deps = sc.get("dependencies", {})
    used = set(ne_to_tag) | set(deps)
    off = a0[~a0["ADM0_A3"].isin(list(used)) & a0.intersects(bbox_ll)]
    off_rows = gpd.GeoDataFrame({
        "tag": off["ADM0_A3"].values, "name": off["NAME"].values, "geometry": off.geometry.values}, crs=a0.crs)
    off_rows["playable"] = False
    dep_src = a0[a0["ADM0_A3"].isin(list(deps))]
    dep_rows = gpd.GeoDataFrame({
        "tag": [deps[c]["owner"] for c in dep_src["ADM0_A3"]],
        "name": [deps[c]["name"] for c in dep_src["ADM0_A3"]],
        "geometry": dep_src.geometry.values}, crs=a0.crs)
    dep_rows["playable"] = False
    for df in (off_rows, dep_rows):
        df["controller"] = df["tag"]
        df["occupied_share"] = 0.0
        df["occupier"] = None
        df["occupation_note"] = None
        df["power_center"] = None

    allp = pd.concat([prov, dep_rows, off_rows], ignore_index=True)
    allp = gpd.GeoDataFrame(allp, crs=a0.crs)
    allp["geometry"] = allp.geometry.intersection(bbox_ll)
    allp = allp[~allp.geometry.is_empty].copy()
    allp["area_km2"] = allp.to_crs(EQUAL_AREA).geometry.area / 1e6

    # stable ids: playable first, then the rest; sorted by tag and name
    allp = allp.sort_values(by=["playable", "tag", "name"], ascending=[False, True, True]).reset_index(drop=True)
    allp["id"] = np.arange(1, len(allp) + 1)
    if allp["id"].max() > 65535:
        raise BuildError("too many provinces for u16 ids")

    # ---- 8. project and rasterise
    proj = allp.to_crs(m["projection"])
    frame = gpd.GeoSeries([bbox_ll.segmentize(0.25)], crs=a0.crs).to_crs(m["projection"]).iloc[0]
    xmin, ymin, xmax, ymax = frame.bounds
    width = int(m["width"])
    px = (xmax - xmin) / width
    height = int(math.ceil((ymax - ymin) / px))
    transform = from_origin(xmin, ymax, px, px)

    order = list(proj[~proj["playable"]].itertuples()) + list(proj[proj["playable"]].itertuples())
    shapes = [(r.geometry, int(r.id)) for r in order]
    ids = features.rasterize(shapes, out_shape=(height, width), transform=transform, fill=0, dtype="uint16")

    # tiny provinces must still own pixels
    thin = []
    counts = np.bincount(ids.ravel(), minlength=int(allp["id"].max()) + 1)
    for r in proj.itertuples():
        if counts[r.id] == 0:
            mask = features.rasterize([(r.geometry, 1)], out_shape=(height, width), transform=transform,
                                      fill=0, dtype="uint8", all_touched=True).astype(bool)
            ids[mask] = r.id
            thin.append(r.id)
            print(f"note: {r.tag}/{r.name} needed all_touched rasterisation ({mask.sum()} px)")
    counts = np.bincount(ids.ravel(), minlength=int(allp["id"].max()) + 1)
    lost = [f"{r.tag}/{r.name}" for r in proj.itertuples() if counts[r.id] == 0]
    if lost:
        raise BuildError(f"provinces without pixels: {lost}")

    fine = features.rasterize(shapes, out_shape=(height * FINE, width * FINE), transform=from_origin(xmin, ymax, px / FINE, px / FINE),
                              fill=0, dtype="uint16")
    for r in proj[proj["id"].isin(thin)].itertuples():
        fine[features.rasterize([(r.geometry, 1)], out_shape=fine.shape, transform=from_origin(xmin, ymax, px / FINE, px / FINE),
                                fill=0, dtype="uint8", all_touched=True) > 0] = r.id

    # ---- 9. adjacency and label positions from the raster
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
    for t, name in sorted(set(zip(allp.loc[~allp["playable"], "tag"], allp.loc[~allp["playable"], "name"]))):
        if t in countries or any(cl["tag"] == t for cl in country_list):
            continue
        country_list.append({"tag": t, "name": "United Kingdom" if t == "GBR" else name, "name_tr": None,
                             "kind": "offmap", "playable": False, "color": OFFMAP_COLOR})
    # great powers (TASARIM §9.2): one on the map keeps its provinces, the others have none
    for p in sc.get("powers", []):
        known = next((cl for cl in country_list if cl["tag"] == p["tag"]), None)
        if known is not None:
            known.update({"name": p["name"], "name_tr": p["name_tr"], "kind": "power"})
        else:
            country_list.append({"tag": p["tag"], "name": p["name"], "name_tr": p["name_tr"],
                                 "kind": "power", "playable": False, "color": OFFMAP_COLOR})

    # ---- 11. sea crossings (TASARIM §6.16.3): the shortest water gap between two shores
    key_to_id = {f"{r.tag}:{r.name}": int(r.id) for r in allp.itertuples()}
    is_playable = dict(zip(allp["id"], allp["playable"]))
    edge = np.zeros(ids.shape, dtype=bool)
    edge[:, 1:] |= ids[:, 1:] != ids[:, :-1]
    edge[:, :-1] |= ids[:, 1:] != ids[:, :-1]
    edge[1:, :] |= ids[1:, :] != ids[:-1, :]
    edge[:-1, :] |= ids[1:, :] != ids[:-1, :]

    def shore(pid: int) -> np.ndarray:
        y, x = np.nonzero(edge & (ids == pid))
        return np.stack([x, y], axis=1).astype(np.float64)

    crossings_out = []
    seen_crossings = set()
    for c in sc.get("crossing", []):
        a, b = c["between"]
        for k in (a, b):
            if k not in key_to_id or not is_playable[key_to_id[k]]:
                raise BuildError(f"crossing {c['name']}: '{k}' is not a playable province")
        ia, ib = sorted((key_to_id[a], key_to_id[b]))
        if ia == ib or (ia, ib) in seen_crossings:
            raise BuildError(f"crossing {c['name']}: {a} - {b} is written twice or joins a province to itself")
        if ib in neighbours.get(ia, ()):
            raise BuildError(f"crossing {c['name']}: {a} and {b} already touch by land")
        seen_crossings.add((ia, ib))
        sa, sb = shore(ia), shore(ib)
        best = (math.inf, None, None)
        for i in range(0, len(sa), 500):
            d2 = ((sa[i:i + 500, None, :] - sb[None, :, :]) ** 2).sum(axis=2)
            j = np.unravel_index(np.argmin(d2), d2.shape)
            if d2[j] < best[0]:
                best = (float(d2[j]), sa[i + j[0]], sb[j[1]])
        km = math.sqrt(best[0]) * px / 1000
        if km > m["max_crossing_km"]:
            raise BuildError(f"crossing {c['name']}: {km:.0f} km of water, over max_crossing_km")
        crossings_out.append({"a": ia, "b": ib, "name": c["name"], "km": round(km, 1),
                              "from": [float(v) for v in best[1]], "to": [float(v) for v in best[2]]})

    # ---- 12. write outputs
    OUT_GAME.mkdir(parents=True, exist_ok=True)
    OUT_DEBUG.mkdir(parents=True, exist_ok=True)

    for file, grid in (("provinces.idmap", ids), ("provinces_fine.idmap", fine)):
        raw = grid.astype("<u2").tobytes()
        with open(OUT_GAME / file, "wb") as f:
            f.write(b"PXID")
            f.write(struct.pack("<IIII", 1, grid.shape[1], grid.shape[0], len(raw)))
            f.write(zlib.compress(raw, 9))

    def clean(v):
        return None if v is None or (isinstance(v, float) and math.isnan(v)) else v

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
            "neighbors": sorted(neighbours.get(int(r.id), set())),
        })

    meta = {
        "scenario": "2027-01-01",
        "width": width, "height": height,
        "projection": m["projection"],
        "transform": [transform.a, transform.b, transform.c, transform.d, transform.e, transform.f],
        "source": "Natural Earth 10m (public domain), with Pax Mind scenario edits",
        "attribution": attribution,
        "power_centers": power_centers,
    }
    (OUT_GAME / "provinces.json").write_text(
        json.dumps({"meta": meta, "provinces": provinces_out, "crossings": crossings_out}, ensure_ascii=False, indent=1), encoding="utf-8")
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
    print("per country:", per)
    print("sea crossings:", [(c["name"], c["km"]) for c in crossings_out])
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    try:
        sys.exit(main())
    except BuildError as e:
        print(f"BUILD ERROR: {e}", file=sys.stderr)
        sys.exit(1)
