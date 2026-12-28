"""What stands below ground under the shipped bridges (issue #1686).

bridge_foundations.json holds the foundations found for each bridge asset: for every group of like piers the kind,
the size in plan, the depth below the ground or the bed, and where the figure comes from (published, derived from
published figures or estimated; the source; a note). This module turns them into the `foundations` line of an
asset.toml, from the asset's own `[clearance] solids`: europe_city.write_pack passes every text it writes through
with_foundations, so a generator needs to do nothing. A bridge the file does not know keeps its outline (`footprint`)
and is listed by check_generated.py; so does one whose solids changed since, with a word on stderr, until its entry
follows (the tool's join and check).

The entries, one per asset (`also`: others with the same solids and foundations):
    groups      name, solids (indices into the asset's solids), per ("solid": a foundation under each; "pier": solids is
                a list of lists, a foundation under each list), type, width_m (across, x), length_m (along, z), depth_m,
                heading_deg (optional: turned from the file's +z towards its +x, as docs/ASSETS.md has it), basis, source, note
    extra       foundations no solid stands on: the same with x and z instead of solids
    not_ground  solids that stand on nothing in the ground
An asset with no groups and no extras has nothing below ground: it floats.

Not a generator (no main): Tools/foundations/bridge_foundations_tool.py joins the research files, rewrites the shipped
asset.toml files without building the models, and writes the table in docs/design/BRIDGE-FOUNDATIONS.md.
"""

import json
import math
import os
import re
import sys
import tomllib

DATA = os.path.join(os.path.dirname(os.path.abspath(__file__)), "bridge_foundations.json")

# How far the direction of a turned foundation may be from its pier's before it is reported, degrees.
TURN_TOLERANCE = 10.0

_by_asset = None


def load(path=DATA):
    """The entries by asset id, `also` included."""
    with open(path, encoding="utf-8") as f:
        entries = json.load(f)
    found = {}
    for e in entries:
        for asset in [e["asset"]] + e.get("also", []):
            if asset in found:
                raise ValueError(f"{asset}: twice in {os.path.basename(path)}")
            found[asset] = e
    return found


def known():
    global _by_asset
    if _by_asset is None:
        _by_asset = load() if os.path.exists(DATA) else {}
    return _by_asset


def num(v):
    return repr(float(round(v, 2) + 0.0))


def piers(group):
    """The solids under each of a group's foundations."""
    return [[i] for i in group["solids"]] if group.get("per", "solid") == "solid" else group["solids"]


def boxes(entry, solids):
    """Every foundation of an entry: (group, its solids' indices, x, z), in the entry's order. ValueError when the solids are not the ones it was made for."""
    out, used = [], list(entry.get("not_ground", []))
    for g in entry["groups"]:
        for pier in piers(g):
            used += pier
            if any(i >= len(solids) for i in pier):
                raise ValueError(f"{g['name']}: there is no solid {max(pier)}, only {len(solids)}")
            under = [solids[i] for i in pier]
            x = (min(s[0] - s[2] for s in under) + max(s[0] + s[2] for s in under)) / 2
            z = (min(s[1] - s[3] for s in under) + max(s[1] + s[3] for s in under)) / 2
            out.append((g, pier, x, z))
    if sorted(used) != list(range(len(solids))):
        raise ValueError(f"its groups do not name each of the {len(solids)} solids once: the model changed, or the entry is of another")
    return out + [(e, [], e["x"], e["z"]) for e in entry.get("extra", [])]


def rows(entry, solids):
    """The `foundations` list: [x, z, half_x, half_z, depth_m] and a heading for one that is turned."""
    out = []
    for g, _, x, z in boxes(entry, solids):
        row = [x, z, g["width_m"] / 2, g["length_m"] / 2, g["depth_m"]]
        out.append(row + [g["heading_deg"]] if g.get("heading_deg") else row)
    return out


def is_frame(places):
    """Whether supports stand round a middle, as the four legs of a frame do, and not in one line."""
    (ax, az), (bx, bz) = places[0], places[-1]
    long = math.hypot(bx - ax, bz - az)
    return long > 0 and max(abs((bx - ax) * (z - az) - (bz - az) * (x - ax)) / long for x, z in places) > 3.0


def misturned(entry, solids):
    """The turned foundations that do not lie as their piers do: the long side of one under several boxes runs along the
    line that joins them; under a single box the bridge runs along its own z axis, so another support lies that way."""
    found = boxes(entry, solids)
    wrong = []
    for g, pier, x, z in found:
        heading = g.get("heading_deg")
        if not heading:
            continue
        if len(pier) > 1:
            ends = sorted((solids[i][0], solids[i][1]) for i in pier)
            ways, own = [(ends[-1][0] - ends[0][0], ends[-1][1] - ends[0][1])], heading if g["length_m"] > g["width_m"] else heading + 90
            if max(g["width_m"], g["length_m"]) < 1.25 * min(g["width_m"], g["length_m"]):
                ways += [(-ways[0][1], ways[0][0])]  # near enough square: either side may be the long one
            if is_frame(ends):  # legs at its corners: the outermost two are a diagonal, so go by its sides
                sides = [min(((b[0] - c[0], b[1] - c[1]) for c in ends if c != b), key=lambda w: math.hypot(*w)) for b in ends]
                ways = sides + [(-dz, dx) for dx, dz in sides]
        else:
            ways, own = [(b - x, c - z) for _, _, b, c in found if (b, c) != (x, z)], heading
            ways = sorted(ways, key=lambda w: math.hypot(*w))[:6]
        off = [(math.degrees(math.atan2(dx, dz)) - own + 90) % 180 - 90 for dx, dz in ways]
        if off and min(abs(o) for o in off) > TURN_TOLERANCE:
            wrong.append(f"{g.get('name', 'extra')} at x {x:.1f}, z {z:.1f}: turned {heading:g} degrees, {min(off, key=abs):+.0f} from its pier")
    return wrong


def is_bridge(text):
    """Whether an asset.toml carries a road or a railway."""
    return re.search(r"^\[deck-", text, re.M) is not None


def with_foundations(asset, text, entries=None):
    """An asset.toml's text with its `foundations` in place of its outline; as it is for an asset the data does not know."""
    entry = (known() if entries is None else entries).get(asset)
    if entry is None:
        return text
    solids = tomllib.loads(text).get("clearance", {}).get("solids", [])
    try:
        found = rows(entry, solids)
    except ValueError as e:
        print(f"{asset}: left without foundations, bridge_foundations.json does not fit it: {e}", file=sys.stderr)
        return text
    line = "foundations = [" + ", ".join("[" + ", ".join(num(v) for v in row) + "]" for row in found) + "]"
    head, table, rest = text.partition("[underground]\n")
    if not table:
        raise SystemExit(f"{asset}: no [underground] to write its foundations in")
    new, count = re.subn(r"^(?:footprint|foundations) = .*$", lambda _: line, rest.split("\n[", 1)[0], count=1, flags=re.M)
    if count != 1:
        raise SystemExit(f"{asset}: no footprint in [underground] for its foundations to replace")
    return head + table + new + rest[len(rest.split("\n[", 1)[0]):]
