"""The vehicles of core.region-latin-america (wave 15, issue #968): trains, trams, buses and road vehicles.

Imported by region_latin_america.py, which writes the pack; it has no main of its own.
Everything is generic and drawn in the manner of Latin America's own stock: no operator's name,
livery or logo (TRADEMARKS.md). The rail stock registers through country_vehicles.py's
archetypes (emu, metro, tram, hauled, wagon...), the road vehicles through road() below.
Gauges follow the region: 1600 mm Brazil, 1676 mm Argentina and Chile, metre gauge across the
continent, 1435 mm Mexico, Santiago and the Caribbean (the rules' presets already hold them, #966).
"""

import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import country_vehicles as cv  # noqa: E402
from lowpoly import MATERIALS  # noqa: E402
from europe_vehicles import car, cab, wheels, door, spin_wheel, split, bellows, semi_trailer, heritage_tram, livestock_artic, livestock_rigid  # noqa: E402

LA = "latin-america"
cv.ISO.setdefault(LA, "")

MATERIALS.update({
    "la_turquoise": (0.08, 0.62, 0.66, 0.2, 0.45),
    "la_pink": (0.88, 0.36, 0.56, 0.2, 0.45),
    "la_ochre": (0.84, 0.60, 0.16, 0.2, 0.5),
    "la_green": (0.10, 0.52, 0.28, 0.2, 0.45),
    "la_blue": (0.10, 0.34, 0.70, 0.2, 0.45),
    "la_cream": (0.93, 0.89, 0.74, 0.1, 0.5),
    "la_rust": (0.58, 0.28, 0.14, 0.2, 0.6),
    "la_wood": (0.62, 0.42, 0.22, 0.0, 0.8),
    "la_chrome": (0.82, 0.84, 0.86, 0.9, 0.2),
})

STANDARD, METRE, IRISH, INDIAN = 1435, 1000, 1600, 1676   # the rules' names: standard, metre, irish (Brazil), indian (the southern cone)
AC25, DC3, DC750, DC600 = "25kV 50Hz", "3kV DC", "750V DC", "600V DC"
COUPLER = cv.COUPLER
RUBBER_TYRED = "rubber_tyred"

# =============================================================================
# Rail
# =============================================================================

# Long-distance: a six-axle diesel and its coaches on 1676 mm, as the southern cone runs them.
cv.hauled(LA, "lat-intercity-loco", "Long-distance diesel locomotive, 1676 mm",
          "A six-axle diesel-electric locomotive with a cab at each end for long-distance trains on 1676 mm track, as in Argentina and Chile.",
          "lat-intercity-coach", "Long-distance coach, 1676 mm", "A 24 m long-distance coach with wide windows, reclining seats and a buffet end, for the broad-gauge lines of the southern cone.",
          cars=8, speed=140, gauge=INDIAN, power=[], kind="intercity", electric=False, L_loco=19.5, W=3.1, H=3.9, loco_axles=6, kw=2200,
          loco_mass=114.0, per_km=4.5, loco_liv=dict(body="la_blue", band="paint_white", front="yellow_paint"),
          coach_liv=dict(body="paint_white", band="la_blue", lower="paint_grey", roof="paint_grey"), L_coach=24.0, coach_H=4.1, coach_seats=64,
          loco_dates=("1985", None), coach_dates=("1975", None))

# A Tren Maya-style unit: diesel and electric, standard gauge, 160 km/h, for the Yucatan and other new lines of Mexico.
cv.emu(LA, "lat-bimode-intercity", "Bi-mode intercity unit", "A five-car intercity unit for new standard-gauge lines: diesel-electric where there is no wire, 25 kV under it, 160 km/h, with a raked cab at each end.",
       cars=5, speed=160, gauge=STANDARD, power=[AC25], ends=("slope", "slope"), nose=3.2, floor=1.0, doors=1, door_w=1.1, L=24.5, W=3.1, H=4.2,
       kind="intercity", liv=dict(body="paint_white", band="livery_maroon", front="livery_orange", roof="paint_grey"),
       secondary="diesel", s_km=3.0, s_range=1500, powertrain="dual_mode", seats=76, standing=0, boarding=3.0, empty=50.0, gross=60.0,
       diesel=False, available="2023")

cv.emu(LA, "lat-regional-dmu", "Metre-gauge railcar", "A 20 m diesel railcar for metre-gauge regional lines, as in Brazil, Bolivia and northern Chile, with a cab at each end and a window for every row.",
       cars=2, speed=100, gauge=METRE, power=[], diesel=True, L=20.0, W=2.75, H=3.9, doors=2, door_w=1.0, ends=("flat", "flat"),
       liv=dict(body="la_cream", band="la_green", front="la_green", roof="paint_grey"), seats=56, standing=40, boarding=2.0, available="1995")

cv.emu(LA, "lat-commuter-emu-3kv", "Suburban unit, 3 kV, 1600 mm", "A 4-car unit in stainless steel with a broad coloured band and three wide doors a side, for the 1600 mm suburban lines of São Paulo and Rio under 3 kV wires.",
       cars=8, speed=100, gauge=IRISH, power=[DC3], L=21.0, W=3.15, H=3.55, doors=3, door_w=1.4, ends=("flat", "flat"),
       liv=dict(body="livery_stainless", band="livery_orange", front="livery_charcoal", roof="paint_grey"), seats=64, standing=186, empty=48.0, gross=70.0,
       acc=0.9, kwh_car=3.0, available="1998")

cv.emu(LA, "lat-commuter-emu-25kv", "Suburban unit, 25 kV, 1676 mm", "A 25 kV suburban unit for the broad-gauge lines of Buenos Aires and Santiago, with two wide doors a side and a pantograph, 110 km/h.",
       cars=6, speed=110, gauge=INDIAN, power=[AC25], L=22.0, W=3.15, H=3.55, doors=3, door_w=1.4, ends=("slope", "slope"), nose=1.6,
       liv=dict(body="paint_white", band="la_blue", front="la_blue", roof="paint_grey"), seats=72, standing=148, empty=46.0, gross=66.0, available="2008")

cv.metro(LA, "lat-metro-steel", "Metro car, 1600 mm", "One 22 m car of a six-car steel-wheeled metro on 1600 mm track, 750 V from a third rail, as in São Paulo and Rio.",
         cars=6, speed=90, gauge=IRISH, power=[DC750], L=22.0, W=3.1, H=3.7, doors=4,
         liv=dict(body="livery_stainless", band="la_blue", front="paint_white", roof="paint_grey"), seats=44, standing=206, empty=36.0, gross=62.0, available="1975")

cv.metro(LA, "lat-metro-rubber", "Rubber-tyred metro car", "One 15 m car of a nine-car metro on rubber tyres, steered by guide bars that also carry the 750 V current, as in Mexico City and Santiago.",
         cars=9, speed=80, gauge=STANDARD, power=[DC750], tyres=True, L=15.3, W=2.5, H=3.5, doors=4, running_gear=RUBBER_TYRED,
         liv=dict(body="la_green", band="paint_white", front="la_green", roof="paint_grey"), seats=40, standing=120, acc=1.4, grade=7.0, available="1969")

# Freight: 1600 mm heavy haul, a metre-gauge road diesel and a yard shunter. Mexico's 1435 mm freight is the US stock.
cv.freight_loco(LA, "lat-diesel-heavy", "Heavy-haul diesel, 1600 mm", "A six-axle diesel-electric locomotive of 3 280 kW for ore and grain trains on 1600 mm track, 25 t an axle.",
                cv.hood_loco(20.6, 3.15, 4.25, dict(body="livery_orange", band="paint_black", roof="paint_grey"), IRISH, axles=3),
                speed=80, gauge=IRISH, power=[], electric=False, kw=3280, mass=150.0, axles=6, per_km=8.0, train=(60, "lat-ore-wagon"),
                available="1998", acc=0.15, price=3_000_000, range_km=2000, grade=2.2, turn=90.0)
cv.freight_loco(LA, "lat-diesel-metre", "Metre-gauge road diesel", "A four-axle diesel-electric locomotive for freight on metre-gauge lines, 70 km/h.",
                cv.box_loco(14.0, 2.7, 4.0, dict(body="la_green", band="yellow_paint", front="yellow_paint"), METRE, COUPLER, trucks=(2, 2), electric=False, r=0.46),
                speed=70, gauge=METRE, power=[], electric=False, kw=1800, mass=80.0, axles=4, per_km=4.5, train=(30, "lat-cane-wagon"),
                available="1980", price=2_200_000, grade=3.0, turn=50.0)
cv.freight_loco(LA, "lat-shunter", "Yard shunter, 1600 mm", "A four-axle diesel shunting locomotive with a cab at one end, for yards, ports and mills, 1600 mm.",
                cv.shunter(12.0, 3.0, 4.1, dict(body="yellow_paint", front="paint_black", band="paint_black"), IRISH, COUPLER, r=0.5),
                speed=40, gauge=IRISH, power=[], electric=False, kw=700, mass=88.0, axles=4, per_km=2.8, available="1985", acc=0.4,
                price=1_400_000, max_units=2)

HOP = dict(body="livery_brown", rim="paint_black")
cv.wagon(LA, "lat-covered-hopper", "Covered grain hopper, 1600 mm", "A covered hopper wagon with roof hatches and two chutes for soya, maize and sugar, on 1600 mm track.",
         cv.hopper_wagon(14.5, 3.1, 1.1, 3.85, IRISH, COUPLER, dict(body="paint_grey", roof="paint_grey", rim="paint_black"), covered=True, chutes=2),
         speed=80, gauge=IRISH, tare=23.0, payload=77.0, kind="bulk", m3=100.0, loading=30, available="1985", units=100, price=110_000)
cv.wagon(LA, "lat-ore-wagon", "Ore hopper wagon, 1600 mm", "A four-axle open hopper wagon for iron ore, loaded to the 25 t axle, emptied through doors underneath.",
         cv.hopper_wagon(13.5, 3.1, 1.1, 3.4, IRISH, COUPLER, HOP, chutes=3),
         speed=80, gauge=IRISH, tare=24.0, payload=76.0, kind="bulk", m3=60.0, loading=15, available="1985", units=100, price=105_000)
cv.wagon(LA, "lat-tank-wagon", "Tank wagon, 1600 mm", "A tank wagon for fuels and ethanol on 1600 mm track.",
         cv.tank_wagon(14.0, 3.0, 1.05, 1.4, IRISH, COUPLER, dict(body="paint_white", band="livery_orange", dome="paint_grey")),
         speed=80, gauge=IRISH, tare=24.0, payload=76.0, kind="liquid", m3=90.0, loading=60, available="1975", units=60, price=110_000)
cv.wagon(LA, "lat-container-flat", "Container flat wagon, 1600 mm", "A container flat wagon for two 20 ft boxes or one 40 ft box, on 1600 mm track.",
         cv.flat_wagon(14.8, 3.0, 1.1, IRISH, COUPLER, [(12.19, 2.9, cv.BOXES[0])]),
         speed=80, gauge=IRISH, tare=21.0, payload=60.0, kind="container", m3=76.0, loading=20, available="1990", units=80, price=95_000)
cv.wagon(LA, "lat-gondola", "Open gondola, 1676 mm", "An open gondola with high sides for coal, scrap, sand and steel on 1676 mm track.",
         cv.open_wagon(13.0, 3.2, 1.1, 2.4, INDIAN, COUPLER, dict(body="livery_brown", floor="paint_black"), stakes=8),
         speed=80, gauge=INDIAN, tare=22.0, payload=62.0, kind="general", m3=70.0, loading=40, available="1970", units=80, price=90_000)
cv.wagon(LA, "lat-boxcar", "Boxcar, 1676 mm", "A covered boxcar with a sliding door each side for sacks, pallets and packaged goods on 1676 mm track.",
         cv.covered_wagon(13.0, 3.2, 1.1, 4.1, INDIAN, COUPLER, dict(body="livery_maroon", roof="paint_grey", door="livery_maroon"), door=2.8),
         speed=80, gauge=INDIAN, tare=24.0, payload=56.0, kind="general", m3=100.0, loading=45, available="1965", units=80, price=95_000)
cv.wagon(LA, "lat-cane-wagon", "Sugar-cane wagon, metre gauge", "A high-sided open wagon of slats for cut sugar cane, hauled to the mills on metre-gauge lines in Brazil, Cuba and Colombia.",
         cv.open_wagon(9.0, 2.5, 0.95, 2.6, METRE, COUPLER, dict(body="la_rust"), stakes=9, inset=1.8, r=0.34, spacing=1.5),
         speed=40, gauge=METRE, tare=8.0, payload=20.0, kind="bulk", m3=45.0, loading=30, available="1950", units=40, price=45_000)

# Livestock (#1365). Sourced: a train of 12 cattle wagons with 257 head on average, 21 a wagon, was among the last to the Buenos
# Aires market on 1676 mm in 1990, and the rail traffic in animals ended by 1993 (bichosdecampo.com). No size or weight of a wagon was
# found for either gauge: both are typical ones, their look and every figure an estimate, cattle at 500 kg a head and about 1.6 m2 each.
cv.wagon(LA, "lat-cattle-wagon", "Cattle wagon, 1676 mm", "A slatted cattle wagon with a sliding door each side, 21 steers from the pampas to the markets of the coast.",
         cv.livestock_wagon(13.9, 3.1, 1.15, 3.9, INDIAN, COUPLER, dict(body="livery_maroon", frame="paint_black", roof="paint_grey"), pens=4, end=0.7, inset=2.6),
         speed=80, gauge=INDIAN, tare=19.0, payload=10.5, kind="livestock", m3=95.0, loading=30, available="1900", discontinued="1993", units=50, price=90_000)
cv.wagon(LA, "lat-cattle-wagon-metre", "Cattle wagon, metre gauge", "An open-topped wagon of timber slats for 15 cattle on the metre-gauge lines of the interior, as in Brazil, Bolivia and northern Argentina.",
         cv.livestock_wagon(11.3, 2.6, 1.0, 3.2, METRE, COUPLER, dict(body="la_wood", frame="la_rust"), pens=3, door=1.4, roof=False, end=0.65, inset=2.0, r=0.4, spacing=1.5),
         speed=60, gauge=METRE, tare=12.0, payload=7.5, kind="livestock", m3=50.0, loading=25, available="1910", units=40, price=65_000)

# Trams: a low-floor, an old open-sided bonde, a high-floor light rail.
cv.tram(LA, "lat-low-floor-tram", "Low-floor tram, Latin America", "A 32 m five-section low-floor tram, 750 V, for the city lines of Medellín, Cuenca and Rio.",
        sections=[7.0, 4.5, 9.0, 4.5, 7.0], speed=70, gauge=STANDARD, W=2.65,
        liv=dict(body="paint_white", lower="la_turquoise", front="la_turquoise"), seats=54, standing=170, available="2015")
cv.add(LA, "lat-bonde", "Open-sided heritage tram", "A 9 m two-axle tram with open sides under a wooden roof and a trolley pole, in the manner of the hill-town bondes of Rio, on metre-gauge track.",
       "tram", 30, lambda m: heritage_tram(m, 9.0, 2.2, METRE, "yellow_paint", "la_wood"),
       seats=30, standing=20, wheelchair=0, crew=1, doors=2, boarding=3.0, step_free=False, max_units=2, gauge=METRE, power=(DC600,), kind="tram",
       acc=0.8, brake=0.9, emergency=2.0, power_kw=60, empty=9.0, gross=12.0, axles=4, turn=10.0, grade=10.0, primary="overhead_wire", per_km=1.2,
       price=250_000, life_y=60, life_km=2_000_000, maint_km=0.8, maint_y=12_000, mdbf=15_000, noise=72, available="1900", discontinued="1990")
cv.metro(LA, "lat-light-rail", "Light rail vehicle, Latin America", "A 29 m high-floor articulated light rail vehicle under 750 V wires with doors for platform boarding, as on Mexico City's and Monterrey's lines.",
         cars=2, speed=80, gauge=STANDARD, power=[DC750], third_rail=False, kind="light_rail", L=29.0, W=2.65, H=3.8, doors=4,
         liv=dict(body="paint_white", band="la_green", front="la_green", roof="paint_grey"), seats=60, standing=150, empty=46.0, gross=60.0, axles=6,
         turn=25.0, grade=6.0, price=3_800_000, available="1986", sections=([0.0], [[10.0, 0.0], [0.0, -10.0]]))


# =============================================================================
# Buses
# =============================================================================

def la_bus(m, L, liv, *, W=2.55, H=3.1, floor=0.8, doors=(), side=-1, both=False, double=False, articulated=False, wb=(2.5, 3.2), band_y=(1.25, 2.35)):
    """A bus with a high floor: a rear-engine body, the windscreen at +Z, doors at the given z (kerb side, or both
    sides), an articulated one in two sections hinged at the joint."""
    hl = L / 2
    if articulated:
        joint = hl - 8.0
        bodies = split(m, [joint], [(hl - 2.6, joint + 1.7), (-hl + 2.2,)], cut=0.45)
        zones = [(joint + 0.35, hl), (-hl, joint - 0.35)]
        bellows(m, 1, joint, 0.7, W / 2 - 0.1, floor + 0.1, H - 0.2, rings=7)
    else:
        bodies, zones = [m], [(-hl, hl)]
        axles = [(hl - wb[0], -hl + wb[1])]
    front, rear = bodies[0], bodies[-1]
    for s, (z0, z1) in zip(bodies, zones):
        s.taper(liv["body"], W, W - 0.06, floor, H, z0, z1, z0 + 0.05, z1 - 0.05)
        if liv.get("lower"):
            cv.side_boxes(s, liv["lower"], W, floor, floor + 0.45, z0 + 0.1, z1 - 0.1, proud=0.004)
        if liv.get("roof"):
            s.taper(liv["roof"], W - 0.1, W - 0.3, H, H + 0.12, z0 + 0.1, z1 - 0.1, z0 + 0.3, z1 - 0.3)
    front.box("glass", -W / 2 + 0.12, W / 2 - 0.12, floor + 0.35, H - 0.6, hl - 0.04, hl + 0.02)
    front.box("paint_black", -0.9, 0.9, H - 0.5, H - 0.3, hl - 0.04, hl + 0.03)
    for sx in (-1, 1):
        front.box("trim_white", sx * (W / 2 - 0.3) - 0.12, sx * (W / 2 - 0.3) + 0.12, floor - 0.05, floor + 0.12, hl - 0.02, hl + 0.02)
        rear.box("red_paint", sx * (W / 2 - 0.25) - 0.1, sx * (W / 2 - 0.25) + 0.1, floor + 0.1, floor + 0.3, -hl - 0.02, -hl + 0.02)
    gaps = [(z - 0.75, z + 0.75) for z in doors]
    for s, (z0, z1) in zip(bodies, zones):
        cv.window_row(s, W, z0 + 0.5, z1 - 0.6, floor + band_y[0] - 0.8, floor + band_y[1] - 0.8, gaps, pane=1.4)
    for z in doors:
        owner = front if z > zones[0][0] else rear
        for sx in ((-1, 1) if both else (side,)):
            door(owner, sx * (W / 2 - 0.006), z, 1.1, floor, floor + 2.0)
    if double:
        m.box("glass", -W / 2 + 0.12, W / 2 - 0.12, floor + 2.0 + 0.3, H - 0.5, hl - 0.04, hl + 0.02)
        cv.window_row(m, W, -hl + 0.4, hl - 0.4, 3.3, H - 0.5, [], pane=1.3)
    if articulated:
        wheels(front, W - 0.04, (hl - 2.6, joint + 1.7), 0.5, 0.3)
        wheels(rear, W - 0.04, (-hl + 2.2,), 0.5, 0.3)
    else:
        wheels(m, W - 0.04, axles[0], 0.5, 0.3)


def bus_toml_fig(seats, standing, doors, *, kw, empty, gross, axles=2, turn=11.0, price, per_km=0.40, noise=78, wc=0, step_free=False, boarding=2.5,
                 range_km=500, fuel="diesel", life_y=15, **f):
    fig = dict(seats=seats, standing=standing, wheelchair=wc, doors=doors, boarding=boarding, step_free=step_free, acc=1.1, brake=1.2, emergency=5.0,
               power_kw=kw, empty=empty, gross=gross, axles=axles, turn=turn, grade=14.0, primary=fuel, per_km=per_km, range_km=range_km,
               co2=round(per_km * (2650 if fuel == "diesel" else 2310)), nox=0.6, pm=15, noise=noise, price=price, life_y=life_y, life_km=900_000,
               residual=3, maint_km=0.3, maint_y=2_500, growth=4, mdbf=12_000, age_share=0.4, mode="road", gauge=0)
    fig.update(f)
    return fig


def add_bus(vid, name, desc, build, speed=80, role="bus", side="right", **fig):
    fig = dict(fig, side=side)
    cv.add(LA, vid, name, desc, role, speed, build, **fig)


CITY = dict(body="la_turquoise", lower="paint_white", roof="paint_white")
for _side, _suffix, _label in ((-1, "", ""), (1, "-lh", " (left-hand traffic)")):
    _extra = " Doors on the left, for driving on the left, as in Jamaica, Trinidad, Guyana and Suriname." if _side > 0 else ""
    add_bus("lat-city-bus" + _suffix, "City bus, Latin America" + _label,
            "A 12 m rear-engine city bus with a high floor, two doors and a turnstile, in a bright panel livery, as in Brazil and Central America." + _extra,
            lambda m, s=_side: la_bus(m, 12.0, CITY, doors=(4.2, -2.0), side=s),
            side="left" if _side > 0 else "right",
            **bus_toml_fig(36, 45, 2, kw=210, empty=10.5, gross=17.0, price=190_000, available="1985"))
    add_bus("lat-microbus" + _suffix, "Microbus" + _label,
            "A 6.5 m minibus with a sliding door and a passenger a seat, the combi and microbús that carry much of the region's trips." + _extra,
            lambda m, s=_side: la_bus(m, 6.5, dict(body="paint_white", lower="la_blue", roof="la_blue"), W=2.0, H=2.5, floor=0.5, doors=(1.0,), side=s, wb=(1.0, 1.0), band_y=(1.0, 1.9)),
            side="left" if _side > 0 else "right", speed=90,
            **bus_toml_fig(14, 4, 1, kw=110, empty=2.8, gross=4.6, turn=6.5, price=45_000, per_km=0.14, noise=72, fuel="diesel", boarding=3.0, life_y=10, life_km=500_000))

add_bus("lat-brt-articulated", "BRT articulated bus", "An 18.6 m articulated bus with a high floor and wide doors on both sides, for the dedicated busways of Bogotá, Quito and Lima, boarding from a raised platform at its floor's height.",
        lambda m: la_bus(m, 18.6, dict(body="livery_red", lower="paint_white", roof="paint_white"), W=2.6, H=3.3, floor=0.95, doors=(6.3, 3.7, -4.8), both=True, articulated=True),
        speed=70, **bus_toml_fig(50, 120, 3, kw=270, empty=17.5, gross=28.0, axles=3, turn=12.0, price=480_000, per_km=0.65, noise=76, boarding=1.0, step_free=True, wc=2, available="1998"))
add_bus("lat-colectivo", "Colectivo", "A 9.5 m short-nosed bus with a narrow body and a painted lower band, the colectivo of Buenos Aires, running short and frequent.",
        lambda m: la_bus(m, 9.5, dict(body="la_blue", lower="paint_white", roof="paint_white"), W=2.4, H=2.95, floor=0.75, doors=(2.8, -1.6), wb=(2.0, 2.6)),
        **bus_toml_fig(25, 22, 2, kw=160, empty=7.0, gross=11.5, turn=8.5, price=120_000, per_km=0.32, noise=76, available="1960"))
add_bus("lat-school-bus", "School bus", "A 10 m yellow school bus with a hood and a stop sign that swings out, a seat for each child.",
        lambda m: la_bus(m, 10.0, dict(body="yellow_paint", lower="paint_black", roof="yellow_paint"), W=2.45, H=2.95, floor=0.8, doors=(2.4,), wb=(2.3, 2.9)),
        speed=80, **bus_toml_fig(40, 0, 1, kw=140, empty=6.5, gross=10.5, turn=9.5, price=95_000, per_km=0.28, noise=75, available="1960"))
add_bus("lat-coach-double-deck", "Double-deck intercity coach", "A 14 m double-deck coach with reclining seats, a toilet and a hold, for the long overnight routes of Brazil, Argentina and Chile.",
        lambda m: la_bus(m, 14.0, dict(body="paint_white", lower="la_blue", roof="paint_grey"), W=2.6, H=4.0, floor=1.2, doors=(4.6,), double=True, band_y=(1.0, 2.0)),
        role="coach", speed=100, **bus_toml_fig(52, 0, 1, kw=300, empty=17.0, gross=26.0, axles=3, turn=12.0, price=420_000, per_km=0.40, noise=74, range_km=1000, available="1990", cargo_t=2.0, cargo_m3=12.0))


def chiva(m):
    """The open-sided wooden rural bus of the Andes: painted body, benches under a roof, a rack for the loads."""
    L, W = 8.5, 2.3
    hl = L / 2
    cab(m, W, hl - 2.2, hl, 2.6, "la_ochre", low=0.7)
    m.box("paint_black", -W / 2 + 0.1, W / 2 - 0.1, 0.6, 0.95, -hl, hl - 2.2)
    m.box("la_wood", -W / 2, W / 2, 0.95, 1.35, -hl, hl - 2.3)
    for sx in (-1, 1):
        for k in range(7):
            z = -hl + 0.2 + k * (L - 2.8) / 6
            m.box("la_rust", sx * (W / 2 - 0.05) - 0.04, sx * (W / 2 - 0.05) + 0.04, 1.35, 2.6, z - 0.05, z + 0.05)
        m.box("la_pink", sx * (W / 2 - 0.02) - 0.02, sx * (W / 2 - 0.02) + 0.02, 1.0, 1.3, -hl, hl - 2.3)
    m.box("la_blue", -W / 2 + 0.05, W / 2 - 0.05, 2.6, 2.75, -hl, hl - 2.3)
    m.box("la_wood", -W / 2 + 0.3, W / 2 - 0.3, 2.75, 2.85, -hl + 0.2, hl - 2.5)
    for z in (-2.4, -0.8, 0.8):
        m.box("paint_black", -0.7, 0.7, 2.85, 3.15, z - 0.35, z + 0.35)
    wheels(m, W, (-hl + 1.3, hl - 1.4), 0.46, 0.28)


add_bus("lat-chiva", "Chiva", "An 8.5 m open-sided rural bus of painted wood with benches under a roof and a rack of cargo on top, the chiva of the Colombian and Andean villages.",
        chiva, speed=70, **bus_toml_fig(32, 4, 1, kw=130, empty=5.5, gross=9.0, turn=9.0, price=40_000, per_km=0.30, noise=80, boarding=4.0, available="1940", life_y=30))


# =============================================================================
# Road vehicles
# =============================================================================

def road(vid, name, desc, role, speed, build, *, seats, kw, empty, gross, price, per_km, available, standing=0, crew=1, doors=2, axles=2, turn=5.5,
         fuel="petrol", range_km=700, grade=30.0, acc=2.5, brake=3.0, emergency=8.0, cargo_t=0.0, cargo_m3=0.0, noise=72, nox=0.04, pm=1.2,
         life_y=15, life_km=250_000, maint_km=0.05, maint_y=450, mdbf=50_000, boarding=5.0, side="right", discontinued=None, **f):
    fig = dict(seats=seats, standing=standing, crew=crew, doors=doors, boarding=boarding, power_kw=kw, empty=empty, gross=gross, axles=axles, turn=turn,
               grade=grade, acc=acc, brake=brake, emergency=emergency, primary=fuel, per_km=per_km, range_km=range_km, co2=round(per_km * (2650 if fuel == "diesel" else 2310)),
               nox=nox, pm=pm, noise=noise, price=price, life_y=life_y, life_km=life_km, residual=5, maint_km=maint_km, maint_y=maint_y, growth=6,
               mdbf=mdbf, age_share=0.5, cargo_t=cargo_t, cargo_m3=cargo_m3, mode="road", gauge=0, side=side, available=available, discontinued=discontinued)
    fig.update(f)
    cv.add(LA, vid, name, desc, role, speed, build, **fig)


def skirt(m, W, paint, y0=0.28, y1=0.45, z0=-1.2, z1=1.2):
    for sx in (-1, 1):
        m.box(paint, sx * W / 2 - 0.02, sx * W / 2 + 0.02, y0, y1, z0, z1)


def beetle(m):
    """A small rear-engine car with a rounded body, fenders over each wheel and round headlamps."""
    L, W = 4.05, 1.55
    hl = L / 2
    m.taper("la_turquoise", W - 0.05, W - 0.15, 0.28, 0.82, -hl, hl, -hl + 0.15, hl - 0.2)
    m.ellipsoid("glass", 0, 1.0, -0.15, 0.68, 0.38, 1.0, seg=10, rings=4)
    m.ellipsoid("la_turquoise", 0, 1.14, -0.15, 0.62, 0.3, 0.95, seg=10, rings=3)
    for z in (-hl + 0.78, hl - 0.8):
        for sx in (-1, 1):
            m.box("la_turquoise", sx * (W / 2 - 0.12) - 0.18, sx * (W / 2 - 0.12) + 0.18, 0.55, 0.85, z - 0.48, z + 0.48)
    for sx in (-1, 1):
        m.ellipsoid("trim_white", sx * 0.5, 0.86, hl - 0.05, 0.11, 0.11, 0.07, seg=6, rings=3)
        m.box("red_paint", sx * 0.5 - 0.06, sx * 0.5 + 0.06, 0.7, 0.8, -hl - 0.01, -hl + 0.03)
    m.box("la_chrome", -W / 2 + 0.1, W / 2 - 0.1, 0.36, 0.46, hl - 0.03, hl + 0.06)
    m.box("la_chrome", -W / 2 + 0.1, W / 2 - 0.1, 0.36, 0.46, -hl - 0.06, -hl + 0.03)
    wheels(m, W, (-hl + 0.78, hl - 0.8), 0.29, 0.17)


def suv(m):
    car(m, 4.35, 1.82, 1.68, "paint_grey", "estate")
    skirt(m, 1.82, "paint_black", 0.28, 0.5, -1.7, 1.7)
    for sx in (-1, 1):
        m.box("paint_black", sx * 0.62 - 0.02, sx * 0.62 + 0.02, 1.68, 1.74, -1.3, 0.9)  # roof rails


def pickup(m):
    """A double-cab pickup with an open load bed."""
    L, W = 5.3, 1.85
    hl = L / 2
    m.taper("paint_white", W, W, 0.4, 1.0, -hl, hl, -hl + 0.05, hl - 0.2)
    m.taper("glass", W - 0.1, W - 0.3, 1.0, 1.7, -0.1, hl - 0.9, 0.1, hl - 1.5)
    m.taper("paint_white", W - 0.3, W - 0.34, 1.7, 1.78, 0.1, hl - 1.5, 0.15, hl - 1.55)
    m.box("paint_black", -W / 2 + 0.08, W / 2 - 0.08, 0.95, 1.0, -hl + 0.05, -0.15)   # bed floor
    for sx in (-1, 1):
        m.box("paint_white", sx * (W / 2 - 0.06) - 0.04, sx * (W / 2 - 0.06) + 0.04, 1.0, 1.45, -hl, -0.1)
    m.box("paint_white", -W / 2 + 0.1, W / 2 - 0.1, 1.0, 1.45, -hl + 0.04, -hl + 0.1)
    m.box("paint_white", -W / 2 + 0.1, W / 2 - 0.1, 1.0, 1.55, -0.2, -0.1)
    m.box("trim_white", -W / 2 + 0.1, -W / 2 + 0.3, 0.7, 0.82, hl - 0.03, hl + 0.02)
    m.box("trim_white", W / 2 - 0.3, W / 2 - 0.1, 0.7, 0.82, hl - 0.03, hl + 0.02)
    m.box("red_paint", -W / 2 + 0.08, W / 2 - 0.08, 0.9, 0.97, -hl - 0.02, -hl + 0.02)
    wheels(m, W, (-hl + 1.0, hl - 1.0), 0.38, 0.24)


def classic(m):
    """A 1950s-style long sedan with fins and a chrome bumper: the cars that still run in Havana."""
    car(m, 5.2, 1.95, 1.55, "la_pink", "saloon", roof="paint_white")
    L, W = 5.2, 1.95
    for sx in (-1, 1):
        m.taper("la_pink", 0.14, 0.04, 0.9, 1.15, -L / 2 + 0.05, -L / 2 + 0.9, -L / 2 + 0.05, -L / 2 + 0.7, cx=sx * (W / 2 - 0.1))  # tail fins
    m.box("la_chrome", -W / 2 + 0.05, W / 2 - 0.05, 0.35, 0.5, L / 2 - 0.02, L / 2 + 0.1)
    m.box("la_chrome", -W / 2 + 0.05, W / 2 - 0.05, 0.35, 0.5, -L / 2 - 0.1, -L / 2 + 0.02)
    skirt(m, W, "paint_white", 0.3, 0.55, -1.8, 1.8)


def taxi_sedan(m):
    car(m, 4.5, 1.78, 1.44, "paint_black", "saloon", roof="yellow_paint")
    m.box("yellow_paint", -0.35, 0.35, 1.44, 1.58, -0.4, 0.2)


def taxi_hatch(m):
    car(m, 3.95, 1.68, 1.46, "la_green", "hatch", roof="paint_white")
    skirt(m, 1.68, "paint_white", 0.45, 0.7, -1.2, 1.2)
    m.box("paint_white", -0.3, 0.3, 1.46, 1.6, -0.3, 0.2)


def motorbike(m, step=False):
    r = 0.3
    for z in (-0.65, 0.68):
        spin_wheel(m, "tyre", 0, r, z, r, 0.1 if step else 0.12, seg=12)
    if step:
        m.taper("la_pink", 0.5, 0.4, 0.3, 0.7, -0.62, 0.0, -0.55, -0.05)  # rear body
        m.box("la_pink", -0.18, 0.18, 0.18, 0.32, -0.2, 0.55)  # floorboard
        m.taper("la_pink", 0.3, 0.2, 0.32, 1.0, 0.45, 0.62, 0.5, 0.62)  # leg shield
        m.box("paint_black", -0.17, 0.17, 0.72, 0.8, -0.55, -0.05)
    else:
        m.taper("paint_black", 0.32, 0.28, 0.35, 0.72, -0.35, 0.45, -0.3, 0.35)
        m.taper("la_blue", 0.34, 0.26, 0.72, 0.95, -0.2, 0.5, -0.1, 0.38)
        m.box("paint_black", -0.14, 0.14, 0.78, 0.88, -0.7, -0.2)
    m.beam("steel", (0, r, 0.68), (0, 1.0, 0.5), 0.05)
    m.beam("paint_black", (-0.36, 1.02, 0.48), (0.36, 1.02, 0.48), 0.035)


def mototaxi(m):
    """A three-wheeler with a canopy and a bench behind the driver: the mototaxi of Peru, Colombia and Brazil."""
    r = 0.26
    spin_wheel(m, "tyre", 0, r, 0.85, r, 0.12, seg=10)
    for sx in (-1, 1):
        spin_wheel(m, "tyre", sx * 0.62, r, -0.55, r, 0.14, seg=10)
    m.taper("la_ochre", 1.35, 1.2, 0.28, 0.9, -1.1, 0.55, -1.05, 0.45)
    m.taper("la_ochre", 0.5, 0.35, 0.28, 0.8, 0.55, 1.0, 0.65, 0.95)   # nose
    m.box("glass", -0.55, 0.55, 0.95, 1.55, 0.35, 0.42)
    m.taper("paint_white", 1.45, 1.35, 1.6, 1.72, -1.2, 0.5, -1.15, 0.45)  # canopy roof
    for sx in (-1, 1):
        m.box("paint_black", sx * 0.66 - 0.03, sx * 0.66 + 0.03, 0.9, 1.6, -1.1, -1.0)
        m.box("paint_black", sx * 0.66 - 0.03, sx * 0.66 + 0.03, 0.9, 1.6, 0.35, 0.45)
    m.beam("steel", (0, r, 0.85), (0, 1.0, 0.7), 0.05)
    m.beam("paint_black", (-0.3, 1.02, 0.68), (0.3, 1.02, 0.68), 0.03)


def delivery_van(m):
    L, W, H = 5.2, 1.95, 2.45
    hl = L / 2
    m.taper("paint_white", W, W - 0.06, 0.35, H, -hl, hl - 0.8, -hl + 0.02, hl - 1.1)
    m.taper("paint_white", W, W - 0.1, 0.35, 1.0, hl - 0.8, hl, hl - 0.8, hl - 0.1)
    m.taper("glass", W - 0.1, W - 0.2, 1.0, H - 0.35, hl - 0.8, hl - 0.35, hl - 1.1, hl - 1.05)
    m.box("la_green", -W / 2 - 0.005, W / 2 + 0.005, 0.8, 1.05, -hl + 0.05, hl - 1.4)
    wheels(m, W, (-hl + 1.0, hl - 0.8), 0.33, 0.21)


def kombi(m):
    """A rounded rear-engine microbus: a split window, a two-tone body and a small roof line."""
    L, W, H = 4.5, 1.72, 1.95
    hl = L / 2
    m.taper("la_cream", W, W - 0.1, 0.3, 1.0, -hl, hl, -hl + 0.1, hl - 0.15)
    m.taper("la_cream", W - 0.05, W - 0.2, 1.0, H, -hl + 0.1, hl - 0.1, -hl + 0.2, hl - 0.4)
    m.taper("la_turquoise", W - 0.04, W - 0.04, 0.45, 0.85, -hl + 0.05, hl - 0.05, -hl + 0.08, hl - 0.2)
    m.box("glass", -W / 2 + 0.1, W / 2 - 0.1, 1.2, 1.75, hl - 0.4, hl - 0.28)
    for sx in (-1, 1):
        m.box("glass", sx * (W / 2 - 0.05) - 0.03, sx * (W / 2 - 0.05) + 0.03, 1.2, 1.75, -hl + 0.5, hl - 0.6)
        m.ellipsoid("trim_white", sx * 0.58, 0.62, hl - 0.04, 0.1, 0.1, 0.06, seg=6, rings=3)
    wheels(m, W, (-0.6, 1.2), 0.3, 0.19)


def box_lorry(m):
    L, W = 8.0, 2.4
    hl = L / 2
    cab(m, W, hl - 1.9, hl, 2.7, "la_blue")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.9, -hl + 0.3, hl - 1.9)
    m.box("paint_white", -W / 2, W / 2, 0.95, 3.4, -hl, hl - 2.0)
    m.box("la_blue", -W / 2 - 0.01, W / 2 + 0.01, 1.0, 1.25, -hl, hl - 2.0)
    wheels(m, W, (-hl + 1.6, hl - 1.2), 0.45, 0.26)


def flatbed(m):
    """A rigid truck with a wooden bed and tall removable stake sides, loaded with sacks."""
    L, W = 9.0, 2.45
    hl = L / 2
    cab(m, W, hl - 2.0, hl, 2.8, "livery_maroon")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.9, -hl + 0.3, hl - 2.0)
    m.box("la_wood", -W / 2, W / 2, 0.95, 1.15, -hl, hl - 2.1)
    for sx in (-1, 1):
        for k in range(8):
            z = -hl + 0.15 + k * (L - 2.5) / 7
            m.box("la_wood", sx * (W / 2 - 0.04) - 0.04, sx * (W / 2 - 0.04) + 0.04, 1.15, 2.3, z - 0.05, z + 0.05)
        m.box("la_wood", sx * (W / 2 - 0.04) - 0.03, sx * (W / 2 - 0.04) + 0.03, 1.7, 1.8, -hl, hl - 2.1)
    z0, z1 = -hl + 0.3, hl - 2.5  # sacks, a third of the bed at a time from the front (#944)
    cv.goods_on_deck(m, [[("la_cream", -W / 2 + 0.2, W / 2 - 0.2, 1.15, 2.0, z1 - (z1 - z0) * (k + 1) / 3, z1 - (z1 - z0) * k / 3)] for k in range(3)])
    wheels(m, W, (-hl + 1.8, hl - 1.2, ), 0.46, 0.28)


def artic(m):
    L, W = 16.5, 2.55
    hl = L / 2
    tractor, trailer = semi_trailer(m, hl)
    cab(tractor, W, hl - 2.3, hl, 3.5, "livery_orange")
    tractor.box("paint_grey", -0.5, 0.5, 0.6, 0.98, hl - 6.3, hl - 2.3)
    trailer.box("paint_white", -W / 2, W / 2, 1.2, 4.0, -hl, hl - 3.0)
    for k in range(10):  # curtain-side straps
        z = -hl + 0.5 + k * 1.2
        trailer.box("paint_grey", -W / 2 - 0.01, W / 2 + 0.01, 1.2, 4.0, z - 0.03, z + 0.03)
    trailer.box("paint_grey", -W / 2, W / 2, 1.0, 1.2, -hl, hl - 3.0)
    wheels(tractor, W, (hl - 1.5, hl - 4.6, hl - 5.9), 0.5, 0.3)
    wheels(trailer, W, (-hl + 4.0, -hl + 2.7, -hl + 1.4), 0.5, 0.3)


def bitrem(m):
    """A tractor with two semi-trailers, the second on a fifth wheel at the back of the first: Brazil's bitrem of up to 25 m, hauling grain and sugar."""
    L, W = 25.0, 2.6
    hl = L / 2
    j1, j2 = hl - 5.1, -3.8
    t, a, b = split(m, [j1, j2], [(hl - 1.5, hl - 4.6, hl - 5.9), (-0.4, -1.7, -3.0), (-hl + 3.3, -hl + 2.0, -hl + 0.7)])
    cab(t, W, hl - 2.3, hl, 3.5, "la_green")
    t.box("paint_grey", -0.5, 0.5, 0.6, 0.98, hl - 5.9, hl - 2.3)
    for body, z0, z1 in ((a, -4.0, j1 + 0.2), (b, -hl, j2 + 0.2)):
        body.box("paint_grey", -W / 2, W / 2, 1.0, 1.25, z0, z1)
        body.taper("la_cream", W, W - 0.2, 1.25, 4.0, z0, z1, z0 + 0.2, z1 - 0.2)
        body.box("la_green", -W / 2 - 0.01, W / 2 + 0.01, 1.4, 1.65, z0 + 0.1, z1 - 0.1)
    wheels(a, W, (-0.4, -1.7, -3.0), 0.5, 0.3)
    wheels(b, W, (-hl + 3.3, -hl + 2.0, -hl + 0.7), 0.5, 0.3)
    wheels(t, W, (hl - 1.5, hl - 4.6, hl - 5.9), 0.5, 0.3)


def tanker(m):
    L, W = 10.0, 2.55
    hl = L / 2
    cab(m, W, hl - 2.2, hl, 3.0, "paint_white")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.95, -hl + 0.3, hl - 2.2)
    yc, r = 2.1, 1.1
    m.tube("paint_white", (0, yc, -hl + 0.45), (0, yc, hl - 2.7), r, r, seg=12)
    m.tube("paint_white", (0, yc, -hl + 0.45), (0, yc, -hl + 0.1), r, r * 0.75, seg=12)
    m.tube("paint_white", (0, yc, hl - 2.7), (0, yc, hl - 2.4), r, r * 0.75, seg=12)
    m.box("la_green", -r - 0.01, r + 0.01, yc - 0.2, yc + 0.15, -hl + 0.5, hl - 2.8)
    m.box("paint_orange", -0.2, 0.2, 0.75, 1.05, -hl + 0.02, -hl + 0.06)
    wheels(m, W, (-hl + 2.0, -hl + 3.35, hl - 1.4), 0.5, 0.3)


def refuse(m):
    L, W = 8.5, 2.5
    hl = L / 2
    cab(m, W, hl - 2.1, hl, 2.9, "yellow_paint")
    m.taper("yellow_paint", W, W - 0.3, 0.9, 3.4, -hl + 1.4, hl - 2.3, -hl + 1.5, hl - 2.5)
    m.taper("paint_grey", W, W - 0.2, 0.6, 3.1, -hl, -hl + 1.4, -hl + 0.3, -hl + 1.4)
    wheels(m, W, (-hl + 2.0, hl - 1.3), 0.5, 0.3)


def fire(m):
    L, W = 8.0, 2.5
    hl = L / 2
    cab(m, W, hl - 2.6, hl, 3.0, "red_paint")
    m.box("red_paint", -W / 2, W / 2, 0.7, 3.1, -hl, hl - 2.7)
    for sx in (-1, 1):
        m.box("paint_silver", sx * W / 2 - 0.03, sx * W / 2 + 0.03, 0.9, 2.8, -hl + 0.3, hl - 2.9)
    for x in (-0.45, 0.45):
        m.box("aluminium", x - 0.05, x + 0.05, 3.15, 3.25, -hl - 0.1, hl - 0.6)
    m.box("yellow_paint", -0.8, 0.8, 3.0, 3.12, hl - 0.9, hl - 0.6)
    wheels(m, W, (-hl + 1.9, hl - 1.4), 0.5, 0.3)


def patrol(m):
    """A patrol pickup: white, with a blue band, a light bar and a push bar."""
    pickup(m)
    m.box("blue_paint", -0.7, 0.7, 1.78, 1.9, 0.5, 0.9)
    for sx in (-1, 1):
        m.box("blue_paint", sx * 0.93 - 0.02, sx * 0.93 + 0.02, 0.55, 0.85, -1.5, 1.8)
    m.box("paint_black", -0.7, 0.7, 0.45, 0.9, 2.65, 2.75)


def ambulance(m):
    L, W = 6.2, 2.15
    hl = L / 2
    cab(m, W - 0.1, hl - 1.5, hl, 2.3, "paint_white", low=0.45)
    m.box("paint_white", -W / 2, W / 2, 0.5, 2.7, -hl, hl - 1.5)
    for sx in (-1, 1):
        m.box("red_paint", sx * W / 2 - 0.02, sx * W / 2 + 0.02, 1.2, 1.5, -hl + 0.1, hl - 1.6)
    m.box("blue_paint", -0.8, 0.8, 2.7, 2.8, hl - 1.7, hl - 1.5)
    wheels(m, W, (-hl + 1.3, hl - 0.8), 0.37, 0.23)


def tow(m):
    L, W = 7.0, 2.4
    hl = L / 2
    cab(m, W, hl - 2.0, hl, 2.7, "yellow_paint")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.95, -hl + 0.3, hl - 2.0)
    m.box("paint_black", -W / 2 + 0.1, W / 2 - 0.1, 0.95, 1.1, -hl, hl - 2.1)   # flat bed
    m.beam("paint_black", (0, 1.1, -hl + 0.2), (0, 2.5, -hl + 1.4), 0.12)       # boom
    m.beam("paint_black", (0, 2.5, -hl + 1.4), (0, 1.5, -hl - 0.3), 0.06)
    m.box("yellow_paint", -W / 2, W / 2, 2.3, 2.45, hl - 2.0, hl - 0.9)  # roof lamps
    wheels(m, W, (-hl + 1.6, hl - 1.3), 0.46, 0.27)


CARS = dict(seats=4, doors=2, kw=75, boarding=5.0)
# id, name, description, role, speed, build, figures
road("lat-beetle-car", "Small rear-engine car", "A small rounded rear-engine car with fenders over each wheel, the people's car of Mexico and Brazil from the 1950s to the 2000s.",
     "car", 110, beetle, seats=4, kw=35, empty=0.8, gross=1.2, price=7_000, per_km=0.085, available="1950", discontinued="2004", turn=5.2, noise=76,
     cargo_m3=0.2, life_y=25, life_km=300_000)
road("lat-hatch", "Small flex-fuel hatchback", "A small five-door hatchback with a 1.0 litre flex-fuel engine, the commonest new car in Brazil and Mexico.",
     "car", 160, lambda m: car(m, 3.95, 1.68, 1.5, "livery_orange", "hatch"), seats=4, kw=60, empty=0.98, gross=1.45, price=12_500, per_km=0.07, available="2003",
     cargo_m3=0.3, turn=4.9)
road("lat-saloon", "Compact saloon", "A compact four-door saloon with a separate boot, a common family car and taxi across the region.",
     "car", 180, lambda m: car(m, 4.45, 1.72, 1.44, "paint_silver", "saloon"), seats=5, kw=85, empty=1.1, gross=1.6, price=17_000, per_km=0.075, available="1975",
     cargo_m3=0.45, turn=5.2)
road("lat-suv", "Compact SUV", "A compact five-door SUV with roof rails and plastic cladding, ground clearance for unpaved roads.",
     "car", 180, suv, seats=5, kw=100, empty=1.35, gross=1.95, price=24_000, per_km=0.085, available="2005", cargo_m3=0.5, turn=5.6)
road("lat-pickup", "Double-cab pickup", "A double-cab pickup with a load bed, the work and family vehicle of the farms and small firms of Argentina, Brazil and Colombia.",
     "car", 160, pickup, seats=5, kw=120, empty=1.95, gross=3.1, price=32_000, per_km=0.1, available="1990", fuel="diesel", cargo_t=1.0, cargo_m3=1.2, turn=6.2, grade=40.0,
     nox=0.3, pm=5)
road("lat-classic-sedan", "Classic chrome sedan", "A long 1950s-style sedan with tail fins and chrome bumpers, kept running for seventy years on the streets of Havana.",
     "car", 100, classic, seats=6, kw=100, empty=1.7, gross=2.2, price=14_000, per_km=0.15, available="1950", noise=78, turn=6.2, life_y=70, cargo_m3=0.6, life_km=600_000)
road("lat-taxi-sedan", "Taxi sedan", "A black saloon with a yellow roof and a roof sign, the taxi of Buenos Aires.",
     "taxi", 150, taxi_sedan, seats=4, kw=75, empty=1.1, gross=1.6, price=15_000, per_km=0.075, available="1975", cargo_m3=0.4, life_km=500_000)
road("lat-taxi-hatch", "Taxi hatchback", "A small green-and-white hatchback taxi with a roof sign, as on the streets of Mexico City.",
     "taxi", 130, taxi_hatch, seats=4, kw=55, empty=0.95, gross=1.4, price=11_000, per_km=0.065, available="1990", cargo_m3=0.25, life_km=500_000, turn=4.9)

road("lat-motorbike", "Commuter motorbike", "A 150 cc commuter motorbike, the way much of the region gets to work.",
     "motorcycle", 100, motorbike, seats=2, kw=9, empty=0.12, gross=0.3, price=1_800, per_km=0.03, available="1970", doors=0, axles=2, turn=3.0, grade=25.0,
     boarding=3.0, crew=1, noise=78, life_y=12, life_km=100_000, range_km=300, maint_y=150, cargo_m3=0.05)
road("lat-scooter", "Scooter", "A step-through scooter of 125 cc with a leg shield, for short city trips and deliveries.",
     "motorcycle", 80, lambda m: motorbike(m, step=True), seats=2, kw=7, empty=0.11, gross=0.28, price=1_900, per_km=0.025, available="1990", doors=0, axles=2, turn=3.0,
     grade=20.0, boarding=3.0, noise=74, life_y=12, life_km=80_000, range_km=250, maint_y=150, cargo_m3=0.05)
road("lat-mototaxi", "Mototaxi", "A three-wheeled mototaxi with a canopy and a bench for two passengers, the motorised rickshaw of Peru, Colombia and Brazil.",
     "taxi", 55, mototaxi, seats=3, kw=7, empty=0.3, gross=0.62, price=3_500, per_km=0.035, available="1985", doors=0, axles=3, turn=4.0, grade=15.0, boarding=3.0,
     noise=82, life_y=10, life_km=120_000, range_km=250, maint_y=250, cargo_m3=0.2)

road("lat-delivery-van", "Delivery van", "A panel van for parcels, bread and trades.",
     "van", 140, delivery_van, seats=2, kw=88, empty=1.9, gross=3.0, price=22_000, per_km=0.09, available="1985", fuel="diesel", cargo_t=1.1, cargo_m3=9.0, turn=6.0, nox=0.3, pm=4)
road("lat-kombi-van", "Rear-engine microbus", "A rounded rear-engine microbus with a split windscreen and two-tone paint, run in Brazil and Mexico for half a century as a family bus, a van and a shop.",
     "van", 100, kombi, seats=8, kw=40, empty=1.1, gross=1.9, price=9_000, per_km=0.095, available="1950", discontinued="2014", noise=78, turn=5.6, cargo_t=0.5, cargo_m3=4.0, life_y=40, life_km=400_000)

road("lat-box-lorry", "Box lorry", "A two-axle box lorry of 12 tonnes for city deliveries and distribution.",
     "lorry", 90, box_lorry, seats=2, kw=140, empty=4.5, gross=12.0, price=65_000, per_km=0.26, available="1980", fuel="diesel", cargo_t=7.0, cargo_m3=28.0, turn=8.5, grade=20.0,
     noise=78, doors=2, boarding=4.0, nox=1.0, pm=20, life_km=700_000, life_y=20, maint_km=0.15, maint_y=1500, mdbf=30_000)
road("lat-flatbed", "Stake truck", "A rigid truck with a wooden bed and removable stake sides, loaded with sacks, crates and bricks, the all-purpose truck of the Mexican and Andean roads.",
     "lorry", 85, flatbed, seats=2, kw=160, empty=6.0, gross=16.0, price=60_000, per_km=0.3, available="1960", fuel="diesel", cargo_t=10.0, cargo_m3=30.0, turn=9.0, grade=20.0,
     noise=82, doors=2, boarding=4.0, nox=1.2, pm=25, life_km=800_000, life_y=30, maint_km=0.16, maint_y=1600, mdbf=25_000)
road("lat-artic-lorry", "Articulated lorry, 40 tonnes", "A cab-over tractor unit with a curtain-sided semi-trailer for 28 tonnes of goods, 16.5 m long.",
     "lorry", 90, artic, seats=1, kw=330, empty=14.0, gross=40.0, axles=5, price=130_000, per_km=0.36, available="1985", fuel="diesel", cargo_t=26.0, cargo_m3=85.0, turn=11.0, grade=15.0,
     noise=80, doors=2, boarding=4.0, nox=1.5, pm=30, life_km=1_200_000, life_y=15, maint_km=0.2, maint_y=3000, mdbf=40_000)
road("lat-bitrem", "Bitrem, two trailers", "A tractor and two semi-trailers coupled behind it, 25 m long and 57 tonnes gross, hauling grain, sugar and ethanol on Brazil's highways.",
     "lorry", 80, bitrem, seats=1, kw=380, empty=21.0, gross=57.0, axles=8, price=190_000, per_km=0.46, available="1998", fuel="diesel", cargo_t=36.0, cargo_m3=100.0, turn=16.0, grade=12.0,
     noise=81, doors=2, boarding=4.0, nox=2.0, pm=36, life_km=1_500_000, life_y=15, maint_km=0.25, maint_y=3500, mdbf=40_000)
road("lat-tanker", "Tank lorry", "A three-axle tanker for fuel and ethanol, 26 tonnes.",
     "lorry", 85, tanker, seats=1, kw=250, empty=9.5, gross=26.0, axles=3, price=95_000, per_km=0.32, available="1975", fuel="diesel", cargo_t=16.0, cargo_m3=20.0, cargo_kind="liquid", turn=10.0, grade=18.0,
     noise=80, doors=2, boarding=4.0, nox=1.4, pm=28, life_km=1_000_000, life_y=20, maint_km=0.18, maint_y=2500, mdbf=35_000)
road("lat-refuse-truck", "Refuse lorry", "A two-axle refuse collection lorry with a rear loader, yellow.",
     "refuse", 70, refuse, seats=3, kw=190, empty=9.0, gross=16.0, price=110_000, per_km=0.4, available="1985", fuel="diesel", cargo_t=7.0, cargo_m3=12.0, turn=9.0, grade=15.0,
     noise=80, doors=2, boarding=4.0, nox=1.2, pm=26, life_km=600_000, life_y=12, maint_km=0.25, maint_y=3500, mdbf=20_000)
road("lat-fire-engine", "Fire engine", "A red pumping appliance with a ladder and a tank, for the bomberos.",
     "fire", 90, fire, seats=5, kw=200, empty=9.5, gross=14.0, price=250_000, per_km=0.42, available="1960", fuel="diesel", cargo_t=2.0, cargo_m3=0.0, turn=9.0, grade=18.0,
     noise=82, doors=2, boarding=4.0, nox=1.5, pm=30, life_km=400_000, life_y=25, maint_km=0.3, maint_y=5000, mdbf=20_000)
road("lat-police-car", "Patrol pickup", "A white pickup with a blue band, a light bar and a push bar, as police patrols use in Mexico and Argentina.",
     "police", 150, patrol, seats=5, kw=120, empty=2.0, gross=3.1, price=34_000, per_km=0.1, available="1990", fuel="diesel", cargo_m3=0.8, turn=6.2, grade=40.0, nox=0.3, pm=5,
     life_km=300_000, life_y=10, maint_km=0.08, maint_y=800)
road("lat-ambulance", "Ambulance", "A box-bodied ambulance with a red stripe and a light bar.",
     "ambulance", 130, ambulance, seats=3, kw=110, empty=2.9, gross=4.3, price=75_000, per_km=0.11, available="1980", fuel="diesel", turn=6.8, grade=25.0,
     noise=74, nox=0.3, pm=5, life_km=350_000, life_y=12, maint_km=0.09, maint_y=1000)
road("lat-tow-truck", "Tow truck", "A flatbed tow truck with a boom and roof lamps for breakdowns and works.",
     "other", 90, tow, seats=2, kw=130, empty=5.5, gross=9.0, price=65_000, per_km=0.25, available="1975", fuel="diesel", cargo_t=3.0, cargo_m3=0.0, turn=8.5, grade=18.0,
     noise=78, doors=2, nox=1.0, pm=22, life_km=600_000, life_y=15, maint_km=0.18, maint_y=2000, mdbf=30_000)

# Livestock lorries (#1365), role "other" so that ordinary goods never ride in them. Sourced: a three-axle lorry takes 16 to 18 fat
# cattle and a one-deck semi-trailer about 30; the trailers are 15 to 18 m long, 2.6 m wide and 1.9 m high inside, on two axles
# (comprerural.com). Estimates: the rest, cattle at 500 kg a head and the open top included.
CORRAL = dict(body="la_wood", frame="la_rust")
road("lat-cattle-truck", "Cattle truck", "A three-axle truck with an open-topped body of timber slats and a ramp at its back, the boiadeiro of Brazil's cattle country, 18 head.",
     "other", 80, livestock_rigid(L=11.2, W=2.6, H=3.15, liv=CORRAL, pens=3, floor=1.1, cab_height=2.9, axles=(-5.6 + 1.7, -5.6 + 3.0, 5.6 - 1.4), roof=False,
                                  cab_build=lambda m, W, z0, z1, H: cab(m, W, z0, z1, H, "la_ochre")),
     seats=2, kw=190, empty=9.0, gross=23.0, axles=3, price=80_000, per_km=0.32, available="1965", fuel="diesel", cargo_t=9.0, cargo_m3=43.0, cargo_kind="livestock",
     loading=20, turn=10.5, grade=18.0, acc=1.2, brake=2.0, emergency=6.0, noise=81, doors=2, boarding=4.0, nox=1.2, pm=25, life_km=800_000, life_y=25, maint_km=0.17,
     maint_y=1800, mdbf=30_000)
road("lat-cattle-semi", "Cattle semi-trailer", "A tractor and a long open-topped semi-trailer of slats on two axles, one deck of 30 fat cattle, on the way from the ranch to the frigorífico.",
     "other", 80, livestock_artic(L=18.0, W=2.6, H=3.2, liv=CORRAL, decks=1, pens=5, floor=1.15, cab_height=3.4, front=3.0, kingpin=13.4,
                                  trailer_axles=(-9.0 + 3.4, -9.0 + 2.1), roof=False, cab_build=lambda m, W, z0, z1, H: cab(m, W, z0, z1, H, "la_blue")),
     seats=1, kw=280, empty=15.5, gross=36.0, axles=5, price=130_000, per_km=0.38, available="1980", fuel="diesel", cargo_t=15.0, cargo_m3=75.0, cargo_kind="livestock",
     loading=30, turn=12.5, grade=15.0, acc=0.8, brake=1.8, emergency=5.5, noise=81, doors=2, boarding=4.0, nox=1.5, pm=30, life_km=1_200_000, life_y=15, maint_km=0.2,
     maint_y=3000, mdbf=40_000)
