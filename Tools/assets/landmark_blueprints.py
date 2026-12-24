"""Every landmark as a blueprint that brings its own ground (issue #1656, docs/design/BLUEPRINTS.md, format 3).

    landmark_blueprints.write(out, own=None)     # after the assets and the manifest of the package folder `out` are written

A generator that writes landmarks calls this last (europe_city.write_pack does it for the packs written through it). It
reads the asset.toml files back, so the blueprint always says what its asset says, and writes blueprints/<id>.json:

- A landmark in one piece: the asset as the one unit, at its real place when it has one. It stands on a flat pad (mode
  "level"), its width and depth and round them the band in which the pad fades into the ground. One that has a [structure]
  or decks (a bridge, a dam, a viaduct) keeps the ground as it is, and so do those in NO_PAD.
- One built on a rock or hill (HILLS): shaped ground at a height of its own, so that it stands on the hill and not at the
  height of the ground around it. It then stands only at its real place.
- A work in several pieces (WHOLES): the pieces as units, each at its own place; its ground stays as it is.

The asset's tile is how a landmark is put down by hand, so none of the blueprints is offered beside it ("offered": false).
The date and the prices of one at a real place are landmark_figures.py's.
Offline and byte-stable. The heights and bands were measured with survey/landmark_ground.py.
"""

import json
import math
import os
import tomllib

import landmark_figures
from europe_starter import REPO, num, write_metas

PACKAGES = os.path.join(REPO, "Assets", "StreamingAssets", "Packages")
FOLDER = "blueprints"

# Landmarks without a [structure] that span a gorge or a valley all the same: a pad would fill it.
NO_PAD = {"pont-du-gard", "aqueduct-of-segovia", "santuario-de-las-lajas"}

# Built on a rock or a hill: asset id -> (the height it stands at, metres above the sea; the band in which its hill comes down
# to the ground around, metres). From the survey: the median height under the landmark, and the narrowest band that meets the
# ground at 1.5 metres a metre or less.
HILLS = {
    "alhambra": (776.2, 50),
    "brimstone-hill-fortress": (226.6, 25),
    "castelo-de-sao-jorge": (93.2, 30),
    "citadelle-laferriere": (847.4, 200),
    "cristo-redentor": (704.0, 150),               # the statue's real height: the 30 m data has 523 m there, and misses the peak
    "cristo-rei-of-dili": (78.2, 20),
    "fortaleza-de-sao-miguel": (35.6, 20),
    "fortaleza-real-de-sao-filipe": (113.5, 50),
    "muhammad-ali-mosque": (93.7, 12),
    "n-seoul-tower": (261.3, 20),
    "palacio-da-pena": (487.1, 15),
    "parthenon-and-acropolis": (136.9, 25),
    "prague-castle": (260.3, 40),
    "santa-cruz-fort-oran": (354.9, 15),
    "schloss-neuschwanstein": (965.1, 40),
}

# Works in several pieces: blueprint name -> (name, real name, the piece whose place is the whole's, description, the pieces in order).
WHOLES = {
    "ponte-rio-niteroi": (
        "Rio-Niterói Bridge", "Rio-Niterói Bridge", "ponte-rio-niteroi",
        "The bridge over Guanabara Bay as one landmark: the approaches from Rio de Janeiro, the navigation spans and the way over the Niterói channel.",
        ["ponte-rio-niteroi-rio-1", "ponte-rio-niteroi-rio-2", "ponte-rio-niteroi-rio-3", "ponte-rio-niteroi-rio-4", "ponte-rio-niteroi-rio-5",
         "ponte-rio-niteroi-rio-6", "ponte-rio-niteroi", "ponte-rio-niteroi-niteroi-1", "ponte-rio-niteroi-niteroi-2", "ponte-rio-niteroi-niteroi-3"]),
    "akashi-kaikyo-bridge": (
        "Akashi Kaikyō Bridge", "Akashi Kaikyō Bridge", "akashi-kaikyo-bridge",
        "The suspension bridge over the Akashi Strait as one landmark: the main span and its two side spans.",
        ["akashi-kaikyo-bridge-awaji", "akashi-kaikyo-bridge", "akashi-kaikyo-bridge-kobe"]),
    "great-seto-bridge": (
        "Great Seto Bridge", "Great Seto Bridge", "great-seto-bridge-yoshima",
        "The bridges and viaducts between Honshu and Shikoku as one landmark, with their motorway on the upper deck and their railway on the lower one.",
        ["great-seto-bridge-shimotsui-seto", "great-seto-bridge-hitsuishijima-viaduct", "great-seto-bridge-hitsuishijima",
         "great-seto-bridge-iwakurojima-viaduct", "great-seto-bridge-iwakurojima", "great-seto-bridge-yoshima", "great-seto-bridge-yoshima-viaduct",
         "great-seto-bridge-kita-bisan-seto", "great-seto-bridge-minami-bisan-seto"]),
    "rion-antirion-bridge": (
        "Rion–Antirion Bridge", "Γέφυρα Ρίου–Αντιρρίου", "rion-antirion-bridge-centre",
        "The cable-stayed bridge over the Gulf of Corinth as one landmark, with its two approaches.",
        ["rion-antirion-bridge-rio", "rion-antirion-bridge-centre", "rion-antirion-bridge-antirrio"]),
    "great-belt-east-bridge": (
        "Great Belt East Bridge", "Storebaeltsbroen", "great-belt-east-bridge",
        "The bridge between Zealand and Sprogoe as one landmark: the suspension bridge and its approach viaducts.",
        ["great-belt-east-bridge-zealand-1", "great-belt-east-bridge-zealand-2", "great-belt-east-bridge", "great-belt-east-bridge-sprogoe"]),
    "oresund-bridge": (
        "Oresund Bridge", "Oresundsbron", "oresund-bridge",
        "The bridge between Sweden and Denmark as one landmark: the cable-stayed bridge and the approaches on either side, a motorway above a railway.",
        ["oresund-bridge-sweden-1", "oresund-bridge-sweden-2", "oresund-bridge", "oresund-bridge-denmark-1", "oresund-bridge-denmark-2"]),
    "padma-bridge": (
        "Padma Bridge", "Padma Bridge", "padma-bridge",
        "The road and rail bridge over the Padma as one landmark, in its three stretches.",
        ["padma-bridge-south", "padma-bridge", "padma-bridge-north"]),
    "penang-bridge": (
        "Penang Bridge", "Penang Bridge", "penang-bridge",
        "The bridge between Penang Island and the mainland as one landmark: the main span and the viaducts on either side.",
        ["penang-bridge-west-1", "penang-bridge-west-2", "penang-bridge", "penang-bridge-east-1", "penang-bridge-east-2", "penang-bridge-east-3",
         "penang-bridge-east-4", "penang-bridge-east-5"]),
    "dona-ana-bridge": (
        "Dona Ana Bridge", "Dona Ana Bridge", "dona-ana-bridge-sena",
        "The railway bridge over the lower Zambezi as one landmark, in its two parts.",
        ["dona-ana-bridge-sena", "dona-ana-bridge-mutarara"]),
    "ponte-25-de-abril": (
        "25 de Abril Bridge", "Ponte 25 de Abril", "ponte-25-de-abril",
        "The suspension bridge over the Tagus as one landmark, with the viaduct that brings the motorway and the railway to it from Lisbon.",
        ["ponte-25-de-abril-viaduto-norte", "ponte-25-de-abril"]),
}


def band_of(width, depth):
    """The metres in which a pad fades into the ground around it: a tenth of the landmark's narrower side, 6 to 20."""
    return round(max(6.0, min(20.0, 0.1 * min(width, depth))), 1)


def text(value):
    return json.dumps(value, ensure_ascii=False)


def degrees(value):
    return repr(float(value))


def place(at):
    """A unit's own real place, as its asset gives it."""
    return f'"at": {{"latitude": {degrees(at["latitude"])}, "longitude": {degrees(at["longitude"])}, "heading_deg": {num(at.get("heading_deg", 0.0))}}}'


def landmark_block(key, real_name, unique, at):
    """The landmark block. One that stands at a real place has its date and prices too (landmark_figures.py), and fails without."""
    fields = []
    if real_name:
        fields.append(f'"real_name": {text(real_name)}')
    if unique:
        fields.append('"unique": true')
    if at:
        where = [f'"latitude": {degrees(at["latitude"])}', f'"longitude": {degrees(at["longitude"])}']
        if "elevation_m" in at:
            where.append(f'"elevation_m": {num(at["elevation_m"])}')
        if at.get("osm"):
            where.append(f'"osm": {text(at["osm"])}')
        fields.append('"location": {' + ", ".join(where) + "}")
        if key not in landmark_figures.FIGURES:
            raise SystemExit(f"{key}: a landmark at a real place needs a row in landmark_figures.py: its date and its price")
        fields += [f'"{k}": {json.dumps(v)}' for k, v in landmark_figures.of(key).items()]
    return "{" + ", ".join(fields) + "}"


def ground(t):
    """The ground patch of a landmark in one piece, or None when the ground stays as it is."""
    if "structure" in t or any(key.startswith("deck-") for key in t) or t["id"] in NO_PAD:
        return None
    hill = HILLS.get(t["id"])
    band = hill[1] if hill else band_of(t["width_m"], t["depth_m"])
    w, d = t["width_m"] / 2 + band, t["depth_m"] / 2 + band
    # The patch lies in the blueprint's frame, which faces north; the landmark in it is turned to its heading.
    a = math.radians(t["location"].get("heading_deg", 0.0)) if "location" in t else 0.0
    corners = [(x * math.cos(a) + z * math.sin(a), z * math.cos(a) - x * math.sin(a)) for x, z in ((-w, -d), (w, -d), (w, d), (-w, d))]
    outline = "[" + ", ".join(f"[{num(round(x, 2) + 0.0)}, {num(round(z, 2) + 0.0)}]" for x, z in corners) + "]"
    if hill:
        return (f'{{"id": "hill", "mode": "shape", "datum": "sea", "absolute": true, "height_m": {num(hill[0])}, '
                f'"outline": {outline}, "blend_m": {num(band)}}}')
    return f'{{"id": "pad", "mode": "level", "outline": {outline}, "blend_m": {num(band)}}}'


def blueprint(name, description, datum, off_map, landmark, units, patch):
    requires = ["landmark", "units"] + (["ground"] if patch else [])
    lines = ["{", '  "format": 3,', f'  "requires": {json.dumps(requires)},', f'  "name": {text(name)},', '  "author": "OpenSquare",']
    if description:
        lines.append(f'  "description": {text(description)},')
    lines.append('  "offered": false,')
    if datum != "ground":
        lines.append(f'  "datum": "{datum}",')
    if off_map:
        lines.append(f'  "real_map": {{"off_map": "{off_map}"}},')
    lines.append(f'  "landmark": {landmark},')
    if patch:
        lines.append(f'  "ground": [\n    {patch}\n  ],')
    lines += ['  "units": [', ",\n".join("    " + u for u in units), "  ]", "}", ""]
    return "\n".join(lines)


def one_piece(pack_id, t):
    at, own = t.get("location"), t.get("landmark", {})
    structure = t.get("structure")
    unit = f'{{"id": "whole", "asset": "{pack_id}/{t["id"]}", ' + (place(at) if at else '"x": 0, "z": 0') + "}"
    # A real map that holds only a part of it places it all the same, as it did the asset by itself (#1110).
    return blueprint(t["name"], "", (structure or {}).get("datum", "ground"), "clip" if at else "",
                     landmark_block(t["id"], own.get("real_name"), own.get("unique"), at), [unit], ground(t))


def whole(pack_id, key, assets):
    name, real_name, main, description, pieces = WHOLES[key]
    prefix = os.path.commonprefix(pieces)
    units = []
    for piece in pieces:
        unit_id = piece[len(prefix):].strip("-") or "main"
        units.append(f'{{"id": "{unit_id}", "asset": "{pack_id}/{piece}", {place(assets[piece]["location"])}}}')
    datums = {assets[piece]["structure"].get("datum", "ground") for piece in pieces}
    if len(datums) != 1:
        raise SystemExit(f"{key}: its pieces are not by one datum: {sorted(datums)}")
    return blueprint(name, description, datums.pop(), "clip", landmark_block(key, real_name, True, assets[main]["location"]), units, None)


def is_ours(path):
    """Whether a blueprint file is a landmark's as written here, and not another one the package ships."""
    with open(path, encoding="utf-8") as f:
        top = json.load(f)
    return "landmark" in top and top.get("offered") is False


def write(out, own=None):
    """Writes the package's landmark blueprints, takes away those that are no longer one of them, and names the folder in the
    manifest. own: blueprint name -> its text, for one a generator writes itself; its units get none of their own."""
    pack_id = os.path.basename(os.path.normpath(out))
    assets = {}
    for entry in sorted(os.listdir(os.path.join(out, "assets"))):
        path = os.path.join(out, "assets", entry, "asset.toml")
        if os.path.exists(path):
            with open(path, "rb") as f:
                t = tomllib.load(f)
            if t.get("type") == "landmark":
                assets[t["id"]] = t

    texts, done = {}, set()
    for name, content in (own or {}).items():
        texts[name] = content
        done.update(u["asset"].split("/")[1] for u in json.loads(content)["units"])
    for key, (_, _, _, _, pieces) in WHOLES.items():
        if all(p in assets for p in pieces):
            texts[key] = whole(pack_id, key, assets)
            done.update(pieces)
    for asset_id, t in assets.items():
        if asset_id not in done:
            texts[asset_id] = one_piece(pack_id, t)

    folder = os.path.join(out, FOLDER)
    wanted = {name + ".json" for name in texts}
    if os.path.isdir(folder):
        for entry in sorted(os.listdir(folder)):
            if entry.endswith(".json") and entry not in wanted and is_ours(os.path.join(folder, entry)):
                for path in (os.path.join(folder, entry), os.path.join(folder, entry + ".meta")):
                    if os.path.exists(path):
                        os.remove(path)
    if not texts:
        return
    os.makedirs(folder, exist_ok=True)
    for name in sorted(texts):
        with open(os.path.join(folder, name + ".json"), "w", encoding="utf-8", newline="\n") as f:
            f.write(texts[name])

    manifest = os.path.join(out, "manifest.toml")
    with open(manifest, encoding="utf-8") as f:
        content = f.read()
    line = f'blueprints = ["{FOLDER}"]'
    if line not in content:
        with open(manifest, "w", encoding="utf-8", newline="\n") as f:
            f.write(content.rstrip("\n") + f"\n{line}\n")
    write_metas(out)
