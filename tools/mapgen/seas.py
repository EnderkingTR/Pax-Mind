"""Cuts the sea into zones that units cross one at a time (TASARIM §6.16.6).

Every named sea of Natural Earth is divided into zones of roughly equal size: small near the shores,
where it matters which one a fleet stands in, and large out on the ocean. Seas under the ice carry no ships.
"""
from __future__ import annotations

import math

import geopandas as gpd
import numpy as np
from rasterio import features
from scipy import ndimage

from world import R, Miller, km_between

DIRECTIONS = ["doğu", "kuzeydoğu", "kuzey", "kuzeybatı", "batı", "güneybatı", "güney", "güneydoğu"]


def build(ids: np.ndarray, transform, px: float, proj: Miller, polys: gpd.GeoDataFrame, cfg: dict, land_max: int, lonely: set[int]):
    """Returns the zone grid (0 = land or ice, on the grid of ids shrunk by cfg.step) and the zones."""
    step = cfg["step"]
    h, w = ids.shape[0] // step, ids.shape[1] // step
    water = (ids[:h * step, :w * step] == 0).reshape(h, step, w, step).any(axis=(1, 3))  # a strait one pixel wide stays open
    tr = type(transform)(px * step, 0, transform.c, 0, -px * step, transform.f)
    lat = proj.lonlat(np.zeros(h), transform.f - (np.arange(h) + 0.5) * px * step)[1]
    km_px = px * step / 1000 * np.cos(np.radians(lat))      # width of a pixel; its height is about the same
    dy = np.abs(np.gradient(transform.f - (np.arange(h) + 0.5) * px * step))
    km_y = R / 1000 * np.radians(np.abs(np.gradient(lat)))
    area = (km_px * km_y)[:, None] * np.ones(w)[None, :]

    # ---- 1. which named sea each pixel belongs to; the smaller sea wins where they overlap
    polys = polys[polys["name"].notna() & ~polys["featurecla"].isin(["river", "lagoon", "generic", "reef"])
                  & ~polys["name"].isin(cfg["skip"])].copy()
    polys["km2"] = polys.to_crs(6933).area / 1e6
    keep = (polys["km2"] >= cfg["min_named_km2"]) | polys["name"].isin(cfg["keep"])
    polys = polys[keep].sort_values(["km2", "name"], ascending=[False, True]).reset_index(drop=True)
    geoms = proj.project(polys.geometry)
    sea = features.rasterize([(g, i + 1) for i, g in enumerate(geoms) if not g.is_empty], out_shape=(h, w), transform=tr, fill=0, dtype="int32")
    near = ndimage.distance_transform_edt(sea == 0, return_distances=False, return_indices=True)
    sea = np.where(water, sea[near[0], near[1]], 0)
    ice = {i + 1 for i, n in enumerate(polys["name"]) if n in cfg["ice"]}
    sea[np.isin(sea, list(ice))] = 0

    # waters too small to sail
    lab, n = ndimage.label(sea > 0, structure=np.ones((3, 3)))
    if (lab[:, 0] > 0).any():  # the map's two ends meet
        for y in range(h):
            a, b = lab[y, 0], lab[y, -1]
            if a and b and a != b:
                lab[lab == max(a, b)] = min(a, b)
    size = ndimage.sum(area, lab, index=np.arange(n + 1))
    named = {i + 1 for i, name in enumerate(polys["name"]) if name in cfg["keep"]}
    safe = np.unique(lab[np.isin(sea, list(named))])
    small = (size < cfg["min_water_km2"])
    small[safe] = False
    sea[small[lab]] = 0

    # ---- 2. seeds: k-means on the sphere, denser near land
    shore = ndimage.distance_transform_edt(water) * km_px[:, None]
    lon, la = proj.lonlat(transform.c + (np.arange(w) + 0.5) * px * step, np.zeros(w))[0], lat
    clon, clat = np.radians(lon), np.radians(la)
    X = np.cos(clat)[:, None] * np.cos(clon)[None, :]
    Y = np.cos(clat)[:, None] * np.sin(clon)[None, :]
    Z = np.sin(clat)[:, None] * np.ones(w)[None, :]
    target = cfg["coast_km2"] + (cfg["ocean_km2"] - cfg["coast_km2"]) * np.clip((shore - cfg["coast_reach_km"]) / cfg["ocean_reach_km"], 0, 1)
    rng = np.random.default_rng(2027)
    zone = np.zeros((h, w), dtype=np.int32)
    zone_sea = [0]
    for s in range(1, len(polys) + 1):
        ys, xs = np.nonzero(sea == s)
        if len(ys) == 0:
            continue
        weight = (area[ys, xs] / target[ys, xs])
        k = max(1, round(weight.sum()))
        P = np.stack([X[ys, xs], Y[ys, xs], Z[ys, xs]], axis=1)
        if k == 1:
            own = np.zeros(len(ys), dtype=np.int32)
        else:
            pick = rng.choice(len(ys), size=min(len(ys), 400 * k, 60000), replace=False, p=weight / weight.sum())
            Q = P[pick]
            c = Q[rng.choice(len(Q), size=k, replace=False)]
            for _ in range(25):
                o = np.argmax(Q @ c.T, axis=1)
                c = np.stack([Q[o == j].mean(axis=0) if (o == j).any() else Q[rng.integers(len(Q))] for j in range(k)])
                c /= np.linalg.norm(c, axis=1, keepdims=True)
            own = np.concatenate([np.argmax(P[i:i + 200000] @ c.T, axis=1) for i in range(0, len(P), 200000)])
        base = len(zone_sea)
        zone[ys, xs] = base + own
        zone_sea += [s] * k

    # ---- 3. every zone in one piece: loose pieces go to the zone they touch most
    eight = np.ones((3, 3))
    for _ in range(4):
        moved = False
        boxes = ndimage.find_objects(zone)
        for z in range(1, len(zone_sea)):
            if z > len(boxes) or boxes[z - 1] is None:
                continue
            sy, sx = boxes[z - 1]
            win = (slice(max(0, sy.start - 1), sy.stop + 1), slice(max(0, sx.start - 1), sx.stop + 1))
            sub, land_area = zone[win], area[win]
            lab, n = ndimage.label(sub == z, structure=eight)
            if n < 2:
                continue
            sizes = np.bincount(lab.ravel(), minlength=n + 1)
            sizes[0] = 0
            main = int(np.argmax(sizes))
            for k in range(1, n + 1):
                if k == main:
                    continue
                piece = lab == k
                ring = ndimage.binary_dilation(piece, eight) & ~piece & (sub > 0)
                if ring.any():
                    sub[piece] = np.bincount(sub[ring]).argmax()
                    moved = True
                elif land_area[piece].sum() < cfg["min_water_km2"]:
                    sub[piece] = 0
                else:
                    zone_sea.append(zone_sea[z])
                    sub[piece] = len(zone_sea) - 1
        if not moved:
            break
    used = np.unique(zone[zone > 0])
    lut = np.zeros(len(zone_sea), dtype=np.int32)
    lut[used] = np.arange(1, len(used) + 1)
    zone = lut[zone]
    zone_sea = [0] + [zone_sea[u] for u in used]

    # ---- 4. who touches whom
    links: set[tuple[int, int]] = set()

    def touch(a, b):
        m = (a != b) & (a > 0) & (b > 0)
        for p in np.unique(np.sort(np.stack([a[m], b[m]], 1), axis=1), axis=0):
            links.add((int(p[0]), int(p[1])))

    touch(zone[:, :-1], zone[:, 1:])
    touch(zone[:-1], zone[1:])
    touch(zone[:-1, :-1], zone[1:, 1:])
    touch(zone[:-1, 1:], zone[1:, :-1])
    touch(zone[:, 0], zone[:, -1])

    def at(lonlat):
        x, y = proj.xy(*lonlat)
        c, r = int((x - transform.c) / (px * step)), int((transform.f - y) / (px * step))
        r0, c0, reach = max(0, r - 12), max(0, c - 12), 25
        win = zone[r0:r0 + reach, c0:c0 + reach]
        ry, rx = np.nonzero(win)
        if len(ry) == 0:
            raise ValueError(f"sea link: no zone near {lonlat}")
        i = np.argmin((ry + r0 - r) ** 2 + (rx + c0 - c) ** 2)
        return int(win[ry[i], rx[i]])

    canals = []
    for l in cfg["link"]:
        a, b = at(l["from"]), at(l["to"])
        if a == b:
            raise ValueError(f"sea link {l['name']}: both ends lie in the same zone")
        links.add((min(a, b), max(a, b)))
        canals.append({"a": min(a, b), "b": max(a, b), "name": l["name"]})

    # ---- 5. shores, on the full grid
    big = np.repeat(np.repeat(zone, step, 0), step, 1)
    land = ids[:h * step, :w * step]
    big = np.where(land == 0, big, 0)
    coast: dict[int, set[int]] = {}
    for a, b in ((land[:, :-1], big[:, 1:]), (land[:, 1:], big[:, :-1]), (land[:-1], big[1:]), (land[1:], big[:-1])):
        m = (a > 0) & (a <= land_max) & (b > 0)
        for p, z in np.unique(np.stack([a[m], b[m]], 1), axis=0):
            coast.setdefault(int(z), set()).add(int(p))

    # an island whose waters no zone reached (ice, a cut corner) lies on the nearest one
    for p in sorted(lonely - {p for ps in coast.values() for p in ps}):
        ys, xs = np.nonzero(land == p)
        for r in range(16, 1600, 16):
            win = big[max(0, ys.min() - r):ys.max() + r, max(0, xs.min() - r):xs.max() + r]
            near = np.bincount(win[win > 0].ravel())
            if len(near):
                coast.setdefault(int(near.argmax()), set()).add(p)
                break

    # ---- 6. names and middles
    zones = []
    seas: dict[int, list[int]] = {}
    for z in range(1, len(zone_sea)):
        seas.setdefault(zone_sea[z], []).append(z)
    info = {}
    boxes = ndimage.find_objects(zone.astype(np.int32))
    for z in range(1, len(zone_sea)):
        win = boxes[z - 1]
        here = zone[win] == z
        inner = ndimage.distance_transform_edt(np.pad(here, 1))[1:-1, 1:-1]
        cy, cx = np.unravel_index(np.argmax(inner), inner.shape)
        info[z] = {"y": int(cy) + win[0].start, "x": int(cx) + win[1].start, "km2": float(area[win][here].sum())}
    for s, members in seas.items():
        row = polys.iloc[s - 1]
        base = cfg["names_tr"].get(row["name"], row["name_tr"])
        if len(members) == 1:
            info[members[0]]["name"] = base
            continue
        if len(members) > cfg["max_directions"]:   # an ocean: compass words would say nothing, numbers from west to east
            order = sorted(members, key=lambda z: (info[z]["x"], info[z]["y"]))
            for n, z in enumerate(order, 1):
                info[z]["name"] = f"{base} {n}"
            continue
        mx = np.mean([info[z]["x"] for z in members])
        my = np.mean([info[z]["y"] for z in members])
        spread = np.mean([math.hypot(info[z]["x"] - mx, info[z]["y"] - my) for z in members])
        count: dict[str, int] = {}
        for z in sorted(members, key=lambda z: (info[z]["x"], info[z]["y"])):
            dx, dy_ = info[z]["x"] - mx, my - info[z]["y"]
            d = "orta" if math.hypot(dx, dy_) < 0.45 * spread else DIRECTIONS[round(math.atan2(dy_, dx) / (math.pi / 4)) % 8]
            count[d] = count.get(d, 0) + 1
            info[z]["name"] = f"{base}, {d}" + (f" {count[d]}" if count[d] > 1 else "")
    near_z: dict[int, set[int]] = {}
    for a, b in links:
        near_z.setdefault(a, set()).add(b)
        near_z.setdefault(b, set()).add(a)
    for z in range(1, len(zone_sea)):
        i = info[z]
        lo, la_ = proj.lonlat(transform.c + (i["x"] + 0.5) * px * step, transform.f - (i["y"] + 0.5) * px * step)
        zones.append({"id": z, "name": i["name"], "center": [(i["x"] + 0.5) * step, (i["y"] + 0.5) * step],
                      "lon": round(float(lo), 3), "lat": round(float(la_), 3), "area_km2": round(i["km2"]),
                      "neighbors": sorted(near_z.get(z, ())), "coast": sorted(coast.get(z, ()))})
    return zone.astype(np.uint16), zones, canals
