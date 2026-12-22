"""Chinese production high-speed stock, registered by country_vehicles.py.

Original stylised meshes, MIT. Sources, scope and approximations are recorded
in docs/CHINA_HIGH_SPEED.md. No downloaded meshes, textures or operator logos.
"""

from functools import partial

# ID, display name, cars, speed, service year, end/middle length, width,
# height, cab length, accent. Urban maglev dimensions are representative.
MAGLEVS = [
    ("maglev-shanghai", "Shanghai Transrapid", 5, 430, 2004, 27.196, 24.768, 3.7, 4.2, 5.4, "livery_light_blue"),
    ("maglev-changsha", "Changsha maglev", 3, 100, 2016, 16.9, 15.7, 2.8, 3.6, 1.8, "livery_red"),
    ("maglev-changsha-2", "Changsha maglev 2.0", 3, 140, 2021, 16.9, 15.7, 2.8, 3.6, 2.5, "livery_red"),
    ("maglev-beijing-s1", "Beijing S1 maglev", 6, 100, 2017, 15.3, 14.75, 3.0, 3.6, 1.6, "livery_orange"),
    ("maglev-fenghuang", "Fenghuang maglev", 3, 100, 2022, 16.9, 15.7, 2.8, 3.6, 2.2, "livery_purple"),
    ("maglev-qingyuan", "Qingyuan maglev", 3, 120, 2024, 16.9, 15.7, 2.8, 3.6, 2.7, "livery_turquoise"),
]

# Family: end length, intermediate length, width, body height, nose length,
# nose shoulder width, tip width, tip height, accent. Metres, not scale factors.
FAMILIES = {
    "crh1": (26.95, 26.6, 3.328, 4.04, 3.5, .82, .46, 2.0, "livery_light_blue"),
    "crh1e": (28.25, 26.6, 3.328, 4.04, 4.8, .86, .32, 1.75, "livery_light_blue"),
    "crh1ng": (26.4, 25.85, 3.328, 4.04, 5.2, .88, .25, 1.65, "livery_light_blue"),
    "crh2": (25.7, 25.0, 3.38, 3.7, 5.8, .91, .26, 1.45, "livery_light_blue"),
    "crh2ng": (25.7, 25.0, 3.38, 3.7, 6.4, .87, .22, 1.5, "livery_light_blue"),
    "crh3": (25.675, 24.775, 3.265, 3.89, 5.1, .84, .34, 1.6, "livery_light_blue"),
    "crh3a": (25.65, 25.0, 3.3, 3.89, 5.6, .86, .28, 1.55, "livery_light_blue"),
    "crh5": (27.6, 26.05, 3.2, 4.27, 3.7, .77, .44, 1.9, "livery_light_blue"),
    "crh5e": (27.0, 26.05, 3.3, 4.27, 4.4, .82, .35, 1.8, "livery_light_blue"),
    "crh6": (25.7, 25.0, 3.3, 3.86, 3.8, .83, .4, 1.8, "livery_light_blue"),
    "crh380a": (26.5, 25.0, 3.38, 3.7, 7.6, .94, .17, 1.4, "livery_light_blue"),
    "crh380b": (25.675, 24.775, 3.265, 3.89, 5.8, .86, .29, 1.55, "livery_light_blue"),
    "crh380c": (26.5, 25.0, 3.265, 3.89, 7.1, .90, .20, 1.4, "livery_light_blue"),
    "crh380d": (27.85, 26.6, 3.36, 4.16, 6.6, .78, .23, 1.65, "livery_light_blue"),
    "cr300af": (25.65, 25.0, 3.3, 3.85, 6.0, .90, .24, 1.55, "livery_turquoise"),
    "cr300bf": (27.05, 25.0, 3.36, 4.05, 6.1, .80, .30, 1.7, "livery_turquoise"),
    "cr400af": (27.91, 25.65, 3.36, 4.05, 7.5, .93, .18, 1.45, "livery_red"),
    "cr400bf": (27.089, 25.65, 3.36, 4.05, 6.8, .79, .29, 1.65, "livery_cream"),
}

# Class, family, cars, service speed ceiling, introduction year, interior/style.
# Batch numbers and operator repaints are not separate classes.
ROSTER = [
    ("CRH1A", "crh1", 8, 200, 2007, "seated"),
    ("CRH1B", "crh1", 16, 250, 2009, "seated"),
    ("CRH1E", "crh1e", 16, 250, 2009, "sleeper"),
    ("CRH1A-A", "crh1ng", 8, 250, 2016, "seated"),
    ("CRH1E-NG", "crh1ng", 16, 250, 2017, "sleeper"),
    ("CRH2A", "crh2", 8, 250, 2007, "seated"),
    ("CRH2B", "crh2", 16, 250, 2008, "seated"),
    ("CRH2C", "crh2", 8, 350, 2008, "seated"),
    ("CRH2E", "crh2", 16, 250, 2008, "sleeper"),
    ("CRH2E-NG", "crh2ng", 16, 250, 2017, "berth"),
    ("CRH2G", "crh2ng", 8, 250, 2016, "cold"),
    ("CRH3C", "crh3", 8, 350, 2008, "seated"),
    ("CRH3A", "crh3a", 8, 250, 2017, "seated"),
    ("CRH5A", "crh5", 8, 250, 2007, "seated"),
    ("CRH5G", "crh5", 8, 250, 2016, "cold"),
    ("CRH5H", "crh5", 8, 250, 2017, "cold"),
    ("CRH5E", "crh5e", 16, 250, 2021, "sleeper"),
    ("CRH6A", "crh6", 8, 200, 2013, "intercity"),
    ("CRH6A-A", "crh6", 4, 200, 2020, "intercity"),
    ("CRH380A", "crh380a", 8, 350, 2010, "seated"),
    ("CRH380AL", "crh380a", 16, 350, 2011, "seated"),
    ("CRH380A-MTR", "crh380a", 8, 350, 2018, "cross-border"),
    ("CRH380B", "crh380b", 8, 350, 2011, "seated"),
    ("CRH380BG", "crh380b", 8, 350, 2011, "cold"),
    ("CRH380BL", "crh380b", 16, 350, 2011, "seated"),
    ("CRH380CL", "crh380c", 16, 350, 2013, "seated"),
    ("CRH380D", "crh380d", 8, 350, 2015, "seated"),
    ("CR300AF", "cr300af", 8, 250, 2020, "seated"),
    ("CR300BF", "cr300bf", 8, 250, 2020, "seated"),
]

for family in ("CR400AF", "CR400BF"):
    for suffix, cars, year, style in (
        ("", 8, 2017, "seated"), ("-A", 16, 2018, "seated"),
        ("-B", 17, 2019, "seated"), ("-C", 8, 2019, "smart"),
        ("-G", 8, 2020, "cold"), ("-Z", 8, 2021, "smart"),
        ("-AZ", 16, 2021, "smart"), ("-BZ", 17, 2021, "smart"),
        ("-S", 8, 2024, "smart"), ("-AS", 16, 2025, "smart"),
        ("-BS", 17, 2024, "smart"), ("-X", 8, 2026, "smart"),
    ):
        if family == "CR400AF" and suffix == "-C":
            year = 2020
        ROSTER.append((family + suffix, family.lower(), cars, 350, year, style))
ROSTER += [
    ("CR400AF-AE", "cr400af", 16, 350, 2024, "sleeper"),
    ("CR400AF-EX", "cr400af", 16, 350, 2026, "sleeper"),
    ("CR400BF-GZ", "cr400bf", 8, 350, 2021, "cold-smart"),
    ("CR400BF-GS", "cr400bf", 8, 350, 2024, "cold-smart"),
]

# Real class names above are reference keys only. Public names are deliberately
# generic; keep the internal IDs stable while the art is being reviewed.
DISPLAY_NAMES = {row[0]: f"High-speed unit {i:02d}" for i, row in enumerate(ROSTER, 1)}
DISPLAY_NAMES.update(dict(zip((row[0] for row in MAGLEVS), (
    "Airport maglev", "Urban maglev 100", "Urban maglev 140",
    "Metro maglev", "Scenic maglev", "Regional maglev",
))))


def ring(z, width, bottom, top):
    """Octagonal cross section: flat sides, bevelled shoulder and skirt."""
    w = width / 2
    bevel = min(.24, (top - bottom) * .22)
    return [(-w * .72, bottom, z), (w * .72, bottom, z),
            (w, bottom + bevel, z), (w, top - bevel, z),
            (w * .72, top, z), (-w * .72, top, z),
            (-w, top - bevel, z), (-w, bottom + bevel, z)]


def shell(m, material, a, b):
    m.solid(material, a + b, [tuple(reversed(range(8))), tuple(range(8, 16))]
            + [(i, (i + 1) % 8, (i + 1) % 8 + 8, i + 8) for i in range(8)])


def build(api, family, style, role, m):
    le, lm, width, height, nose, shoulder, tip, tip_y, accent = FAMILIES[family]
    end = role == "end"
    length = le if end else lm
    half = length / 2
    front = half - nose if end else half - .12
    rear = -half + .12
    liv = dict(body="paint_white", band=accent, lower="livery_charcoal")
    # Rounded car shell and underfloor machinery, without a false front gangway.
    shell(m, "paint_white", ring(rear, width, 1.0, height), ring(front, width, 1.0, height))
    m.box("livery_charcoal", -width / 2 + .12, width / 2 - .12, .65, 1.1, rear + .5, front)
    api.side_boxes(m, accent, width + .012, 1.85, 2.02, rear + .12, front)
    m.box("rubber", -.58, .58, 1.2, 3.2, -half, rear + .03)
    if not end:
        m.box("rubber", -.58, .58, 1.2, 3.2, front - .03, half)
    if end:
        sections = [(0, 1, .9, height), (.23, .98, .86, height - .35),
                    (.52, shoulder, .85, tip_y + .8), (.8, shoulder * .65, .95, tip_y + .28),
                    (1, tip, 1.08, tip_y)]
        for a, b in zip(sections, sections[1:]):
            shell(m, "paint_white", ring(front + nose * a[0], width * a[1], a[2], a[3]),
                  ring(front + nose * b[0], width * b[1], b[2], b[3]))
        # Windshield follows the sloping roof; lamps face forward at the nose tip.
        za, zb = front + nose * .07, front + nose * .22
        ya, yb = height - .35 * .07 / .23, height - .35 * .22 / .23
        api.loft(m, "cn_glass", za, width * .67, ya - .06, ya + .02,
                 zb, width * .62, yb - .06, yb + .02)
        api.side_boxes(m, "cn_glass", width + .018, height - 1.0, height - .35, front - .65, front - .08)
        for sx in (-1, 1):
            x = sx * width * tip * .27
            m.box("light_head", x - .065, x + .065, 1.2, min(tip_y - .04, 1.34), half - .015, half + .005)
            m.box("light_tail", x - .04, x + .04, 1.1, 1.17, half - .015, half + .005)
        # Slim accent chevrons on the upper nose, with a different shoulder per family.
        api.loft(m, accent, front + nose * .53, .24, tip_y + .76, tip_y + .79,
                 front + nose * .79, .12, tip_y + .29, tip_y + .32)
    door_zs = [rear + 1.5, front - 1.3]
    if style == "intercity":
        door_zs.insert(1, (rear + front) / 2)
    gaps = [(z - .7, z + .7) for z in door_zs]
    if style == "berth":
        # Two rows of individual berth windows, not a double-deck car body.
        for y in (1.7, 2.7):
            api.window_row(m, width + .018, rear + 2.4, front - 2.3, y, y + .42, gaps, pane=1.8, mat="cn_glass")
    else:
        api.window_row(m, width + .018, rear + 2.4, front - 2.3, 2.15, height - .65, gaps,
                       pane=2.1 if style == "sleeper" else 1.65, mat="cn_glass")
    # This shell uses the full width (the older shared body is 4 cm narrower).
    # Put leaves just outside it so closed doors remain visible.
    api.doors_both_sides(m, width + .03, door_zs, .9, 1.15, 3.1, leaf="paint_white")
    for z in (-half + 4.1, half - (max(4.1, nose * .68) if end else 4.1)):
        api.bogie_at(m, z, 1435, .43, 2.5)
        if "cold" in style:
            api.side_boxes(m, "livery_charcoal", width - .05, .6, 1.05, z - 1.75, z + 1.75)
    # Roof HVAC housings. Pantograph only on its dedicated intermediate car.
    for z in (rear + 5.0, front - 3.6):
        m.box("paint_grey", -.8, .8, height, height + .14, z - 1.1, z + 1.1)
    if role == "pan":
        api.pantograph(m, 0, height, height + .7)
    if "smart" in style:
        m.box("paint_grey", -.22, .22, height, height + .22, front - 1.0, front - .4)


def register(api):
    """Append to the existing CN package; keep its save-compatible generic IDs."""
    api.MATERIALS["cn_glass"] = (.035, .08, .12, .45, .22)
    for name, family, cars, speed, year, style in ROSTER:
        prefix = "cn-" + name.lower()
        display_name = DISPLAY_NAMES[name]
        le, lm, width, height, nose, *_ = FAMILIES[family]
        description = (f"{display_name}, {cars} cars, {speed} km/h; {style} configuration. "
                       "Original low-poly exterior with approximate interior capacity and operating costs.")
        api.high_speed("china", prefix, f"{display_name}, {cars} cars", description,
                       cars=cars, speed=speed, gauge=1435, power=["25kV 50Hz"],
                       liv=dict(body="paint_white"), L_end=le, L_mid=lm, W=width, H=height,
                       nose=nose, seats_end=40, seats_mid=40 if style in ("sleeper", "berth") else 80,
                       available=str(year))
        end, car = api.VEHICLES[-2:]
        pan = dict(car, id=prefix + "-pan", name=f"{display_name}, pantograph car")
        for v, role in ((end, "end"), (car, "car"), (pan, "pan")):
            v["build"] = partial(build, api, family, style, role)
            v["doors"] = 3 if style == "intercity" else 2
            role_name = {"end": "Driving cab", "car": "Intermediate passenger", "pan": "Pantograph"}[role]
            v["description"] = description + f" {role_name} car."
        # Two pantograph vehicles in an eight-car unit; four in long formations.
        formation = [car["id"]] * (cars - 2)
        for i in ((0, cars - 3) if cars <= 8 else (0, 4, cars - 7, cars - 3)):
            formation[i] = pan["id"]
        end["formation"] = tuple(formation)
        end["max_units"] = 2 if cars == 8 else 1
        api.VEHICLES.append(pan)
    register_maglevs(api)


def build_maglev(api, spec, end, m):
    _, _, _, _, _, le, lm, width, height, nose, accent = spec
    half = (le if end else lm) / 2
    rear, front = -half + .12, half - nose if end else half - .12
    shell(m, "paint_white", ring(rear, width, .9, height), ring(front, width, .9, height))
    api.side_boxes(m, accent, width + .012, 1.55, 1.8, rear, front)
    # Split levitation frames wrap around the guideway, leaving an open central
    # channel. Do not reuse rail_car: it would add railway wheels to the model.
    for sx in (-1, 1):
        x = sx * (width / 2 - .24)
        m.box("livery_charcoal", x - .22, x + .22, .18, 1.0, rear + .25, front - .15)
        for i in range(5):
            z = rear + 1.0 + i * (front - rear - 2.0) / 4
            m.box("steel", x - .18, x + .18, .24, .62, z - .48, z + .48)
    m.box("rubber", -.65, .65, 1.1, height - .35, -half, rear + .03)
    if end:
        if nose > 4:
            sections = [(0, 1, .9, height), (.4, .94, .72, height - .9),
                        (.8, .65, .65, 1.85), (1, .4, .78, 1.4)]
            for a, b in zip(sections, sections[1:]):
                shell(m, "paint_white", ring(front + nose * a[0], width * a[1], a[2], a[3]),
                      ring(front + nose * b[0], width * b[1], b[2], b[3]))
            api.loft(m, "cn_glass", front + nose * .08, width * .7, height - .2, height - .16,
                     front + nose * .35, width * .64, height - .8, height - .75)
        else:
            shell(m, accent, ring(front, width, .9, height), ring(half, width * .83, 1.0, height - .55))
            # Dark visor on the sloping cab face.
            api.loft(m, "cn_glass", half - .02, width * .68, 2.0, height - .7,
                     half + .005, width * .68, 2.0, height - .7)
        for sx in (-1, 1):
            x = sx * width * (.12 if nose > 4 else .28)
            m.box("light_head", x - .09, x + .09, 1.12, 1.26, half - .01, half + .01)
    else:
        m.box("rubber", -.65, .65, 1.1, height - .35, front - .03, half)
    zs = [rear + 2.0, front - 1.8]
    gaps = [(z - .85, z + .85) for z in zs]
    api.window_row(m, width + .018, rear + .6, front - .5, 2.0, height - .6, gaps,
                   pane=1.65, mat="cn_glass")
    api.doors_both_sides(m, width + .03, zs, 1.25, 1.05, 3.0, leaf="paint_white")
    m.box("paint_grey", -.75, .75, height, height + .12, -1.5, 1.5)


def register_maglevs(api):
    for spec in MAGLEVS:
        slug, name, cars, speed, year, le, lm, width, height, nose, accent = spec
        name = DISPLAY_NAMES[slug]
        prefix = "cn-" + slug
        description = (f"{name}, {cars} cars; production maglev with a {speed} km/h class ceiling. "
                       "Original low-poly exterior; representative dimensions and estimated game figures.")
        api.maglev("china", prefix + "-end", name, description,
                   cars=cars, speed=speed, liv=dict(body="paint_white"),
                   L=le, W=width, H=height, nose=nose, available=str(year),
                   power=("20kV 50Hz",) if speed > 300 else ("1.5kV DC",),
                   seats=80 if speed > 300 else 32, standing=0 if speed > 300 else 100,
                   middle=prefix + "-car", formation=(prefix + "-car",) * (cars - 2), max_units=1)
        end = api.VEHICLES[-1]
        end["build"] = partial(build_maglev, api, spec, True)
        middle = dict(end, id=prefix + "-car", name=name + ", middle car", cars=0,
                      middle="", formation=(), crew=0, max_units=cars - 2,
                      power=(), primary="none", power_kw=0, acc=0, per_km=0,
                      build=partial(build_maglev, api, spec, False))
        api.VEHICLES.append(middle)
