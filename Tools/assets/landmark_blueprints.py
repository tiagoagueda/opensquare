"""Every landmark as a blueprint that brings its own ground (issue #1656, docs/design/BLUEPRINTS.md, format 3).

    landmark_blueprints.write(out, own=None, sites=None, stages=None)     # after the assets and the manifest of the package folder `out` are written

A generator that writes landmarks calls this last (europe_city.write_pack does it for the packs written through it). It
reads the asset.toml files back, so the blueprint always says what its asset says, and writes blueprints/<id>.json:

- A landmark in one piece: the asset as the one unit, at its real place when it has one. It stands on a flat pad (mode
  "level"), its width and depth and round them the band in which the pad fades into the ground. One that has a [structure]
  or decks (a bridge, a dam, a viaduct) keeps the ground as it is, and so do those in NO_PAD.
- One built on a rock or hill (HILLS): shaped ground at a height of its own, so that it stands on the hill and not at the
  height of the ground around it. It then stands only at its real place.
- A work in several pieces (WHOLES): the pieces as units, each at its own place; its ground stays as it is.
- A site of several buildings (issue #1682): `sites`, which the generator that draws them holds beside its models,
  PACK["sites"] for one that goes through europe_city.write_pack:
      SITES = {"parthenon-and-acropolis": {            # the blueprint's name; keep the one it had as a single model
          "name": "...", "real_name": "...",           # real_name: None for none
          "main": "parthenon-and-acropolis",           # the piece whose [location] is the whole's; keep the old asset's id for it
          "description": "...",
          "pieces": ["parthenon-and-acropolis", ...],  # asset ids, in the order they are to stand
          "ground": "pads"}}                           # "pads": a level pad for each building; "pad": one for all of them;
                                                       # "hill": its row in HILLS, round all of them; None: the ground stays
- A landmark that changed over time (issue #1667): `stages` (PACK["stages"]), one blueprint a stage. Today's keeps its name
  and its row in landmark_figures.py, with the date today's state began; the earlier ones are listed here, oldest first:
      STAGES = {"ponte-25-de-abril": {
          "upgrade": 650,                              # what turning the one before into today's cost, millions of 2025 euros
          "earlier": [{
              "id": "ponte-25-de-abril-1966",          # the blueprint's name: for one piece the asset's id
              "name": "...", "description": "...",     # may be left out for one piece: the asset's
              "pieces": ["...", ...],                  # may share pieces with the other stages
              "main": "...",                           # the first piece when left out
              "ground": ...,                           # as a site's; left out: by the rules of one piece, None for several
              "since": "1966-08", "price": 700,        # as in landmark_figures.py
              "until": "1999-03",                      # ONLY where it was destroyed and nothing stood after it
              "upgrade": 40,                           # what turning the one before it into this cost, when there is one
              "loss": True, "rebuild": 700}]}}         # what a fire or a war left: nobody builds it, so instead of price and
                                                       # upgrade it has only what rebuilding it after damage costs
  A stage another follows needs no `until`: the later one takes its place from its own date.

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
from landmark_kit import GAME_PER_DEGREE

PACKAGES = os.path.join(REPO, "Assets", "StreamingAssets", "Packages")
FOLDER = "blueprints"

# Landmarks without a [structure] that span a gorge or a valley all the same: a pad would fill it. And the parts of
# Brimstone Hill that stand on the slopes 15 to 95 m below its citadel, whose hill is the only ground its site shapes.
NO_PAD = {"pont-du-gard", "aqueduct-of-segovia", "santuario-de-las-lajas",
          "brimstone-hill-prince-of-wales-bastion", "brimstone-hill-lower-work", "brimstone-hill-west-walls",
          "brimstone-hill-barracks", "brimstone-hill-pavilions"}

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


def euros(millions):
    return round(millions * 1_000_000)


def stage_figures(stage, first):
    """The dates and prices of an earlier stage's landmark block."""
    fields = {"since": stage["since"]}
    if "until" in stage:
        fields["until"] = stage["until"]
    if stage.get("loss"):
        if "price" in stage or "upgrade" in stage:
            raise SystemExit(f"{stage['id']}: nobody builds what a loss left, so it has no price: give only what rebuilding it costs")
        return fields | {"rebuild_price_eur": euros(stage["rebuild"]), "loss": True}
    fields |= {"build_price_eur": euros(stage["price"]), "rebuild_price_eur": euros(stage["price"])}
    if not first:
        fields["upgrade_price_eur"] = euros(stage["upgrade"])
    return fields


def landmark_block(key, real_name, unique, at, figures=None, stands_in_for=()):
    """The landmark block. One that stands at a real place has its date and prices too (landmark_figures.py), and fails without.
    figures: a stage's own; stands_in_for: the full ids of the stages before it."""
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
        if stands_in_for:
            fields.append(f'"stands_in_for": {json.dumps(list(stands_in_for))}')
        if not figures or "since" not in figures:
            if key not in landmark_figures.FIGURES:
                raise SystemExit(f"{key}: a landmark at a real place needs a row in landmark_figures.py: its date and its price")
            figures = landmark_figures.of(key) | (figures or {})
        fields += [f'"{k}": {json.dumps(v)}' for k, v in figures.items()]
    return "{" + ", ".join(fields) + "}"


def ground(t):
    """The ground patch of a landmark in one piece, or None when the ground stays as it is."""
    if "structure" in t or any(key.startswith("deck-") for key in t) or t["id"] in NO_PAD:
        return None
    hill = HILLS.get(t["id"])
    band = hill[1] if hill else band_of(t["width_m"], t["depth_m"])
    w, d = t["width_m"] / 2, t["depth_m"] / 2
    a = t["location"].get("heading_deg", 0.0) if "location" in t else 0.0
    return patch_of("hill" if hill else "pad", (-w, w, -d, d), a, band, hill[0] if hill else None)


def patch_of(patch_id, box, heading, band, height=None):
    """A patch round a rectangle (x0, x1, z0, z1) in axes turned to the heading, about the blueprint's origin: a level pad, or
    with a height a hill at that height above the sea. The patch lies in the blueprint's frame, which faces north."""
    x0, x1, z0, z1 = box[0] - band, box[1] + band, box[2] - band, box[3] + band
    a = math.radians(heading)
    corners = [(x * math.cos(a) + z * math.sin(a), z * math.cos(a) - x * math.sin(a)) for x, z in ((x0, z0), (x1, z0), (x1, z1), (x0, z1))]
    outline = "[" + ", ".join(f"[{num(round(x, 2) + 0.0)}, {num(round(z, 2) + 0.0)}]" for x, z in corners) + "]"
    if height is not None:
        return (f'{{"id": "{patch_id}", "mode": "shape", "datum": "sea", "absolute": true, "height_m": {num(height)}, '
                f'"outline": {outline}, "blend_m": {num(band)}}}')
    return f'{{"id": "{patch_id}", "mode": "level", "outline": {outline}, "blend_m": {num(band)}}}'


def box_of(t, origin, heading):
    """The rectangle a piece covers about the origin (a [location]), in axes turned to the heading: x0, x1, z0, z1."""
    at = t["location"]
    east = (at["longitude"] - origin["longitude"]) * GAME_PER_DEGREE * math.cos(math.radians(origin["latitude"]))
    north = (at["latitude"] - origin["latitude"]) * GAME_PER_DEGREE
    turn, a = math.radians(at.get("heading_deg", 0.0) - heading), math.radians(heading)
    x, z = east * math.cos(a) - north * math.sin(a), east * math.sin(a) + north * math.cos(a)
    w = (t["width_m"] * abs(math.cos(turn)) + t["depth_m"] * abs(math.sin(turn))) / 2
    d = (t["width_m"] * abs(math.sin(turn)) + t["depth_m"] * abs(math.cos(turn))) / 2
    return x - w, x + w, z - d, z + d


def site_ground(key, how, main, pieces, unit_ids, hill):
    """The ground patches of a site in several buildings, by its "ground"; hill: its row in HILLS."""
    if how is None:
        return []
    origin, heading = main["location"], main["location"].get("heading_deg", 0.0)
    built = [(i, t) for i, t in zip(unit_ids, pieces) if "structure" not in t and not any(k.startswith("deck-") for k in t) and t["id"] not in NO_PAD]
    if how == "pads":
        # Each turned as its own building is, so that a pad is no wider than it must be.
        turned = [(i, t, t["location"].get("heading_deg", 0.0)) for i, t in built]
        return [patch_of(f"pad-{i}", box_of(t, origin, a), a, band_of(t["width_m"], t["depth_m"])) for i, t, a in turned]
    boxes = [box_of(t, origin, heading) for _, t in built]
    box = (min(b[0] for b in boxes), max(b[1] for b in boxes), min(b[2] for b in boxes), max(b[3] for b in boxes))
    if how == "hill":
        return [patch_of("hill", box, heading, HILLS[hill][1], HILLS[hill][0])]
    if how == "pad":
        return [patch_of("pad", box, heading, band_of(box[1] - box[0], box[3] - box[2]))]
    raise SystemExit(f"{key}: \"ground\" is pads, pad, hill or None, not {how!r}")


def blueprint(name, description, datum, off_map, landmark, units, patches):
    requires = ["landmark", "units"] + (["ground"] if patches else [])
    lines = ["{", '  "format": 3,', f'  "requires": {json.dumps(requires)},', f'  "name": {text(name)},', '  "author": "OpenSquare",']
    if description:
        lines.append(f'  "description": {text(description)},')
    lines.append('  "offered": false,')
    if datum != "ground":
        lines.append(f'  "datum": "{datum}",')
    if off_map:
        lines.append(f'  "real_map": {{"off_map": "{off_map}"}},')
    lines.append(f'  "landmark": {landmark},')
    if patches:
        lines.append('  "ground": [\n    ' + ",\n    ".join(patches) + "\n  ],")
    lines += ['  "units": [', ",\n".join("    " + u for u in units), "  ]", "}", ""]
    return "\n".join(lines)


def one_piece(pack_id, t, key=None, name=None, description="", figures=None, stands_in_for=()):
    at, own = t.get("location"), t.get("landmark", {})
    structure = t.get("structure")
    unit = f'{{"id": "whole", "asset": "{pack_id}/{t["id"]}", ' + (place(at) if at else '"x": 0, "z": 0') + "}"
    patch = ground(t)
    # A real map that holds only a part of it places it all the same, as it did the asset by itself (#1110).
    return blueprint(name or t["name"], description, (structure or {}).get("datum", "ground"), "clip" if at else "",
                     landmark_block(key or t["id"], own.get("real_name"), own.get("unique"), at, figures, stands_in_for),
                     [unit], [patch] if patch else [])


def whole(pack_id, key, assets, site, figures=None, stands_in_for=()):
    pieces, main = site["pieces"], assets[site["main"]]
    prefix = os.path.commonprefix(pieces)
    if not prefix.endswith("-") and any(p != prefix and p[len(prefix)] != "-" for p in pieces):
        prefix = prefix[:prefix.rfind("-") + 1]   # whole words only
    unit_ids = [piece[len(prefix):].strip("-") or "main" for piece in pieces]
    units = [f'{{"id": "{i}", "asset": "{pack_id}/{p}", {place(assets[p]["location"])}}}' for i, p in zip(unit_ids, pieces)]
    datums = {assets[piece].get("structure", {}).get("datum", "ground") for piece in pieces}
    if len(datums) != 1:
        raise SystemExit(f"{key}: its pieces are not by one datum: {sorted(datums)}")
    patches = site_ground(key, site.get("ground"), main, [assets[p] for p in pieces], unit_ids, site.get("hill", key))
    return blueprint(site["name"], site["description"], datums.pop(), "clip",
                     landmark_block(key, site["real_name"], True, main["location"], figures, stands_in_for), units, patches)


def staged(pack_id, key, changes, assets, sites):
    """The blueprints of a landmark that changed over time, name -> text: the earlier stages, and today's. Each names all before it."""
    texts, before = {}, []
    for stage in changes["earlier"]:
        figures = stage_figures(stage, not before)
        pieces, name = stage["pieces"], stage["id"]
        main = assets[stage.get("main", pieces[0])]
        if len(pieces) == 1 and "ground" not in stage:
            texts[name] = one_piece(pack_id, main, name, stage.get("name"), stage.get("description", ""), figures, before)
        else:
            site = {"real_name": main.get("landmark", {}).get("real_name")} | stage | {"main": main["id"], "hill": key}
            texts[name] = whole(pack_id, name, assets, site, figures, before)
        before = before + [f"{pack_id}/{FOLDER}/{name}"]
    figures = {"upgrade_price_eur": euros(changes["upgrade"])}
    texts[key] = (whole(pack_id, key, assets, sites[key], figures, before) if key in sites
                  else one_piece(pack_id, assets[key], figures=figures, stands_in_for=before))
    return texts


def is_ours(path):
    """Whether a blueprint file is a landmark's as written here, and not another one the package ships."""
    with open(path, encoding="utf-8") as f:
        top = json.load(f)
    return "landmark" in top and top.get("offered") is False


def write(out, own=None, sites=None, stages=None):
    """Writes the package's landmark blueprints, takes away those that are no longer one of them, and names the folder in the
    manifest. own: blueprint name -> its text, for one a generator writes itself; its units get none of their own. sites and
    stages: the works of several buildings and those that changed over time, as the head of this file says."""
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
    sites = {key: {"name": name, "real_name": real_name, "main": main, "description": description, "pieces": pieces}
             for key, (name, real_name, main, description, pieces) in WHOLES.items() if all(p in assets for p in pieces)} | (sites or {})
    for key, changes in (stages or {}).items():
        texts |= staged(pack_id, key, changes, assets, sites)
        done.update([key], *(stage["pieces"] for stage in changes["earlier"]))
    for key, site in sites.items():
        if key not in texts:
            texts[key] = whole(pack_id, key, assets, site)
        done.update(site["pieces"])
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
