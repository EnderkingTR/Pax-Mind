"""The rest of the world for build.py: countries nobody wrote by hand, their provinces, and the projection.

Countries come from Natural Earth admin-0 and provinces from admin-1. Admin-1 is far too fine in some
countries (Britain has 232 units) and far too coarse in others (Yakutia is as big as India), so small
units are merged with the neighbour they share the longest border with, and very large ones are cut
between their real towns. The numbers are in scenario_2027.toml, [world].
"""
from __future__ import annotations

import math

import geopandas as gpd
import numpy as np
import shapely
from shapely.geometry import Point, box
from shapely.ops import unary_union

R = 6371007.0


class Miller:
    """Miller cylindrical, cut in the Bering Strait so that no country is torn in two."""

    def __init__(self, lon0: float):
        self.lon0 = lon0
        self.cut = lon0 - 180.0
        self.crs = f"+proj=mill +lon_0={lon0} +R={R} +units=m +no_defs"

    def xy(self, lon, lat):
        lon, lat = np.asarray(lon, float), np.asarray(lat, float)
        return (R * np.radians(lon - self.lon0),
                R * 1.25 * np.log(np.tan(np.pi / 4 + 0.4 * np.radians(lat))))

    def lonlat(self, x, y):
        x, y = np.asarray(x, float), np.asarray(y, float)
        lon = np.degrees(x / R) + self.lon0
        lat = np.degrees(2.5 * (np.arctan(np.exp(0.8 * y / R)) - np.pi / 4))
        return np.where(lon > 180, lon - 360, lon), lat

    def shift(self, g):
        """Moves what lies west of the cut to the east end of the map."""
        if g.is_empty or g.bounds[0] >= self.cut:
            return g
        west = g.intersection(box(-180.5, -90, self.cut, 90))
        rest = g.intersection(box(self.cut, -90, 180.5, 90))
        return unary_union([rest, shapely.transform(west, lambda c: c + [360.0, 0.0])])

    def project(self, geoms):
        return [shapely.transform(self.shift(shapely.make_valid(g)), lambda c: np.stack(self.xy(c[:, 0], c[:, 1]), axis=1)) for g in geoms]


def back(geom, crs: str, to) -> "shapely.Geometry":
    """From a local plane to longitude and latitude, cut at the 180th meridian as the source data are."""
    g = gpd.GeoSeries([geom], crs=crs).to_crs(to).iloc[0]
    if g.bounds[2] - g.bounds[0] < 180:
        return shapely.make_valid(g)
    g = shapely.make_valid(shapely.transform(g, lambda c: np.stack([np.where(c[:, 0] < 0, c[:, 0] + 360, c[:, 0]), c[:, 1]], 1)))
    west = shapely.transform(g.intersection(box(180, -90, 360, 90)), lambda c: c - [360.0, 0.0])
    return unary_union([g.intersection(box(0, -90, 180, 90)), west])


def km_between(lon1, lat1, lon2, lat2):
    a, b = np.radians(lat1), np.radians(lat2)
    h = np.sin((b - a) / 2) ** 2 + np.cos(a) * np.cos(b) * np.sin(np.radians(np.asarray(lon2) - lon1) / 2) ** 2
    return 2 * R / 1000 * np.arcsin(np.sqrt(np.minimum(1, h)))


def clean(v) -> str | None:
    return v if isinstance(v, str) and v.strip() else None


def countries(a0: gpd.GeoDataFrame, sc: dict) -> tuple[list[dict], dict[str, dict]]:
    """Countries Natural Earth knows and the scenario does not write out; and the lands that belong to another state."""
    w = sc["world"]
    known = {ne for c in sc["countries"] for ne in c["ne"]} | {c["tag"] for c in sc["countries"]}
    owner = {}   # NE sovereign code -> the state itself
    for r in a0.itertuples():
        if r.TYPE in ("Country", "Sovereignty") and r.ADM0_A3 in w["states"]:
            owner[r.SOV_A3] = r.ADM0_A3
    out, deps = [], {}
    names = w["names_tr"]
    for r in a0.itertuples():
        t = r.ADM0_A3
        if t in known or t in w["drop"] or t in w["context"] or t in w["join"]:
            continue
        state = t in w["states"] or (r.TYPE in ("Sovereign country", "Sovereignty") and r.SOV_A3 == t)
        if state:
            if r.POP_EST < w["min_population"]:
                raise ValueError(f"{t} {r.NAME}: too small to play; list it in [world] context, drop or join")
            out.append({"tag": t, "name": w["names"].get(t, r.NAME_EN if clean(r.NAME_EN) else r.NAME),
                        "name_tr": names.get(t, r.NAME_TR), "ne": [t], "merge": "auto",
                        "kind": "defacto" if t in w["defacto"] else "state"})
        elif r.SOV_A3 in owner:
            deps[t] = {"owner": owner[r.SOV_A3], "name": r.NAME if t not in w["names"] else w["names"][t], "name_tr": names.get(t, r.NAME_TR)}
        else:
            raise ValueError(f"{t} {r.NAME} ({r.TYPE}, {r.SOV_A3}): neither a state nor anyone's; decide in [world]")
    return out, deps


def merge_units(rows: gpd.GeoDataFrame, tag: str, places: gpd.GeoDataFrame, cfg: dict) -> dict:
    """Group name and Turkish name for every unit (row index) of one country: small units join a neighbour."""
    mine = rows[rows["tag"] == tag]
    idx = list(mine.index)
    if tag in cfg["by_region"]:
        keys = [mine.at[i, "region"] or mine.at[i, "ne_name"] for i in idx]
    else:
        keys = idx
    geo = mine.geometry.to_crs(6933).make_valid().buffer(0)
    towns = places[places["ADM0_A3"].isin(set(mine["ne_code"]))]
    town_xy = towns.to_crs(6933)
    groups: dict = {}
    for i, k in zip(idx, keys):
        groups.setdefault(k, []).append(i)
    parts = {k: {"units": u, "geom": unary_union([geo[i] for i in u])} for k, u in groups.items()}
    for p in parts.values():
        p["area"] = p["geom"].area / 1e6
        p["pop"] = 0
    # towns say how many people live where, well enough to choose what to merge and what to call it
    unit_pop = {i: 0 for i in idx}
    unit_top = {i: 0 for i in idx}
    tree = shapely.STRtree([geo[i] for i in idx])
    for pt, pop in zip(town_xy.geometry, towns["POP_MAX"]):
        j = idx[int(tree.nearest(pt))]
        unit_pop[j] += max(int(pop), 0)
        unit_top[j] = max(unit_top[j], int(pop))
    for p in parts.values():
        p["pop"] = sum(unit_pop[i] for i in p["units"])
    area = sum(p["area"] for p in parts.values())
    people = sum(p["pop"] for p in parts.values())
    cap = max(cfg["min_provinces"], round(cfg["per_area"] * math.sqrt(area / 1000) + cfg["per_people"] * math.sqrt(people / 1e6)))
    cap = cfg["caps"].get(tag, cap)

    def size(p):  # its share of the land and of the people
        return p["area"] / area + p["pop"] / max(people, 1)

    # what lies across the open sea stays apart, however small; the rest joins somebody
    apart = set()
    while len(parts) - len(apart) > cap:
        k = min((k for k in parts if k not in apart), key=lambda k: (size(parts[k]), str(k)))
        a = parts[k]
        near = a["geom"].buffer(2000)
        best, best_key = None, None
        for o, b in parts.items():
            if o == k or not near.intersects(b["geom"]):
                continue
            shared = near.intersection(b["geom"]).area / 4000
            score = shared / (0.3 + size(b) * cap)   # rather a small neighbour than one that is large already
            if best is None or score > best_key:
                best, best_key = o, score
        if best is None:
            o = min((o for o in parts if o != k), key=lambda o: a["geom"].distance(parts[o]["geom"]))
            if a["geom"].distance(parts[o]["geom"]) > cfg["island_km"] * 1000:
                apart.add(k)
                continue
            best = o
        b = parts[best]
        b["units"] += a["units"]
        b["geom"] = unary_union([b["geom"], a["geom"]])
        b["area"] += a["area"]
        b["pop"] += a["pop"]
        del parts[k]

    out, taken = {}, set()
    for k, p in parts.items():
        lead = max(p["units"], key=lambda i: (unit_top[i], unit_pop[i], geo[i].area))
        name, tr = mine.at[lead, "ne_name"], mine.at[lead, "ne_name_tr"]
        if tag in cfg["by_region"] and isinstance(k, str) and len(p["units"]) >= len(groups.get(k, [])) > 0:
            name, tr = k, None
        base, n = name, 2
        while name in taken:
            name, n = f"{base} {n}", n + 1
        taken.add(name)
        for i in p["units"]:
            out[i] = (name, tr)
    return out


def split_seeds(geom, area: float, name: str, towns: gpd.GeoDataFrame, cfg: dict):
    """Towns to cut a very large province between: its largest, then ever the one farthest from those chosen."""
    inside = towns[towns.within(geom)]
    n = min(round(area / cfg["split_target_km2"]), len(inside))
    if n < 2:
        return None
    pts = [(r.NAME, clean(r.NAME_TR), r.geometry.x, r.geometry.y, r.POP_MAX) for r in inside.itertuples()]
    pts.sort(key=lambda p: (-p[4], p[0]))
    chosen = [pts[0]]
    rest = pts[1:]
    while len(chosen) < n and rest:
        d = [min(km_between(c[2], c[3], p[2], p[3]) for c in chosen) for p in rest]
        k = max(range(len(rest)), key=lambda i: (d[i], rest[i][0]))
        if d[k] < cfg["split_min_km"]:
            break
        chosen.append(rest.pop(k))
    if len(chosen) < 2:
        return None
    seeds, seen = [], set()
    for i, c in enumerate(chosen):
        label = name if i == 0 else c[0]
        while label in seen:
            label += " 2"
        seen.add(label)
        seeds.append((label, None if i == 0 else c[1], Point(c[2], c[3])))
    return seeds


def local_crs(geom) -> str:
    c = geom.representative_point()
    return f"+proj=laea +lat_0={c.y:.2f} +lon_0={c.x:.2f} +R={R} +units=m +no_defs"
