"""Relief, sea floor, rivers, lakes and cities under the province map (public domain Natural Earth data).

Usage: .venv/Scripts/python.exe terrain.py   (after build.py, whose grid it reads; a minute or two)
       .venv/Scripts/python.exe terrain.py --cities   writes only the cities

Writes to game/assets/map/:
  terrain.dat   a PNG on the grid of the id map, one quantity per channel:
                R relief of land and sea floor, 128 = flat, brighter = slope facing the light
                G on land: lakes, distance to the shore: 128 + 24 per pixel, above 128 = water
                  at sea: depth, 0 = shore, 100 = 4000 m and deeper
                B rivers, distance to the nearest: 16 per pixel, 255 = none near
                A on land: size of that river, 255 = the Nile, 60 = a stream
                  at sea and on the shore: the shadow of the land, 77 = none, 255 = full
  cities.json   towns with their Turkish names
Distances instead of drawn lines, so the shader keeps shores and rivers sharp at any zoom.
"""
import json
import sys
import tomllib
import zlib
from pathlib import Path

import geopandas as gpd
import numpy as np
import rasterio
from PIL import Image
from rasterio import features
from rasterio.transform import Affine
from rasterio.warp import Resampling, reproject
from shapely import STRtree, points

import world

HERE = Path(__file__).parent
RAW = HERE / "data" / "raw"
OUT = HERE.parents[1] / "game" / "assets" / "map"

# The dam was destroyed in June 2023; in 2027 there is no lake.
GONE_LAKES = {"Kakhovka Reservoir"}
# Each country sees the capital it recognises (docs/TARTISMALI_BOLGELER.md); the map itself takes no side.
DISPUTED_CAPITALS = {"Jerusalem"}
# where the Turkish names in the source are wrong or spelled as nobody spells them
NAMES = {"Elâzığ": "Elazığ", "Hakkâri": "Hakkari", "San'a": "Sana", "N'Djamena": "Encemine"}
# how dark each depth in metres is drawn, 0-100; the shelf edge is what the eye looks for
DEPTHS = {200: 30, 1000: 52, 2000: 70, 3000: 86, 4000: 100}
RIVER_REACH = 8    # pixels around a river that know its distance
SHORE_REACH = 4


def load(layer: str) -> gpd.GeoDataFrame:
    return gpd.read_file(RAW / layer / f"{layer}.shp")


def placed(proj: "world.Miller", frame: gpd.GeoDataFrame) -> gpd.GeoDataFrame:
    """The layer on the plane of the map."""
    frame = frame.set_geometry(gpd.GeoSeries(proj.project(frame.geometry), index=frame.index))
    return frame[~frame.geometry.is_empty]


def near(geoms, reach: float, shape, transform, px: float):
    """Pixels within reach of the shapes: rows, columns, distance in pixels, index of the nearest shape."""
    mask = features.rasterize([(g.buffer(reach * px), 1) for g in geoms], out_shape=shape, transform=transform, fill=0, dtype="uint8")
    rows, cols = np.nonzero(mask)
    pts = points(transform.c + (cols + 0.5) * px, transform.f - (rows + 0.5) * px)
    (src, idx), dist = STRtree(geoms).query_nearest(pts, return_distance=True, all_matches=False)
    order = np.argsort(src)
    return rows, cols, dist[order] / px, idx[order]


def blur(a: np.ndarray, radius: float) -> np.ndarray:
    """Gaussian blur of an array, done small when the radius is large: nothing fine survives it anyway."""
    k = max(1, int(radius / 4))
    im = Image.fromarray(a.astype(np.float32))
    small = im.resize((im.width // k, im.height // k), Image.Resampling.BOX)
    kernel = np.exp(-0.5 * (np.arange(-int(3 * radius / k) - 1, int(3 * radius / k) + 2) / (radius / k)) ** 2)
    kernel /= kernel.sum()
    pad, x = len(kernel) // 2, np.asarray(small)
    for axis in (0, 1):
        x = np.moveaxis(x, axis, 0)
        x = np.pad(x, ((pad, pad), (0, 0)), mode="edge")
        x = sum(w * x[i:i + len(x) - 2 * pad] for i, w in enumerate(kernel))
        x = np.moveaxis(x, 0, axis)
    return np.asarray(Image.fromarray(x.astype(np.float32)).resize(im.size, Image.Resampling.BICUBIC))


def sea_floor(proj, transform, shape, sea: np.ndarray):
    """Shading (128 = flat) and depth (0-100) of the sea floor."""
    light = np.zeros(shape, dtype=np.float32)
    with rasterio.open(RAW / "OB_LR" / "OB_LR.tif") as src:
        for band in (1, 2, 3):  # the three together have finer steps than one
            one = np.zeros(shape, dtype=np.float32)
            reproject(rasterio.band(src, band), one, dst_transform=transform, dst_crs=proj.crs, resampling=Resampling.cubic)
            light += one
    # the source mixes the shading with a slow blue tint for depth: take the slow part away
    weight = sea.astype(np.float32)
    slope = light - blur(light * weight, 40) / np.maximum(blur(weight, 40), 1e-3)
    slope = np.where(sea, blur(slope, 0.8), 0)
    reach = np.percentile(np.abs(slope[sea]), 99.3)

    depth = np.zeros(shape, dtype=np.float32)
    for metres, dark in DEPTHS.items():
        layer = next((RAW / "ne_10m_bathymetry_all").glob(f"*_{metres}.shp"))
        zone = placed(proj, gpd.read_file(layer))
        if len(zone):
            depth[features.rasterize([(g, 1) for g in zone.geometry], out_shape=shape, transform=transform, dtype="uint8") > 0] = dark
    # steps into slopes, without the land pulling the shores up
    depth = blur(depth * weight, 16) / np.maximum(blur(weight, 16), 1e-3)
    print(f"sea floor: {sea.mean():.0%} of the map, shading reach {reach:.1f}")
    return np.clip(128 + slope / reach * 110, 0, 255), np.clip(depth, 0, 100)


def write_terrain(proj, transform, px: float, shape) -> None:
    out = np.zeros((*shape, 4), dtype=np.uint8)

    # relief
    relief = np.zeros(shape, dtype=np.float32)
    with rasterio.open(RAW / "SR_HR" / "SR_HR.tif") as src:
        reproject(rasterio.band(src, 1), relief, dst_transform=transform, dst_crs=proj.crs, resampling=Resampling.cubic)
    flat = float(np.bincount(relief.astype(np.uint8).ravel()).argmax())
    print(f"relief: flat ground {flat:.0f}, 1% {np.percentile(relief, 1):.0f}, 99% {np.percentile(relief, 99):.0f}")
    down, up = 128 / max(1.0, flat - np.percentile(relief, 0.1)), 127 / max(1.0, 255 - flat)
    r = np.where(relief < flat, 128 + (relief - flat) * down, 128 + (relief - flat) * up)
    out[..., 0] = np.clip(np.round(r / 2) * 2, 0, 255)

    # lakes
    lakes = load("ne_10m_lakes")
    lakes = placed(proj, lakes[~lakes["name"].isin(GONE_LAKES)])
    shores = list(lakes.geometry.boundary)
    inside = features.rasterize([(g, 1) for g in lakes.geometry], out_shape=shape, transform=transform, fill=0, dtype="uint8").astype(bool)
    g = np.where(inside, 255, 0).astype(np.float32)
    rows, cols, dist, _ = near(shores, SHORE_REACH, shape, transform, px)
    g[rows, cols] = 128 + 24 * np.where(inside[rows, cols], dist, -dist)
    ids = np.frombuffer(zlib.decompress((OUT / "provinces.idmap").read_bytes()[20:]), dtype="<u2").reshape(shape)
    sea = ids == 0
    slope, depth = sea_floor(proj, transform, shape, sea)
    out[..., 0] = np.where(sea, np.round(slope / 2) * 2, out[..., 0])
    out[..., 1] = np.where(sea, depth, np.clip(g, 0, 255))

    # rivers; a line through a lake only joins its ends
    rivers = load("ne_10m_rivers_lake_centerlines")
    rivers = placed(proj, rivers[~rivers["featurecla"].isin(["Lake Centerline"]) & rivers.geometry.notna()])
    rows, cols, dist, idx = near(list(rivers.geometry), RIVER_REACH, shape, transform, px)
    size = np.clip(255 - 24 * (rivers["scalerank"].to_numpy() - 1), 60, 255)
    out[..., 2] = 255
    out[rows, cols, 2] = np.clip(16 * dist, 0, 255)
    out[rows, cols, 3] = size[idx]

    # the land stands above the water: its soft shadow, away from the light in the northwest
    land = (~sea).astype(np.float32)
    shadow = np.clip(1.25 * sum(np.roll(blur(land, 0.7 + 0.35 * k), (k, k), (0, 1)) for k in (1, 2, 3)) / 3, 0, 1)
    shore = sea | ((blur(sea.astype(np.float32), 1.5) > 0.02) & (out[..., 2] == 255))
    out[..., 3] = np.where(shore, 77 + 178 * shadow, out[..., 3])
    Image.fromarray(out, "RGBA").save(OUT / "terrain.dat", format="PNG", optimize=True)
    print(f"{len(lakes)} lakes, {len(rivers)} rivers, terrain {(OUT / 'terrain.dat').stat().st_size / 1e6:.1f} MB")


def write_cities(proj, transform, px: float, shape) -> None:
    places = load("ne_10m_populated_places")
    at = placed(proj, places).geometry
    cities = []
    for p, q in zip(places.itertuples(), at):
        x, y = (q.x - transform.c) / px, (transform.f - q.y) / px
        if not (0 <= x < shape[1] and 0 <= y < shape[0]) or p.FEATURECLA in ("Scientific station", "Meteorological Station"):
            continue
        name = (p.NAME_TR or p.NAME).replace("ș", "ş").replace("ț", "ţ")
        name = NAMES.get(name, name)
        cities.append({"name": name, "x": round(x, 1), "y": round(y, 1), "pop": int(max(p.POP_MAX, 0)),
                       "capital": p.FEATURECLA == "Admin-0 capital" and p.NAME not in DISPUTED_CAPITALS})
    cities.sort(key=lambda c: (not c["capital"], -c["pop"], c["name"]))
    # the source lists some towns twice, a few pixels apart
    seen: dict[str, tuple[float, float]] = {}
    once = []
    for c in cities:
        before = seen.get(c["name"])
        if before and abs(before[0] - c["x"]) + abs(before[1] - c["y"]) < 25:
            continue
        seen[c["name"]] = (c["x"], c["y"])
        once.append(c)
    cities = once
    (OUT / "cities.json").write_text("[\n" + ",\n".join(json.dumps(c, ensure_ascii=False) for c in cities) + "\n]\n", encoding="utf-8")
    print(f"{len(cities)} cities; capitals:", [c["name"] for c in cities if c["capital"]])


def main() -> int:
    meta = json.loads((OUT / "provinces.json").read_text(encoding="utf-8"))["meta"]
    transform = Affine(*meta["transform"])
    proj = world.Miller(tomllib.loads((HERE / "scenario_2027.toml").read_text(encoding="utf-8"))["map"]["lon_0"])
    grid = (proj, transform, transform.a, (meta["height"], meta["width"]))
    write_cities(*grid)
    if "--cities" not in sys.argv:
        write_terrain(*grid)
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
