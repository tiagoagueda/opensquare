"""Couplers of the shipped rail vehicles (#1571): the `coupler` each declares and how many whole units the real
class runs coupled.

A helper of the vehicle generators (every one that writes through
country_vehicles.vehicle_toml). Run on its own it writes nothing: `python vehicle_couplers.py` lists, from the shipped
asset.toml files, the line units whose `max_units` lets more units couple than the real class does.

How the game reads the two keys (docs/ASSETS.md, "Couplers"): two different models run as one train when they name the
same coupler (Core/Assets/Couplers.cs) and share mode, gauge and energy (`MixRefusal`), so a name is shared only by units
that really run together. It is TYPES' plain name (`uic-screw`), or a type and a family (`scharfenberg-uk-tube-car`) for
units that have that coupler and work in multiple only with their own kind; a `*` below is the vehicle's own id, without
`-end`. `max_units` counts whole trains of `train_cars`, four at most.

Marks: [S] a source on the class (Wikipedia's article on it, in the language that has the figure, read December 2026,
unless another is named); [P] from photographs; [E] estimate. What only the country's usual practice supports
(Wikipedia, "Railway coupling by country") is [E] for the class. A vehicle whose coupler was not found declares none and
is listed in NONE with the reason: it couples with its own model only, as a family name would have it.
"""
import fnmatch

# The coupler types a name may start with. docs/ASSETS.md lists the same ones.
TYPES = {
    "uic-screw": "side buffers, hook and screw coupling (UIC, British, Irish)",
    "unilink": "an SA-3 head that also takes a screw coupling (Finnish locomotives)",
    "sa-3": "the Willison-type automatic coupler of the 1520 mm railways",
    "aar-knuckle": "the Janney or AAR knuckle coupler",
    "aar-tightlock": "the AAR type H knuckle without slack, for passenger stock",
    "buckeye": "the British drop-head knuckle coupler",
    "scharfenberg": "a Scharfenberg-type automatic coupler, its head type not found",
    "scharfenberg-10": "the Scharfenberg type 10 head, main-line units",
    "scharfenberg-330": "the Scharfenberg type 330 head, light rail",
    "dellner": "a Dellner automatic coupler, its head type not found",
    "dellner-10": "a Dellner coupler with the type 10 head",
    "schwab": "the Schwab FK automatic coupler (Switzerland)",
    "bsi": "the BSI automatic coupler (British diesel units)",
    "shibata": "the Shibata close coupler (Japan, Korea)",
    "tomlinson": "the Tomlinson automatic coupler (metros, electric units)",
    "wabco-n": "the WABCO N-type pin-and-cup coupler",
    "abc": "the automatic buffing contact coupler (narrow gauge)",
    "centre-buffer": "one central buffer with a hook, chain or link (narrow gauge)",
    "pendolino": "the tilting trains' own (a family name: no source names the type)",
}

# Names several line units share, because the real ones run together. A test keeps every other name to one line unit.
SHARED = {
    "scharfenberg-10": "the RER NG's two lengths [S]; the CP 3400 and 3500, kept from before #1571: no source says they mix",
    "uic-screw": "the Portuguese and Spanish intercity locomotives, kept from before #1571",
    "scharfenberg-cr400": "CR400AF and CR400BF, coupled in service since 2017 [S, zh]",
}


def c(name, units=None):
    """One vehicle's coupler name and how many whole units of `train_cars` run coupled (None: not found)."""
    return (name, units)


# Line units and what else has an entry of its own. Comments: coupler; units.
COUPLERS = {
    # --- Germany, Austria, Switzerland ---
    "de-high-speed-end": c("scharfenberg-*", 2),            # ICE 3 [S]; two [S]
    "de-s-bahn-emu": c("scharfenberg-10-*", 3),             # DB 423 type 10 [S], not with the 420 [S]; three coupled [P]
    "de-s-bahn-third-rail": c("scharfenberg-*", 2),         # DB 481 [S]; two half trains make the longest train [S]
    "de-double-deck-regional": c("scharfenberg-10-*"),      # Twindexx Vario power cars type 10 [S]
    "de-intercity-loco": c("uic-screw-*", 1),               # DB 101 [S]; the locomotives couple, whole trains do not [E]
    "de-u-bahn-car": c("scharfenberg-*", 1),                # Munich C [S]; never in multiple [S]
    "ch-double-deck-commuter": c("schwab-*", 4),            # RABe 511 FK-15-10, two [S]; four is the RABe 512's sheet [S, Stadler]
    "ch-intercity-loco": c("uic-screw-*", 1),               # Re 460 [S]; whole trains [E]
    # --- France ---
    "fr-high-speed-end": c("scharfenberg-*", 2),            # TGV Duplex [S]; UM2 [S]
    "fr-regional-bimode": c("scharfenberg-*", 3),           # Régiolis: practice [E]; UM3 [S]
    "fr-suburban-double-deck": c("scharfenberg-*", 2),      # Z 20900: practice [E]; UM2 [S]
    "fr-rer-ng-6": c("scharfenberg-10", 2),                 # Z 58000: UM2 [S]
    "fr-rer-ng-7": c("scharfenberg-10", 2),
    "fr-intercity-loco": c("uic-screw-*", 1),               # BB 26000: practice [E]; not in multiple [S]
    "fr-paris-ma51": c("scharfenberg-ma51", 2),             # MA 51, as #1189 found it
    # --- Italy ---
    "it-high-speed-end": c("scharfenberg-*", 2),            # ETR 400: practice [E]; [E]
    "it-double-deck-regional": c("scharfenberg-*"),         # ETR 521 [E]
    "it-regional-emu": c("scharfenberg-*"),                 # ETR 103/104 in multiple [S], how many not found; type [E]
    "it-intercity-loco": c("uic-screw-*", 1),               # practice [E]; [E]
    # --- Portugal, Spain ---
    "pt-tilting-emu": c("pendolino", 2),
    "pt-articulated-emu": c("scharfenberg-10", 3),          # CP 3400, as before #1571 (type [E])
    "pt-double-deck-emu": c("scharfenberg-10", 2),          # CP 3500 type 10 [S]; two [S]
    "pt-riverside-emu": c("scharfenberg-10-*", 2),          # CP 3150 type 10 [S]; two [S]
    "pt-regional-dmu": c("scharfenberg-*", 3),              # CP 0450: practice [E]; three [S]
    "pt-high-speed-end": c("scharfenberg-*", 2),            # as the Renfe 103 [E]
    "pt-intercity-loco": c("uic-screw", 1),                 # CP 5600 [S]; whole trains [E]
    "es-intercity-loco": c("uic-screw", 1),                 # Renfe 252 [E]; the locomotives in twos [S], whole trains [E]
    "es-intercity-loco-standard": c("uic-screw", 1),
    "es-high-speed-end": c("scharfenberg-*", 2),            # Renfe 103 [S]; [S]
    "es-variable-gauge-end": c("scharfenberg-*", 2),        # Renfe 130 [S]; [S]
    "es-commuter-emu": c("scharfenberg-*", 3),              # Civia: practice [E]; three [S]
    "es-regional-dmu": c("scharfenberg-*", 3),              # Renfe 599 [S]; [S]
    "es-metre-gauge-emu": c("scharfenberg-*", 3),           # Renfe 435, FEVE 3500 [S]; [S]
    "es-metre-gauge-unit": c("scharfenberg-*", 4),          # Renfe 436, FEVE 3600 [S]; [S]
    # --- United Kingdom, Channel Tunnel ---
    "uk-regional-dmu": c("bsi-*"),                          # Class 158 [S]; with other BSI units, how many not found
    "uk-third-rail-emu": c("dellner-*", 2),                 # Class 377 [S]; twelve cars at most, so two of five [E]
    "uk-dual-voltage-emu": c("dellner-*", 1),               # Class 700 [S]; never in multiple [S]
    "uk-intercity-bimode-end": c("dellner-10-*", 2),        # Class 800 [S]; [E]
    "uk-slam-door-emu": c("buckeye-*", 3),                  # Class 421 [S]; twelve cars [E]
    "uk-tube-car": c("scharfenberg-*", 1),                  # 2009 stock, mechanical only [S]; fixed trains [S]
    # Shuttles: `uic-high` was no coupler. Voith says (indexed text of a page since gone, not confirmed) that nine
    # trains' wagons are joined by its Scharfenberg couplers; the locomotives' own was not found, so [E]. One train [S].
    "ct-hgv-shuttle-*": c("scharfenberg-eurotunnel", 1),
    "ct-pax-shuttle": c("scharfenberg-eurotunnel", 1),
    # --- Rest of Europe ---
    "cz-double-deck-emu": c("dellner-*", 4),                # ČD 471, Dellner to 037 and Faiveley after [S]; four [S]
    "fi-emu": c("scharfenberg-*"),                          # Sm5: practice [E]
    "ie-commuter-emu": c("scharfenberg-*", 2),              # IÉ 8500 Scharfenberg/Dellner [S]; eight cars [E]
    "nl-double-deck-emu": c("scharfenberg-*"),              # NS VIRM [S]
    "nl-intercity-emu": c("scharfenberg-*"),                # NS ICM, any with any [S]
    "nordic-intercity-loco": c("uic-screw-*", 1),           # Rc [S], three locomotives [S]; whole trains [E]
    "nordic-regional-emu": c("scharfenberg-*", 3),          # Regina: practice [E]; three [S]
    "pl-suburban-emu-3kv": c("scharfenberg-*", 3),          # EN57 [S]; two or three [S]
    "ru-high-speed-end": c("scharfenberg-*", 2),            # Sapsan [S]; two [S]
    "ru-intercity-loco-diesel": c("sa-3-*", 1),             # TEP70 [S]; whole trains [E]
    "ru-intercity-loco-electric": c("sa-3-*", 1),           # EP2K [S]; whole trains [E]
    "ru-metro-car": c("scharfenberg-*", 1),                 # 81-717 [S]; the train is the whole platform [E]
    "ru-regional-dmu": c("sa-3-*", 3),                      # RA2 [S]; three [S]
    "ru-suburban-emu": c("sa-3-*", 2),                      # ED4M [S]; two [S]
    "ru-suburban-emu-dual": c("sa-3-*", 3),                 # ED9 [S]; two or three [S]
    # --- China ---
    "cn-cr400af-end": c("scharfenberg-cr400", 2),           # Scharfenberg on the high-speed sets [S, country]; AF with BF [S]
    "cn-cr400bf-end": c("scharfenberg-cr400", 2),
    "cn-cr*-end": c("scharfenberg-*"),                      # families [E]; eight-car sets two, longer ones one [S]
    "cn-high-speed-end": c("scharfenberg-*", 2),            # as the CR400AF, not a named set [E]
    "cn-suburban-emu": c("scharfenberg-*", 2),              # CRH6 [E]
    "cn-metro-car": c("scharfenberg-*", 1),                 # practice [E]; fixed trains [E]
    "cn-intercity-loco": c("aar-knuckle-*", 1),             # practice [E]; [E]
    # --- Japan, Korea, Taiwan ---
    "jp-commuter-emu": c("shibata-*", 1),                   # E233 [S]; ten cars is the longest here [E]
    "jp-commuter-emu-painted": c("shibata-*", 1),           # 201: practice [E]; [E]
    "jp-limited-express": c("shibata-*", 1),                # 383 close coupler [S], its type [E]; nine cars [E]
    "jp-regional-dmu": c("shibata-*"),                      # KiHa E130 close coupler [S], its type [E]
    "jp-subway-car": c("tomlinson-*", 1),                   # Tokyo Metro 1000 [S]; fixed six cars [S]
    "ea-hsr-end": c("scharfenberg-*", 2),                   # KTX-Sancheon [S]; [S]
    "ea-intercity-emu": c("scharfenberg-*", 2),             # KTX-Eum [S]; [S]
    "ea-commuter-cape-ac": c("aar-knuckle-*", 1),           # EMU900: Taiwan's practice [E]; [E]
    "ea-commuter-dual": c("shibata-*", 1),                  # Korail 311000 [S]; ten cars [E]
    "ea-private-commuter": c("shibata-*", 1),               # practice [E]; [E]
    "ea-tilting-express": c("aar-tightlock-*"),             # TEMU1000 type H between sets [S]
    "ea-metro-third-rail": c("tomlinson-*", 1),             # Taipei C371 [S]; six cars [E]
    # --- South and South-East Asia ---
    "in-demu": c("scharfenberg-*"),                         # practice [E]
    "in-memu": c("scharfenberg-*"),                         # practice [E]
    "in-suburban-emu": c("scharfenberg-*", 1),              # practice [E]; twelve cars [E]
    "in-metro-car": c("scharfenberg-*", 1),                 # practice [E]; [E]
    "in-semi-hs-end": c("aar-tightlock-*"),                 # Vande Bharat [S]
    "in-express-loco-diesel": c("aar-knuckle-*", 1),        # practice [E]; whole trains [E]
    "in-express-loco-electric": c("aar-knuckle-*", 1),
    "in-hill-loco": c("abc-*", 1),                          # narrow gauge practice [E]; [E]
    "sea-commuter-emu-km": c("aar-tightlock-*"),            # KTM 92 AAR [S], tightlock as the 93 [E]
    "sea-intercity-emu": c("aar-tightlock-*"),              # KTM 93 [S]
    "sea-commuter-emu-krl": c("shibata-*"),                 # Jakarta's Japanese stock: practice [E]
    "sea-high-speed-end": c("scharfenberg-*", 2),           # Jakarta-Bandung: practice [E]; [E]
    "sea-intercity-loco": c("aar-knuckle-*", 1),            # practice [E]; [E]
    "sea-light-rail-car": c("scharfenberg-330-*", 1),       # Manila MRTC 3000 type 330 [S]; three cars a train [E]
    # --- North America ---
    "us-high-speed-end": c("aar-knuckle-*", 1),             # Acela, for rescue [E]; a fixed set [S]
    "us-commuter-emu": c("wabco-n-*", 1),                   # M7 [S]; eight cars here [E]
    "us-commuter-loco": c("aar-knuckle-*", 1),              # F40PH [S]; whole trains [E]
    "us-intercity-loco": c("aar-knuckle-*", 1),             # practice [E]; [E]
    "us-subway-car": c("tomlinson-*", 1),                   # New York's practice [E]; [E]
    "us-light-rail": c("scharfenberg-*", 1),                # SD-100, trains of up to five cars [S]; three cars here [E]
    "na-commuter-cowl-diesel": c("aar-knuckle-*", 1),       # practice [E]; [E]
    "na-electric-locomotive": c("aar-knuckle-*", 1),
    "na-streamliner-diesel": c("aar-knuckle-*", 1),
    "na-gallery-emu": c("tomlinson-*"),                     # Highliner [S]
    "na-rail-diesel-car": c("aar-knuckle-*"),               # Budd RDC in multiple [S]; type: practice [E]
    "na-regional-dmu": c("aar-tightlock-*"),                # Nippon Sharyo DMU [S]
    # --- Latin America ---
    "lat-commuter-emu-3kv": c("dellner-*", 1),              # CPTM 9500 [S]; eight cars [E]
    "lat-commuter-emu-25kv": c("scharfenberg-*"),           # Roca CSR: Argentina's modern units [E]
    "lat-bimode-intercity": c("scharfenberg-*"),            # Tren Maya: Mexico's new passenger stock [E]
    # --- Africa, Middle East ---
    "af-airport-express-emu": c("scharfenberg-*"),          # Gautrain [S]
    "af-metrorail-emu": c("scharfenberg-*"),                # PRASA's X'Trapolis Mega [S, country article]
    "af-cape-electric-loco": c("aar-knuckle-*", 1),         # practice [E]; [E]
    "af-sgr-diesel-loco": c("aar-knuckle-*", 1),            # practice [E]; [E]
    "me-hs-end": c("scharfenberg-*", 2),                    # Al Boraq as the Euroduplex [E]; [E]
    "me-commuter-dd": c("scharfenberg-*"),                  # Israel's passenger units: practice [E]
    "me-intercity-loco": c("uic-screw-*", 1),               # practice [E]; [E]
    # --- Oceania ---
    "oc-broad-gauge-emu": c("scharfenberg-*", 2),           # X'Trapolis 100 [S]; two three-car sets [S]
    "oc-cape-ac-emu": c("scharfenberg-*", 2),               # Auckland AM within its class [S]; six cars [E]
    "oc-dd-suburban-emu": c("scharfenberg-*"),              # Waratah, no electrical head [S]
    "oc-driverless-metro": c("dellner-*", 1),               # Sydney Metro [S]; six cars [S]
    "oc-regional-railcar": c("scharfenberg-*"),             # Xplorer, Endeavour [S]
    "oc-outback-loco": c("aar-knuckle-*", 1),               # practice [E]; [E]
    "oc-scenic-loco": c("aar-knuckle-*", 1),                # New Zealand's locomotives: practice [E]; [E]
    # --- Trams (no tram couples on a line yet: `TransitVehicleCatalog.MaxUnits` is for trains) ---
    "tram-train": c("scharfenberg-*", 3),                   # GT8-100D/2S-M [S]; three on some sections [S]
}

# Vehicles that declare no coupler, with the reason.
NONE = {
    # core.europe-vehicles, whose generator writes no coupler.
    "commuter-train-car": "a base car after no class", "high-speed-*": "base cars after no class", "metro-car": "a base car after no class",
    "electric-locomotive": "a base locomotive after no class", "container-wagon": "a base wagon after no country",
    "hopper-wagon": "a base wagon after no country", "tank-wagon": "a base wagon after no country",
    "me-sleeper-coach": "a hauled coach",
    "fu-*": "a concept",
    "*maglev*": "fixed trains, no coupler found",
    "fr-metro-car": "MF 01: a rescue coupler only, fixed trains [S]",
    "fr-rubber-metro": "MP 89: a rescue coupler only, fixed trains [S]",
    "fr-paris-*": "fixed trains, couplers not found (the MP 89 and MF 01 for rescue only [S])",
    "ct-class373*": "a rescue coupler only, never in multiple [S]", "ct-class374*": "a rescue coupler only, never in multiple [S]",
    "jp-shinkansen-end": "N700: an emergency coupler only, sixteen cars [S]",
    "in-bullet-end": "as the E5, which couples only with E3, E6 and E8 sets [S]",
    "uk-high-speed-emu": "Class 395: two couple [S], the coupler's type not found",
    # Railways whose 1676 mm stock has screw couplings by country, but whose models are drawn with centre couplers.
    "lat-intercity-loco": "1676 mm: sources and model disagree", "lat-boxcar": "1676 mm: sources and model disagree",
    "lat-gondola": "1676 mm: sources and model disagree",
}
NONE.update({vid: "not found" for vid in (
    "af-light-rail", "af-regional-dmu-cape", "af-sgr-intercity-emu", "af-suburban-dmu-metre", "at-rack-loco",
    "at-rack-railcar", "bd-metro-car", "ch-metre-gauge-unit", "ch-rack-loco", "ch-rack-railcar", "ch-rubber-metro",
    "ea-light-metro", "ea-regional-dmu", "es-metro-car", "ie-intercity-dmu", "in-light-rail", "it-metro-car",
    "lat-light-rail", "lat-metro-rubber", "lat-metro-steel", "lat-regional-dmu", "me-commuter-emu", "me-dmu",
    "me-intercity-emu", "me-metro-car", "me-metro-driverless", "na-elevated-car", "oc-cape-railcar",
    "oc-hst-power-car", "pt-light-metro", "pt-metro-car", "pt-suburban-emu", "sea-metro-car", "sea-regional-dmu")})

# Real unit counts [S unless marked] of units in NONE, for the list of limits above the real one.
NONE_UNITS = {
    "fr-metro-car": 1, "fr-rubber-metro": 1, "jp-shinkansen-end": 1, "uk-high-speed-emu": 2, "ch-rack-railcar": 2,
    "pt-light-metro": 2, "in-bullet-end": 1, "cn-maglev": 1, "jp-maglev": 1,       # the last three [E]
    "lat-intercity-loco": 1, "oc-hst-power-car": 1, "bd-metro-car": 1,             # [E]
    "es-metro-car": 1, "it-metro-car": 1, "pt-metro-car": 1, "me-metro-car": 1, "sea-metro-car": 1,   # [E], six-car trains
}

# Wagons and the locomotives that are no line's train: their railway's freight coupler, by the id's longest prefix. They do
# run together, so the name is plain. By country practice, and the couplers drawn on the models [E for each class].
FREIGHT = {
    "at-": "uic-screw", "ch-": "uic-screw", "ct-": "uic-screw", "de-": "uic-screw", "es-": "uic-screw", "fr-": "uic-screw",
    "ie-": "uic-screw", "it-": "uic-screw", "me-": "uic-screw", "pl-": "uic-screw", "pt-": "uic-screw", "uk-": "uic-screw",
    "fi-": "unilink", "ru-": "sa-3", "ea-1520-": "sa-3",
    "af-": "aar-knuckle", "cn-": "aar-knuckle", "ea-": "aar-knuckle", "in-": "aar-knuckle", "jp-": "aar-knuckle",
    "lat-": "aar-knuckle", "na-": "aar-knuckle", "oc-": "aar-knuckle", "sea-": "aar-knuckle", "us-": "aar-knuckle",
    "at-narrow-": "centre-buffer", "ch-metre-": "centre-buffer", "ng-": "centre-buffer",
}
# core.freight-parts' wagons (#1363), a model for each gauge after no country: the usual coupler of the gauge's freight
# railways [E], as drawn. On 1435 and 1668 mm (no suffix, -1668) buffers and screw couplings; on 1000 and 1067 mm the
# knuckle, as the regions' wagons of those gauges have; on 1600 mm too, as in Brazil and Australia (Ireland has screw couplings).
FREIGHT.update({wagon + suffix: name
                for wagon in ("gas-tank-wagon", "livestock-wagon", "milk-tank-wagon", "parcel-wagon", "rolling-road-wagon", "trailer-wagon")
                for suffix, name in (("", "uic-screw"), ("-1520", "sa-3"), ("-1676", "aar-knuckle"), ("-1600", "aar-knuckle"), ("-1000", "aar-knuckle"), ("-1067", "aar-knuckle"))})


def _match(table, vid):
    """The table's entry for an id: its own, else the longest pattern that fits it; None without one."""
    if vid in table:
        return table[vid]
    fits = [key for key in table if "*" in key and fnmatch.fnmatchcase(vid, key)]
    return table[max(fits, key=len)] if fits else None


def _base(vid):
    return vid[:-3] if vid.endswith("-lh") else vid


def lookup(vid):
    """(coupler name, real units or None) of an id's own entry; None without one."""
    vid = _base(vid)
    entry = _match(COUPLERS, vid)
    if entry is None:
        return None
    return entry[0].replace("*", vid[:-4] if vid.endswith("-end") else vid), entry[1]


def type_of(name):
    """The TYPES entry a coupler name starts with, the longest; None for an unknown name."""
    fits = [t for t in TYPES if name == t or name.startswith(t + "-")]
    return max(fits, key=len) if fits else None


def resolve(vid, role, train_cars=0, declared=""):
    """The coupler a rail vehicle declares, "" for none. `declared` is the generator's own, which must agree. Stops the
    generator for a train, locomotive or wagon with neither a coupler nor a reason to have none."""
    entry = lookup(vid)
    if entry is not None:
        name = entry[0]
    elif role == "tram" or _match(NONE, _base(vid)) is not None:
        name = ""  # street trams: couplers not researched, and the game couples none
    elif role in ("wagon", "locomotive"):
        fits = [p for p in FREIGHT if vid.startswith(p)]
        name = FREIGHT[max(fits, key=len)] if fits else None
    else:
        name = None if train_cars else ""  # a middle car is joined to its unit for good
    if name is None:
        raise SystemExit(f"{vid}: a {role} needs its coupler, or the reason it has none, in Tools/assets/vehicle_couplers.py (#1571)")
    if name and type_of(name) is None:
        raise SystemExit(f"{vid}: {name!r} starts with no coupler type of Tools/assets/vehicle_couplers.py")
    if declared and declared != name:
        raise SystemExit(f"{vid}: the generator says coupler {declared!r}, Tools/assets/vehicle_couplers.py {name!r}")
    return name


def real_units(vid):
    """How many whole units the real class runs coupled, None where not found."""
    entry = lookup(vid)
    return entry[1] if entry is not None else NONE_UNITS.get(_base(vid))


def over_limit():
    """(id, max_units in the file, the real count) of the shipped line units the game couples more of than the real class
    runs (it stops at four). They stay as they are: a saved line that runs more units than its model's limit loses its
    train on loading (#1571)."""
    import glob
    import os
    import tomllib
    packages = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "StreamingAssets", "Packages")
    found = []
    for path in sorted(glob.glob(os.path.join(packages, "*", "assets", "*", "asset.toml"))):
        with open(path, "rb") as f:
            vehicle = tomllib.load(f).get("vehicle", {})
        vid = os.path.basename(os.path.dirname(path))
        real = real_units(vid) if vehicle.get("mode") == "rail" and vehicle.get("role") != "tram" else None
        if real is not None and min(4, vehicle.get("max_units", 1)) > real:
            found.append((vid, vehicle["max_units"], real))
    return found


if __name__ == "__main__":
    for vid, now, real in over_limit():
        print(f"{vid}: max_units {now}, so {min(4, now)} units couple; the real class {real}")
