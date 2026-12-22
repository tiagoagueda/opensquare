#!/usr/bin/env python3
"""Generates the guided trams on a central rail, core.vehicles-guided-trams (#1261).

    python3 Tools/assets/guided_trams.py [--out FOLDER] [--list]

Trams of the Translohr type, as they run in Paris (T5 and T6),
Clermont-Ferrand, Padua, Venice-Mestre and Medellín: rubber tyres on the
road, steered by one central guide rail that pairs of steel guide wheels at
45 degrees clamp on every axle, so the tram never leaves it
(`running_gear = "central_rail"`, docs/TRANSIT.md "Guided trams on a central
rail"). Four lengths, at their real lengths: STE3 (25 m, Paris T5, Padua),
STE4 (32 m, Clermont-Ferrand, Venice-Mestre), STE5 (39 m, Medellín, #1285)
and STE6 (46 m, Paris T6).

Sourced (#1257, NTL 2013 comparison and an Alstom Translohr brochure):
2.20 m wide, 2.9 m high (to the roof, pantograph down); the lengths; the
tightest curve, 10.5 m; the steepest grade, 13 %; at most 9 t an axle;
750 V DC overhead with one pantograph. Estimates: top speed 70 km/h (French
Wikipedia only; also given for Medellín's), seats and standing room (about 5 a square metre),
masses (0.95 t a metre, which keeps every axle under 9 t; the STE5's is
sourced), power and prices. The STE5 (#1285): 39 m, five passenger modules
and five double doors a side (Spanish Wikipedia's list of the Valle de
Aburrá's vehicles), six axles and 213 places at 4 standing a square metre (a
published comparison of the four lengths, whose totals for the others are
the ones used here), 35.7 t empty (Translohr's press dossier for Medellín;
the last two sources read in a search engine's extracts only). How the 213
part into seats and standing is an estimate, as for the others. The year each length entered service is the first line's (Wikipedia,
"Translohr").

The model is stylised low-poly at true size: short cab modules at the ends
and passenger modules between short axle modules, as the type is built (the
module count per length here is a drawing choice, not the maker's), white
with a dark glazing band and grey skirts as the Paris trams run, doors on
both sides, twin tyres at each axle and the guide wheels over the rail.
It is the same on both sides (nothing to mirror for the game's X). No
operator's logo or name. Deterministic, original work, MIT. See
docs/ASSETS.md.
"""

import argparse
import os
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import Mesh, write_glb  # noqa: E402
from europe_starter import REPO, write_metas  # noqa: E402
from europe_vehicles import bellows, check_doors, door, fnum, sections_toml, spin_wheel, split  # noqa: E402
import country_vehicles as cv  # noqa: E402  (its parts: loft, window_row, side_boxes, pantograph; its toml writer)

PACKAGE_ID = "core.vehicles-guided-trams"
PACKAGE_VERSION = "1.0.0"
DEFAULT_OUT = os.path.join(REPO, "Assets", "StreamingAssets", "Packages", PACKAGE_ID)

# The type's sourced figures (#1257).
WIDTH = 2.20
HEIGHT = 2.90
TIGHTEST_CURVE = 10.5
STEEPEST_GRADE = 13.0
MAX_AXLE_T = 9.0

FLOOR = 0.30           # a low floor all through
TYRE_R = 0.34          # twin tyres under the floor's wheel housings
TYRE_X = 0.85          # tyre paths 1.7 m apart (CentralRail.TyrePathOffset)
CAB = 4.4              # a cab module, nose included
AXLE_MODULE = 1.6      # a short module over an axle, between passenger modules
JOINT_GAP = 0.5        # between two modules' bodies at a joint, bridged by the bellows (#1330); wide enough that
                      # the short modules clear each other on the tightest curve (#1531)

LIVERY = dict(body="paint_white", band="glass", lower="paint_grey", roof="paint_grey", front="paint_white", mask="paint_black")


def lengths(total, modules):
    """Module lengths front to back: cab, then passenger and axle modules in turn, then cab, summing to total."""
    passenger = (total - 2 * CAB - (modules - 1) * AXLE_MODULE) / modules
    if passenger < 3.0:
        sys.exit(f"{total} m in {modules} passenger modules: too short")
    out = [CAB]
    for i in range(modules):
        out.append(passenger)
        if i < modules - 1:
            out.append(AXLE_MODULE)
    out.append(CAB)
    return out


def guide_wheels(m, z):
    """The guide unit over the central rail at an axle: two steel wheels in a V at 45 degrees, clamping the rail head."""
    for sx in (-1, 1):
        # Each wheel as a short slanted block either side of the rail, leaning in over its head.
        m.solid("steel", [(sx * 0.03, 0.02, z - 0.12), (sx * 0.15, 0.14, z - 0.12), (sx * 0.15, 0.14, z + 0.12), (sx * 0.03, 0.02, z + 0.12),
                          (sx * 0.09, -0.02, z - 0.12), (sx * 0.21, 0.10, z - 0.12), (sx * 0.21, 0.10, z + 0.12), (sx * 0.09, -0.02, z + 0.12)],
                [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    m.box("paint_black", -0.25, 0.25, 0.14, 0.26, z - 0.35, z + 0.35)   # the guide arm
    m.box("paint_black", -0.06, 0.06, 0.14, FLOOR, z - 0.5, z - 0.35)


def axle(m, z):
    """An axle: twin rubber tyres each side on the tyre paths, the axle beam, and the guide wheels."""
    for sx in (-1, 1):
        spin_wheel(m, "tyre", sx * TYRE_X, TYRE_R, z, TYRE_R, 0.36)
    m.box("paint_black", -TYRE_X + 0.2, TYRE_X - 0.2, TYRE_R - 0.08, TYRE_R + 0.08, z - 0.12, z + 0.12)
    guide_wheels(m, z + 0.62)


def lamps(m, z, sgn, W):
    """Headlights and tail lights at one end, named for the end (#932: the game lights the leading end's)."""
    end = "+z" if sgn > 0 else "-z"
    for sx in (-1, 1):
        for name, mat, x in ((f"headlight{end}", "light_head", sx * (W / 2 - 0.3)), (f"taillight{end}", "light_tail", sx * (W / 2 - 0.12))):
            c = m.child(name, (x, FLOOR + 0.55, z - sgn * 0.01))
            c.box(mat, -0.08, 0.08, -0.06, 0.06, -0.004 if sgn > 0 else -0.006, 0.006 if sgn > 0 else 0.004)


def cab(m, z0, z1, sgn, W, H, liv):
    """A cab module: straight body from the module's inner end, a sloped nose with a deep windscreen, lamps."""
    bw = W - 0.04
    inner, outer = (z0, z1) if sgn > 0 else (z1, z0)
    nose = 1.1
    body_end = outer - sgn * nose
    a, b = sorted((inner, body_end))
    m.box(liv["body"], -bw / 2, bw / 2, FLOOR, H - 0.3, a, b)
    m.taper(liv["roof"], bw, bw - 0.5, H - 0.3, H, a, b, a + 0.1, b - 0.1)
    cv.side_boxes(m, liv["lower"], W, FLOOR, FLOOR + 0.5, a + 0.05, b - 0.05)
    # The nose: the body narrows and leans back, the windscreen from waist to roof.
    # Its front face a little narrower and lower than the body; the windscreen in a black mask on it.
    tip_w, tip_top = bw - 0.5, H - 0.75
    cv.loft(m, liv["front"], body_end, bw, FLOOR, H - 0.3, outer - sgn * 0.02, tip_w, FLOOR + 0.12, tip_top)
    za, zb = sorted((outer - sgn * 0.02, outer - sgn * 0.006))
    m.box(liv["mask"], -tip_w / 2, tip_w / 2, FLOOR + 0.85, tip_top, za, zb)
    za, zb = sorted((outer - sgn * 0.006, outer))
    m.box("glass", -tip_w / 2 + 0.08, tip_w / 2 - 0.08, FLOOR + 0.98, tip_top - 0.08, za, zb)
    cv.window_row(m, W, a + 0.2, b - 0.2, FLOOR + 0.9, H - 0.6, [], pane=1.4)
    lamps(m, outer, sgn, bw - 0.5)
    axle(m, cab_axle(outer, sgn))


def cab_axle(outer, sgn):
    """The axle of a cab module whose nose ends at `outer`: 0.2 m ahead of the middle of its straight body."""
    return outer - sgn * ((CAB + 1.1) / 2 - 0.2)


def passenger(m, z0, z1, W, H, liv):
    """A passenger module hung between its neighbours: glazing both sides and a double door each side in its middle."""
    bw = W - 0.04
    m.box(liv["body"], -bw / 2, bw / 2, FLOOR, H - 0.3, z0, z1)
    m.taper(liv["roof"], bw, bw - 0.5, H - 0.3, H, z0, z1, z0 + 0.1, z1 - 0.1)
    cv.side_boxes(m, liv["lower"], W, FLOOR, FLOOR + 0.5, z0 + 0.05, z1 - 0.05)
    mid = (z0 + z1) / 2
    cv.window_row(m, W, z0 + 0.1, z1 - 0.1, FLOOR + 0.9, H - 0.6, [(mid - 0.85, mid + 0.85)], pane=1.4)
    for sx in (-1, 1):
        door(m, sx * (W / 2 - 0.006), mid, 1.3, FLOOR, FLOOR + 2.05, leaf="glass", frame="paint_grey")


def axle_module(m, z0, z1, W, H, liv):
    """A short module over an axle, between the bellows to its neighbours."""
    bw = W - 0.04
    m.box(liv["body"], -bw / 2, bw / 2, FLOOR, H - 0.3, z0, z1)
    m.taper(liv["roof"], bw, bw - 0.5, H - 0.3, H, z0, z1, z0 + 0.08, z1 - 0.08)
    axle(m, (z0 + z1) / 2)


def translohr(total, modules, H, liv):
    """The whole tram, front (+Z) first, centred on z = 0, with its pantograph on the middle module. Each module is
    a body section of its own (#1330): the cabs and the short modules on their guided axles, which keep them along
    the rail, the passenger modules hung between them."""
    parts = lengths(total, modules)

    def build(m):
        z = total / 2
        spans = []
        for length in parts:
            spans.append((z - length, z))
            z -= length
        last = len(spans) - 1
        axles = [[] if i % 2 == 1 else [(z0 + z1) / 2] for i, (z0, z1) in enumerate(spans)]
        axles[0], axles[last] = [cab_axle(total / 2, 1)], [cab_axle(-total / 2, -1)]
        sections = split(m, [z0 for z0, _ in spans[:-1]], axles)
        half = JOINT_GAP / 2
        for i, (s, (z0, z1)) in enumerate(zip(sections, spans)):
            if i == 0:
                cab(s, z0 + half, z1, 1, WIDTH, H, liv)
            elif i == last:
                cab(s, z0, z1 - half, -1, WIDTH, H, liv)
            elif i % 2 == 1:
                passenger(s, z0 + half, z1 - half, WIDTH, H, liv)
            else:
                axle_module(s, z0 + half, z1 - half, WIDTH, H, liv)
        for i, (z0, _) in enumerate(spans[:-1]):
            bellows(m, i + 1, z0, JOINT_GAP, WIDTH / 2 - 0.05, FLOOR + 0.1, H - 0.2, rings=4)
        # The pantograph on the passenger module nearest the middle.
        middle = min((i for i in range(1, last, 2)), key=lambda i: abs(spans[i][0] + spans[i][1]))
        cv.pantograph(sections[middle], (spans[middle][0] + spans[middle][1]) / 2, H, H + 0.8)

    return build


# id, name, description, length, passenger modules, seats, standing, available
TRAMS = [
    ("translohr-ste3", "Guided tram STE3, 25 m",
     "A 25 m Translohr-type tram on rubber tyres, guided by one central rail, as on Paris T5 and in Padua: 2.20 m wide, curves of 10.5 m, grades of 13 %.",
     25.0, 3, 34, 93, "2007"),
    ("translohr-ste4", "Guided tram STE4, 32 m",
     "A 32 m Translohr-type tram on rubber tyres, guided by one central rail, as in Clermont-Ferrand and Venice-Mestre: 2.20 m wide, curves of 10.5 m, grades of 13 %.",
     32.0, 4, 44, 126, "2006"),
    ("translohr-ste5", "Guided tram STE5, 39 m",
     "A 39 m Translohr-type tram on rubber tyres, guided by one central rail, as on the Ayacucho line in Medellín: 2.20 m wide, curves of 10.5 m, grades of 13 %.",
     39.0, 5, 54, 159, "2015"),
    ("translohr-ste6", "Guided tram STE6, 46 m",
     "A 46 m Translohr-type tram on rubber tyres, guided by one central rail, as on Paris T6: 2.20 m wide, curves of 10.5 m, grades of 13 %.",
     46.0, 6, 64, 190, "2014"),
]


# Sourced empty masses, tonnes, by asset; the others are 0.95 t a metre.
EMPTY_T = {"translohr-ste5": 35.7}


def figures(vid, length, modules, seats, standing, available):
    empty = EMPTY_T.get(vid, round(0.95 * length, 1))
    gross = round(empty + (seats + standing) * 0.075, 1)
    axles = modules + 1
    if gross / axles > MAX_AXLE_T + 1e-9:
        sys.exit(f"{length} m: {gross / axles:.2f} t an axle, over {MAX_AXLE_T} t")
    return dict(
        seats=seats, standing=standing, wheelchair=2, doors=2 * modules, boarding=1.5, step_free=True, max_units=1,
        gauge=1435, power=("750V DC",), kind="tram", running_gear="central_rail",
        acc=1.3, brake=1.2, emergency=2.8, power_kw=round(14 * length), empty=empty, gross=gross, axles=axles,
        turn=TIGHTEST_CURVE, grade=STEEPEST_GRADE, primary="overhead_wire", per_km=round(0.1 * length, 2),
        price=round(110_000 * length, -4), life_y=30, life_km=2_500_000, maint_km=1.3, maint_y=25_000, mdbf=25_000, noise=70,
        available=available)


def asset_toml(v, lo, hi, parts, sections):
    """country_vehicles' vehicle file, from this generator: no gauge (the central rail has none), and the tightest curve (#1258)."""
    text = cv.vehicle_toml(v, lo, hi, parts, sections)
    text = text.replace("# Generated by Tools/assets/country_vehicles.py:", "# Generated by Tools/assets/guided_trams.py:")
    # country_vehicles writes every tram's tightest curve after its grade (#1258): this generator places its own.
    lines = [line for line in text.split("\n") if not line.startswith(("gauge_mm = ", "min_curve_radius_m = "))]
    out = []
    for line in lines:
        out.append(line)
        if line.startswith("turning_radius_m = "):
            out.append(f"min_curve_radius_m = {fnum(TIGHTEST_CURVE)}")
    return "\n".join(out)


def manifest():
    return ("# The base game's guided trams on a central rail (#1261).\n"
            "# Generated by Tools/assets/guided_trams.py; see docs/ASSETS.md.\n"
            f'id = "{PACKAGE_ID}"\n'
            'name = "Rolling stock: guided trams"\n'
            'description = "Trams on rubber tyres guided by one central rail, of the Translohr type that runs in Paris, Clermont-Ferrand, Padua, Venice-Mestre and Medellín, in four lengths: 25, 32, 39 and 46 m."\n'
            'author = "OpenSquare"\n'
            f'version = "{PACKAGE_VERSION}"\n'
            'game = ">=0.1"\n'
            'kind = ["assets"]\n'
            'category = "vehicles"\n')


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--out", default=DEFAULT_OUT, help="the package folder")
    ap.add_argument("--list", action="store_true", help="print each vehicle's size and triangles")
    args = ap.parse_args()
    out = args.out
    assets_dir = os.path.join(out, "assets")
    os.makedirs(assets_dir, exist_ok=True)
    wanted = {t[0] for t in TRAMS}
    for entry in sorted(os.listdir(assets_dir)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in wanted:
            path = os.path.join(assets_dir, entry)
            shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)
    with open(os.path.join(out, "manifest.toml"), "w", encoding="utf-8", newline="\n") as f:
        f.write(manifest())
    for vid, name, description, length, modules, seats, standing, available in TRAMS:
        v = dict(country="", id=vid, name=name, description=description, role="tram", speed=70,
                 build=translohr(length, modules, HEIGHT, LIVERY), **figures(vid, length, modules, seats, standing, available))
        m = Mesh()
        v["build"](m)
        check_doors(vid, m)
        lo, hi = m.bounds()
        if abs((hi[2] - lo[2]) - length) > 0.05 or hi[0] - lo[0] > WIDTH + 0.011:
            sys.exit(f"{vid}: {hi[2] - lo[2]:.2f} m long and {hi[0] - lo[0]:.2f} m wide, not {length} by {WIDTH}")
        if abs(lo[0] + hi[0]) > 1e-6:
            sys.exit(f"{vid}: not symmetric across X")
        folder = os.path.join(assets_dir, vid)
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), vid)
        with open(os.path.join(folder, "asset.toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(asset_toml(v, lo, hi, cv.moving_parts(m), sections_toml(m)))
        if args.list:
            print(f"{vid:16} {hi[0]-lo[0]:6.2f} w {hi[2]-lo[2]:7.2f} l {hi[1]-max(0, lo[1]):6.2f} h  {m.triangles():6d} tris")
    write_metas(out)
    print(f"{len(TRAMS)} guided trams written to {os.path.relpath(out, REPO)}")


if __name__ == "__main__":
    main()
