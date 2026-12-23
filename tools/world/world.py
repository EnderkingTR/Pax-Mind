"""Reads the drafts for countries not written by hand (countries_2027.txt) and says how to fill what a pipeline needs."""
from __future__ import annotations

import math
import re
import tomllib
from pathlib import Path

HERE = Path(__file__).resolve().parent
FIELDS = ("region", "system", "regime", "ideology", "names", "next", "term", "decides", "seats", "revenue", "spending", "debt")
SYSTEMS = ("par", "pres", "mon", "party", "junta")


def drafts() -> dict[str, dict]:
    out = {}
    for n, line in enumerate((HERE / "countries_2027.txt").read_text(encoding="utf-8").splitlines(), 1):
        if not line.strip() or line.startswith("#"):
            continue
        f = line.split()
        if len(f) != 17 or f[2] not in SYSTEMS or f[0] in out:
            raise ValueError(f"countries_2027.txt line {n}: needs 17 fields, a known system and a new tag ({len(f)} fields): {line}")
        term, _, no = f[12].partition(",")
        out[f[0]] = {"region": f[1], "system": f[2], "regime": [float(x) for x in f[3:7]], "ideology": [float(x) for x in f[7:10]],
                     "names": f[10], "next": None if f[11] == "-" else f[11], "term": int(term), "decides": no != "0",
                     "seats": int(f[13]), "revenue": float(f[14]), "spending": float(f[15]), "debt": float(f[16])}
    return out


def regions() -> dict[str, list[str]]:
    out: dict[str, list[str]] = {}
    for tag, d in drafts().items():
        out.setdefault(d["region"], []).append(tag)
    return out


def logit_line(xs: list[float], ys: list[float]):
    """A straight line through (x, logit y), for shares that follow income; returns a function of x."""
    n = len(xs)
    ls = [math.log(min(max(y, 0.005), 0.995) / (1 - min(max(y, 0.005), 0.995))) for y in ys]
    mx, my = sum(xs) / n, sum(ls) / n
    b = sum((x - mx) * (l - my) for x, l in zip(xs, ls)) / sum((x - mx) ** 2 for x in xs)
    return lambda x: 1 / (1 + math.exp(-(my + b * (x - mx))))


# ---- politics --------------------------------------------------------------------------------

TITLES = {  # by system, then what differs
    "par": ("Prime Minister", "Başbakan"), "pres": ("President", "Devlet Başkanı"), "mon": ("King", "Kral"),
    "party": ("General Secretary", "Genel Sekreter"), "junta": ("Head of State", "Devlet Başkanı"),
    "DEU": ("Chancellor", "Şansölye"), "AUT": ("Chancellor", "Şansölye"), "CHE": ("President of the Confederation", "Konfederasyon Başkanı"),
    "BRN": ("Sultan", "Sultan"), "PRK": ("Supreme Leader", "Yüce Lider"), "CUB": ("First Secretary", "Birinci Sekreter"),
    "ERI": ("President", "Devlet Başkanı"), "SAH": ("President", "Devlet Başkanı"), "AFG": ("Supreme Leader", "Emir"),
    "LBE": ("Commander-in-Chief", "Başkomutan"), "RSF": ("Commander", "Komutan"), "MMR": ("President", "Devlet Başkanı"),
    "ABH": ("President", "Başkan"), "OST": ("President", "Başkan"), "SOL": ("President", "Başkan"),
}
# [power, loyalty] of each elite by system; regime freedom then moves some weight from the guns to the ballot
ELITES = {
    "par": {"army": (0.2, 0.8), "security": (0.25, 0.8), "business": (0.5, 0.62), "clergy": (0.12, 0.6), "party": (0.6, 0.72), "unions": (0.25, 0.42)},
    "pres": {"army": (0.3, 0.75), "security": (0.35, 0.75), "business": (0.5, 0.6), "clergy": (0.15, 0.6), "party": (0.6, 0.72), "unions": (0.18, 0.42)},
    "mon": {"army": (0.5, 0.88), "security": (0.7, 0.88), "business": (0.45, 0.78), "clergy": (0.25, 0.78), "tribes": (0.45, 0.82)},
    "party": {"army": (0.55, 0.85), "security": (0.7, 0.87), "business": (0.3, 0.65), "party": (0.95, 0.87), "unions": (0.05, 0.6)},
    "junta": {"army": (0.92, 0.72), "security": (0.6, 0.7), "business": (0.3, 0.5), "clergy": (0.25, 0.6), "party": (0.15, 0.55), "tribes": (0.35, 0.55)},
}
TRIBAL = ("west_africa", "central_africa", "east_africa", "southern_africa", "oceania", "north_africa", "south_asia")
MAJORITARIAN = set("""GBR FRA CAN USA IND BGD PAK MYS SGP AUS JAM BHS TTO BRB GRD LCA VCT ATG BLZ NGA GHA GMB SLE LBR KEN UGA TZA ZMB MWI
    ZWE BWA SWZ ETH MNG UZB TKM BLR PNG SLB WSM TON KIR FSM CIV GAB COG TCD CMR CAF MLI MRT PRK CUB CHN VNM LAO MDV BTN IRN MUS COM DJI
    AZE SDS SYC VUT PHL SOM""".split())
MIXED = set("JPN KOR TWN HUN LTU ITA MEX RUS KGZ TJK THA NPL SEN VEN BOL ABH GRC MDG LSO NER GIN RWA KAZ".split())


def politics(tag: str, d: dict) -> dict:
    """A country section as politics_2027.toml would have it."""
    e, p, c, w = d["regime"]
    system = d["system"]
    elites = {k: list(v) for k, v in ELITES[system].items()}
    if d["region"] in TRIBAL and "tribes" not in elites:
        elites["tribes"] = [0.35, 0.6]
    if system in ("par", "pres"):
        for k in ("army", "security"):
            elites[k][0] = round(min(0.85, elites[k][0] + 0.45 * (0.8 - e if e < 0.8 else (0.8 - e) / 2)), 2)
            elites[k][1] = round(elites[k][1] - (0.08 if d["region"] in ("west_africa", "central_africa", "east_africa") else 0), 2)
        if e < 0.3:
            elites["party"] = [0.7, 0.8]
    name, name_tr = TITLES.get(tag, TITLES[system])
    young = system == "junta"
    return {
        "source": "draft from tools/world/countries_2027.txt; elites by rule", "title": {"name": name, "name_tr": name_tr},
        "monarch": system == "mon", "regime": {"elections": e, "press": p, "courts": c, "coalition": w}, "elites": elites,
        "leader": {"ideology": d["ideology"], "age": [38, 62] if young else [45, 82] if e < 0.3 else [44, 70]}, "names": d["names"],
        "female": 0.0 if system in ("junta", "mon") or tag in ("AFG", "PRK", "CHN") else 0.3 if e >= 0.85 else 0.15 if e >= 0.5 else 0.05,
    }


def institutions(tag: str, d: dict, chambers: dict) -> dict:
    """A section as institutions_2027.toml would have it."""
    e, _, _, _ = d["regime"]
    name, name_tr = chambers.get(tag, ("National Assembly", "Ulusal Meclis"))
    role = {"par": "full", "pres": "full", "mon": "advisory", "party": "advisory", "junta": "none"}[d["system"]]
    out = {"legislature": {"name": name, "name_tr": name_tr, "seats": max(10, min(1000, d["seats"])), "role": role,
                           "system": "majoritarian" if tag in MAJORITARIAN else "mixed" if tag in MIXED else "pr",
                           "threshold": 0.0 if tag in MAJORITARIAN else 0.04, "debate": 30 if e < 0.3 else 45}}
    if d["system"] == "pres":
        out["veto"] = {"override": 0.67}
    return out


def chambers() -> dict[str, tuple[str, str]]:
    out = {}
    for line in (HERE / "chambers_2027.txt").read_text(encoding="utf-8").splitlines():
        if line.strip() and not line.startswith("#"):
            en, tr = line[4:].split("|")
            out[line[:3]] = (en.strip(), tr.strip())
    return out


def name_sets() -> dict:
    return tomllib.loads((HERE / "names_2027.toml").read_text(encoding="utf-8"))


def policy_starts(ds: dict[str, dict]) -> dict[str, dict[str, int]]:
    """policy -> {tag: level} for the drafted countries (policies_2027.txt)."""
    areas = regions()
    out: dict[str, dict[str, int]] = {}
    for line in (HERE / "policies_2027.txt").read_text(encoding="utf-8").splitlines():
        if not line.strip() or line.startswith("#"):
            continue
        head, _, who = line.partition(":")
        key, level = head.split()
        tags: set[str] = set()
        less: set[str] = set()
        for w in who.split():
            m = re.fullmatch(r"(elections|press|courts)([<>])([\d.]+)", w)
            if m:
                i, x = ("elections", "press", "courts").index(m[1]), float(m[3])
                tags |= {t for t, d in ds.items() if (d["regime"][i] < x if m[2] == "<" else d["regime"][i] > x)}
            elif w[0] == "@":
                tags |= set(areas[w[1:]])
            elif w[0] == "-":
                less.add(w[1:])
            else:
                tags.add(w)
        for t in (tags - less) & set(ds):  # countries written by hand have their own start_in
            out.setdefault(key, {})[t] = int(level)
    return out


# ---- diplomacy -------------------------------------------------------------------------------

def diplomacy() -> dict:
    """relations {(from, to): (opinion, trust)}, treaties {(kind, a, b)}, aid, sanctions, public (diplomacy_2027.txt)."""
    rel: dict[tuple[str, str], tuple[float, float]] = {}
    treaties: dict[tuple, None] = {}
    aid, sanctions, public = [], [], []
    for n, line in enumerate((HERE / "diplomacy_2027.txt").read_text(encoding="utf-8").splitlines(), 1):
        if not line.strip() or line.startswith("#"):
            continue
        head, _, rest = line.partition(":")
        h, who = head.split(), rest.split()
        pairs = [(a, b) for i, a in enumerate(who) for b in who[i + 1:]]
        match h:
            case ["near", o, t]:
                for a, b in pairs:
                    rel[a, b] = rel[b, a] = (float(o), float(t))
            case ["rel", one, o, t] if ">" in one:
                rel[tuple(one.split(">"))] = (float(o), float(t))
            case ["rel", a, b, o, t]:
                # a second line for the same two countries the other way round gives only that side's view
                rel[a, b] = (float(o), float(t))
                if (b, a, "said") not in treaties:
                    rel[b, a] = (float(o), float(t))
                treaties[a, b, "said"] = None
            case ["rels", a, o, t]:
                for b in who:
                    rel[a, b] = rel[b, a] = (float(o), float(t))
            case ["pact", kind]:
                for a, b in pairs:
                    treaties[kind, *sorted((a, b))] = None
            case ["security" | "trade" as kind, a]:
                for b in who:
                    treaties[kind, *sorted((a, b))] = None
            case ["aid", a, amount]:
                aid += [(a, b, float(amount)) for b in who]
            case ["sanction", a]:
                sanctions += [(a, b) for b in who]
            case ["public", a]:
                public += [(a, x.split("=")[0], float(x.split("=")[1])) for x in who]
            case _:
                raise ValueError(f"diplomacy_2027.txt line {n}: {line}")
    return {"relations": rel, "treaties": [t for t in treaties if t[2] != "said"], "aid": aid, "sanctions": sanctions, "public": public}
