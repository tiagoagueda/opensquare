#!/usr/bin/env python3
"""Generates the base game's East Asia region pack (#969).

    python3 Tools/assets/region_east_asia.py [--list]

core.region-east-asia: buildings, street furniture, road signs, vehicles,
public services, region kits and names for East Asia (region id
"east-asia": China, Japan, Korea north and south, Taiwan, Mongolia, Hong
Kong and Macau), each model generic but drawn after the common types of the
region, no real building, firm, operator or brand.

  - homes from the suburban house and the hanok to the danchi, the
    Chinese walk-up, the Korean apartment slab and podium towers; shops,
    offices, mixed streets, works and farms, sized for the default
    ruleset's zones (towers at real height for its high-rise zones);
  - public services of the region's own (services/east-asia.lua): the
    police box, the shrine and the temple, schools, clinic, hospital,
    fire station and ward office;
  - Japan's and China's road signs, characters drawn as strokes
    (region_east_asia_signs.py);
  - trains, trams, buses (each for both sides of the road) and road
    vehicles (region_east_asia_vehicles.py);
  - region kits regions/<id>.toml for Japan, China, Korea, Taiwan,
    Mongolia and Hong Kong with Macau, and the name cultures they use.

Every asset carries regions = ["east-asia"], and those of one country or a
few a countries list. Writes Assets/StreamingAssets/Packages/
core.region-east-asia/ the same way as the other generators: true 1:1
metric scale, sizes measured from the model, the same bytes on every run.
Original work, MIT like the rest of the repository; see docs/ASSETS.md.
"""

import argparse
import os
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import Mesh, write_glb  # noqa: E402
from europe_starter import REPO, quote, write_metas  # noqa: E402
from europe_city import asset_toml  # noqa: E402
import region_east_asia_vehicles as ev  # noqa: E402
import region_east_asia_buildings as eb  # noqa: E402
import region_east_asia_signs as es  # noqa: E402

cv = ev.cv
PACK_ID = "core.region-east-asia"
VERSION = "1.0.0"
SCRIPT = "Tools/assets/region_east_asia.py"
REGION = ev.EA
PACKAGES_DIR = os.path.join(REPO, "Assets", "StreamingAssets", "Packages")

# The gating lane's contract (#962): the shared writers take regions and
# countries once it is merged; until then the lines are added here.
REGION_KEYS = True


def region_lines(countries):
    lines = [f"regions = [{quote(REGION)}]"] if REGION_KEYS else []
    if countries and REGION_KEYS:
        lines.append("countries = [" + ", ".join(quote(c) for c in countries) + "]")
    return lines


def top_level(text, lines):
    """Adds top-level keys before the first table of an asset.toml."""
    if not lines:
        return text
    head, sep, tail = text.partition("\n[")
    if not sep:
        return text.rstrip("\n") + "\n" + "\n".join(lines) + "\n"
    return head + "\n".join(lines) + "\n" + sep + tail

# =============================================================================
# Zones: will each growable grow?
# =============================================================================

# The high-rise zones of decisions.md item 5, with this lane's estimates of
# their rules (Hong Kong's plot ratios: 10 for homes, 15 for business), in
# the residential and commercial groups the towers list; they check the
# towers until the default ruleset has them (then europe_workplaces.ZONES
# does). A tower lists its group: an asset's zones are groups.
TOWER_ZONES = {
    "residential_tower": dict(group="residential", h=200, far=10.0, cov=0.5, set=(5, 8, 8), plot=(30, 60, 35, 60),
                              uses=dict(housing=(0.7, 1), shops=(0, 0.3), offices=(0, 0.2)), park=(0.4, 0, 1, 0.5, 0)),
    "business_district": dict(group="commercial", h=350, far=15.0, cov=0.7, set=(0, 0, 5), plot=(30, 70, 30, 70),
                              uses=dict(shops=(0, 1), offices=(0, 1), housing=(0, 0.3)), park=(0.3, 0, 0.5, 0.4, 0)),
}


def zones():
    from europe_workplaces import ZONES
    merged = dict(ZONES)
    for zid, zone in TOWER_ZONES.items():
        merged.setdefault(zid, zone)
    return merged


def growth(a, w, d, h, table):
    from europe_workplaces import fits
    result = {}
    for zid, zone in table.items():
        if zone["group"] not in a["zones"]:
            continue
        f0, f1, d0, d1 = zone["plot"]
        frontages = list(range(f0, f1 + 1))
        if zone["set"][1] < 0.5 and w <= f1:
            frontages.append(w)
        total = ok = 0
        for frontage in frontages:
            for depth in range(d0, d1 + 1):
                total += 1
                ok += fits(a, w, d, h, zone, frontage, depth)
        result[zid] = ok / total
    return result


def refuse_what_never_grows(models, listing):
    table = zones()
    refused = []
    for a, lo, hi in models:
        if a["type"] not in eb.GROWABLE:
            continue
        w, d, h = hi[0] - lo[0], hi[2] - lo[2], hi[1] - max(0.0, lo[1])
        share = growth(a, w, d, h, table)
        if listing:
            print(f"  {a['id']:26} " + "  ".join(f"{z} {v:.0%}" for z, v in share.items() if v > 0))
        for group in a["zones"]:
            if not any(v > 0 for z, v in share.items() if table[z]["group"] == group):
                refused.append(f"{a['id']}: {w:.1f} x {d:.1f} x {h:.1f} m, {a['storeys']} storeys, fits no plot of the '{group}' zones")
    if refused:
        sys.exit("\n".join(refused))


# =============================================================================
# Writing
# =============================================================================

def manifest():
    return f"""# East Asia (#969): homes, shops, offices, towers, works, farms, public services, street furniture, road signs, trains, trams, buses and road vehicles of China, Japan, Korea, Taiwan, Mongolia, Hong Kong and Macau, and their region kits.
# Generated by {SCRIPT}; see docs/ASSETS.md.
id = "{PACK_ID}"
name = "East Asia"
description = "Houses, hanok, danchi, walk-ups, apartment slabs and towers, convenience stores, arcades and shophouses, offices, workshops and plants, farms, a police box, a shrine and a temple, Japanese and Chinese road signs, trains, trams, buses, kei cars and lorries of East Asia, generic and at true scale, with region kits for Japan, China, Korea, Taiwan, Mongolia, Hong Kong and Macau."
author = "OpenSquare"
version = "{VERSION}"
game = ">=0.1"
api = "1"
kind = ["assets", "lua"]
category = "buildings"
# The region's own public services (decisions.md item 11), written by this script.
services = ["services/east-asia.lua"]
"""


def building_toml(a, lo, hi):
    text = asset_toml(a, lo, hi, SCRIPT)
    lines = [f"available = {quote(a['available'])}"] + region_lines(a["countries"])
    text = top_level(text, lines)
    if a.get("transport"):
        text += "\n[transport]\n" + "".join(f"{k} = {v}\n" for k, v in sorted(a["transport"].items()))
    return text


def vehicle_toml(v, lo, hi, m):
    text = cv.vehicle_toml(v, lo, hi, cv.moving_parts(m), cv.sections_toml(m))
    text = text.replace("Generated by Tools/assets/country_vehicles.py", f"Generated by {SCRIPT}")
    return top_level(text, region_lines(ev.COUNTRIES.get(v["id"], [])))


def write_text(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def check_vehicles(vehicles):
    wanted = {v["id"] for v in vehicles}
    if len(wanted) != len(vehicles):
        sys.exit(f"{PACK_ID}: duplicate vehicle ids")
    for v in vehicles:
        f = cv.figures(v)
        if f["middle"] and f["middle"] not in wanted:
            sys.exit(f"{v['id']}: middle car {f['middle']} is not in the pack")
        for car in f["formation"]:
            if car not in wanted:
                sys.exit(f"{v['id']}: formation car {car} is not in the pack")
        if f["mode"] == "rail" and {f["primary"], f["secondary"]} & {"overhead_wire", "third_rail"} and not f["power"]:
            sys.exit(f"{v['id']}: an electric rail vehicle needs its power systems")


def write_pack(out, listing):
    import region_east_asia_data as data
    vehicles = [v for v in cv.VEHICLES if v["country"] == REGION]
    check_vehicles(vehicles)
    statics = eb.ASSETS + es.SIGNS
    ids = [a["id"] for a in statics] + [v["id"] for v in vehicles]
    if len(set(ids)) != len(ids):
        sys.exit(f"{PACK_ID}: duplicate asset ids")
    for vid in ev.COUNTRIES:
        if vid not in ids:
            sys.exit(f"{vid}: a countries entry for no vehicle")

    # Build every model first, so nothing is written when one fails a check.
    built = []
    for a in statics:
        m = Mesh()
        a["build"](m)
        lo, hi = m.bounds()
        built.append((a, m, lo, hi))
    refuse_what_never_grows([(a, lo, hi) for a, _, lo, hi in built], listing)
    rolling = []
    for v in vehicles:
        m = Mesh()
        v["build"](m)
        cv.check_doors(v["id"], m)
        lo, hi = m.bounds()
        rolling.append((v, m, lo, hi))

    assets_dir = os.path.join(out, "assets")
    os.makedirs(assets_dir, exist_ok=True)
    wanted = set(ids)
    for entry in sorted(os.listdir(assets_dir)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in wanted:
            path = os.path.join(assets_dir, entry)
            shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)
    write_text(os.path.join(out, "manifest.toml"), manifest())
    for a, m, lo, hi in built:
        folder = os.path.join(assets_dir, a["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), a["id"])
        write_text(os.path.join(folder, "asset.toml"), building_toml(a, lo, hi))
        if listing:
            print(f"{a['id']:28} {hi[0]-lo[0]:6.2f} x {hi[2]-lo[2]:6.2f} x {hi[1]-max(0, lo[1]):6.2f} m  {m.triangles():6d} tris")
    for v, m, lo, hi in rolling:
        folder = os.path.join(assets_dir, v["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), v["id"])
        write_text(os.path.join(folder, "asset.toml"), vehicle_toml(v, lo, hi, m))
        if listing:
            print(f"{v['id']:28} {hi[0]-lo[0]:6.2f} w {hi[2]-lo[2]:7.2f} l {hi[1]-max(0, lo[1]):6.2f} h  {m.triangles():6d} tris")

    # Kits, names and services: data, written whole each run.
    for folder, files in (("regions", data.kits(PACK_ID)), ("names", data.NAMES), ("services", {"east-asia.lua": data.services(PACK_ID)})):
        path = os.path.join(out, folder)
        os.makedirs(path, exist_ok=True)
        for entry in sorted(os.listdir(path)):
            base = entry[:-5] if entry.endswith(".meta") else entry
            if base not in files:
                os.remove(os.path.join(path, entry))
        for name, text in sorted(files.items()):
            write_text(os.path.join(path, name), text)
    write_metas(out)
    print(f"{len(statics)} buildings, props and signs and {len(vehicles)} vehicles written to {os.path.relpath(out, REPO)}")


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--root", default=PACKAGES_DIR, help="folder the package folder is written into")
    ap.add_argument("--list", action="store_true", help="print each model's size, triangles and the zones it grows in")
    args = ap.parse_args()
    write_pack(os.path.join(args.root, PACK_ID), args.list)


if __name__ == "__main__":
    main()
