"""Rail vehicles of core.region-europe-extra (wave 15, #1453): what Europe's own packs lack.

Imported by region_europe.py (no main of its own). Reuses the bodies and figure helpers of
country_vehicles.py and registers every vehicle under the pseudo-country EU.

- 1520 mm (Russia, Ukraine, Belarus, the Baltics, the Caucasus, Central Asia): freight and passenger
  locomotives, a sleeping coach, suburban, regional and high-speed units, a metro car and the wagons;
  the loading gauge is 3.75 x 5.3 m, the power 3 kV DC and 25 kV 50 Hz.
- 1524 mm (Finland, 25 kV), the Nordic 15 kV 16.7 Hz units, the Netherlands (1.5 kV DC), Poland and
  Czechia (3 kV DC) and Ireland (1600 mm, 1.5 kV DC).

Generic designs in the manner of the region's stock: general livery colours, no operator's name or
marks. Sizes and figures are estimates from the types' public specifications; where a figure is a
guess the line says so.
"""

import country_vehicles as cv
from country_vehicles import (
    AC15, AC25, BOXES, BUFFERS, COUPLER, DC15, DC3, DC750, box_loco, covered_wagon, emu, flat_wagon, freight_loco,
    hauled, high_speed, livestock_wagon, metro, open_wagon, hopper_wagon, shunter, stanchion_wagon, tank_wagon, underframe, wagon)
from europe_vehicles import slatted_body

EU = "europe-extra"
cv.COUNTRIES[EU] = ("Europe, further stock", "Rolling stock Europe's country packs lack: 1520 mm and 1524 mm stock for the east and Finland, 3 kV DC units for Poland and Czechia, 1.5 kV DC units for the Netherlands and Ireland, Nordic units, and trams for the east and north.")
cv.ISO[EU] = ""

RUSSIAN, FINNISH, IRISH, STANDARD, METRE = 1520, 1524, 1600, 1435, 1000

# --- 1520 mm: freight locomotives ------------------------------------------------
# Twin-section eight-axle electrics of the VL10 and VL80 kind (about 33 m, 184 to 192 t, 23 to 24 t an
# axle), a twin-section twelve-axle diesel of the 2TE116 kind (276 t) and a six-axle shunter of the TEM2
# kind; the dual-system one is of the newer 2ES6 kind. Lengths, masses and powers are those of the types
# to the nearest tonne; the usual trains, energy figures, prices and dates are estimates.
freight_loco(EU, "ru-freight-electric-dc", "Eight-axle 3 kV DC freight locomotive, 1520 mm",
             "A twin-section eight-axle 3 kV DC locomotive for freight on 1520 mm main lines, with a cab at each end, 100 km/h.",
             box_loco(33.0, 3.1, 4.5, dict(body="livery_green", band="paint_white", front="livery_green"), RUSSIAN, COUPLER,
                      trucks=(2, 2, 2, 2), twin=True, r=0.6),
             speed=100, gauge=RUSSIAN, power=[DC3], kw=5200, mass=184.0, axles=8, per_km=34.0, train=(55, "ru-gondola"), available="1961",
             price=4_500_000)
freight_loco(EU, "ru-freight-electric-ac", "Eight-axle 25 kV freight locomotive, 1520 mm",
             "A twin-section eight-axle 25 kV 50 Hz locomotive for heavy freight on 1520 mm lines, 110 km/h.",
             box_loco(32.4, 3.1, 4.5, dict(body="livery_dark_green", band="yellow_paint", front="livery_dark_green"), RUSSIAN, COUPLER,
                      trucks=(2, 2, 2, 2), twin=True, r=0.6),
             speed=110, gauge=RUSSIAN, power=[AC25], kw=6500, mass=192.0, axles=8, per_km=36.0, train=(60, "ru-covered-wagon"), available="1963",
             price=4_800_000)
freight_loco(EU, "ru-freight-electric-dual", "Dual-system freight locomotive, 1520 mm",
             "An eight-axle two-section locomotive for both 3 kV DC and 25 kV 50 Hz, so a train crosses the border between the systems, 120 km/h.",
             box_loco(34.0, 3.1, 4.5, dict(body="paint_grey", band="livery_orange", front="livery_orange"), RUSSIAN, COUPLER,
                      trucks=(2, 2, 2, 2), twin=True, nose=0.8, r=0.6),
             speed=120, gauge=RUSSIAN, power=[DC3, AC25], kw=8000, mass=200.0, axles=8, per_km=40.0, train=(60, "ru-container-flat"),
             available="2011", price=6_500_000)
freight_loco(EU, "ru-freight-diesel", "Twin-section freight diesel, 1520 mm",
             "A twelve-axle diesel-electric locomotive of two permanently coupled sections for heavy freight where the wires end, 100 km/h.",
             box_loco(36.0, 3.1, 4.9, dict(body="livery_orange", band="paint_black", front="paint_grey"), RUSSIAN, COUPLER,
                      trucks=(3, 3, 3, 3), twin=True, electric=False, r=0.55),
             speed=100, gauge=RUSSIAN, power=[], electric=False, kw=4400, mass=276.0, axles=12, per_km=13.0, train=(55, "ru-tank-wagon"),
             available="1971", price=4_000_000)
freight_loco(EU, "ru-shunter", "Six-axle centre-cab diesel shunter, 1520 mm",
             "A six-axle diesel locomotive with its cab between two hoods, for yards and short trips on 1520 mm lines.",
             shunter(17.2, 3.1, 4.5, dict(body="livery_orange", front="paint_black", band="paint_black"), RUSSIAN, COUPLER, cab="centre",
                     trucks=(3, 3), r=0.5),
             speed=95, gauge=RUSSIAN, power=[], electric=False, kw=880, mass=123.0, axles=6, per_km=5.0, available="1968", acc=0.35,
             price=2_400_000, max_units=2)

# --- 1520 mm: passenger -------------------------------------------------------------
sleeper_liv = dict(body="livery_dark_green", band="paint_white", front="livery_dark_green")
hauled(EU, "ru-intercity-loco-electric", "Six-axle 3 kV DC passenger locomotive, 1520 mm",
       "A six-axle 3 kV DC locomotive for long-distance trains on 1520 mm lines, 160 km/h.",
       "ru-intercity-coach", "Sleeping coach, 1520 mm",
       "A 24.5 m long-distance coach with berths and a coal-fired water boiler's chimney, for trains that run through the night.",
       cars=14, speed=160, gauge=RUSSIAN, power=[DC3], loco_liv=dict(body="livery_light_blue", band="paint_white", front="livery_light_blue"),
       coach_liv=sleeper_liv, L_loco=21.7, W=3.1, H=4.4, L_coach=24.5, coach_H=4.3, coach_W=3.1, coach_seats=54, kw=5100, loco_mass=123.0,
       loco_axles=6, loco_dates=("1966", None), coach_dates=("1960", None), per_km=26.0)
hauled(EU, "ru-intercity-loco-diesel", "Six-axle passenger diesel locomotive, 1520 mm",
       "A six-axle diesel-electric locomotive for long-distance trains on unelectrified 1520 mm lines, 140 km/h.",
       "ru-intercity-coach-diesel", "Sleeping coach, 1520 mm, blue",
       "A 24.5 m long-distance coach with berths, in blue, as hauled by the diesel locomotives.",
       cars=12, speed=140, gauge=RUSSIAN, power=[], electric=False, loco_liv=dict(body="livery_orange", band="paint_black", front="livery_orange"),
       coach_liv=dict(body="paint_navy", band="paint_white"), L_loco=21.0, W=3.1, H=4.5, L_coach=24.5, coach_H=4.3, coach_W=3.1, coach_seats=54,
       kw=2940, loco_mass=135.0, loco_axles=6, per_km=6.0, loco_dates=("1973", None), coach_dates=("1975", None))
emu(EU, "ru-suburban-emu", "Suburban unit car, 3 kV DC, 1520 mm",
    "A 20 m car of a 3 kV DC suburban train with four doors a side and long wooden benches, coupled in eight to ten cars, 130 km/h.",
    cars=8, speed=130, gauge=RUSSIAN, power=[DC3], L=20.0, W=3.4, H=4.3, doors=4, door_w=1.25, floor=1.2, ends=("slope", "slope"), nose=1.2,
    liv=dict(body="livery_cream", band="livery_red", lower="livery_red", front="livery_red"), seats=100, standing=110, available="1962")
emu(EU, "ru-suburban-emu-dual", "Dual-system suburban unit, 1520 mm",
    "A five-car low-floor unit for both 3 kV DC and 25 kV 50 Hz, wide doors, 160 km/h.",
    cars=5, speed=160, gauge=RUSSIAN, power=[DC3, AC25], L=26.0, W=3.4, H=4.1, doors=3, door_w=1.4, floor=0.95, ends=("slope", "slope"), nose=2.2,
    liv=dict(body="paint_white", band="paint_silver", lower="livery_light_blue", front="livery_light_blue"), seats=110, standing=130, available="2011")
emu(EU, "ru-regional-dmu", "Regional diesel railcar, 1520 mm",
    "A two-car diesel railcar for unelectrified 1520 mm regional lines, 120 km/h.",
    cars=2, speed=120, gauge=RUSSIAN, power=[], diesel=True, L=25.0, W=3.3, H=4.2, doors=2, door_w=1.2, ends=("slope", "slope"), nose=1.6,
    liv=dict(body="paint_white", band="livery_green", front="livery_green"), seats=90, standing=60, available="2004")
high_speed(EU, "ru-high-speed", "High-speed train, 1520 mm, 10 cars",
           "A ten-car 250 km/h high-speed multiple unit for the 1520 mm lines, taking both 3 kV DC and 25 kV 50 Hz, wider than the European standard.",
           cars=10, speed=250, gauge=RUSSIAN, power=[DC3, AC25], liv=dict(body="paint_white", band="livery_charcoal", nose="paint_white"),
           L_end=25.5, L_mid=24.2, W=3.27, H=3.95, available="2009")
metro(EU, "ru-metro-car", "Metro car, 1520 mm",
      "A 19 m car of an eight-car metro train on 1520 mm track, four doors a side, 750 V from a third rail.",
      cars=8, speed=90, gauge=RUSSIAN, power=[DC750], L=19.2, W=2.7, H=3.7, doors=4,
      liv=dict(body="paint_silver", band="livery_light_blue", front="paint_silver"), available="1969", standing=150)

# --- 1520 mm: wagons --------------------------------------------------------------
# Four-axle wagons at 23 to 24 t an axle on centre couplers, wider than the UIC ones: the loading gauge
# is 3.75 m; 8-axle tank wagon of 125 t. Sizes, tares and payloads are those of the usual types, rounded.
EAST = dict(body="livery_brown", rim="paint_black")
wagon(EU, "ru-container-flat", "Container flat wagon, 1520 mm", "A four-axle flat wagon for a 40 ft container, on 1520 mm track.",
      flat_wagon(14.6, 3.1, 1.3, RUSSIAN, COUPLER, [(12.19, 2.59, BOXES[0])], r=0.46, spacing=1.85, inset=2.6),
      speed=120, gauge=RUSSIAN, tare=22.0, payload=60.0, kind="container", m3=67.0, loading=20, available="1985", units=60)
wagon(EU, "ru-gondola", "Gondola wagon, 1520 mm", "A four-axle open wagon with high sides for coal, ore, stone and scrap, tipped over at the port or emptied through its doors.",
      open_wagon(13.9, 3.2, 1.3, 3.5, RUSSIAN, COUPLER, dict(body="livery_brown"), stakes=6, inset=2.6, spacing=1.85),
      speed=100, gauge=RUSSIAN, tare=22.0, payload=70.0, kind="bulk", m3=88.0, loading=20, available="1970", units=70, price=70_000)
wagon(EU, "ru-covered-wagon", "Covered wagon, 1520 mm", "A four-axle boxcar with sliding doors for pallets, sacks and grain, on 1520 mm track.",
      covered_wagon(14.7, 3.1, 1.3, 4.5, RUSSIAN, COUPLER, dict(body="livery_maroon", roof="paint_grey"), panels=4, inset=2.6, spacing=1.85),
      speed=100, gauge=RUSSIAN, tare=24.0, payload=68.0, kind="general", m3=120.0, loading=45, available="1965", units=70, price=70_000)
wagon(EU, "ru-tank-wagon", "Tank wagon, 1520 mm", "A four-axle tank wagon of 73 cubic metres for oil products, on 1520 mm track.",
      tank_wagon(12.0, 3.0, 1.2, 1.4, RUSSIAN, COUPLER, dict(body="paint_black", dome="paint_grey"), inset=2.2, spacing=1.85),
      speed=100, gauge=RUSSIAN, tare=23.0, payload=60.0, kind="liquid", m3=73.0, loading=60, available="1960", units=70, price=75_000)
wagon(EU, "ru-grain-hopper", "Covered hopper wagon, 1520 mm", "A four-axle covered hopper for grain, cement and fertiliser, filled through roof hatches.",
      hopper_wagon(14.0, 3.1, 1.2, 4.2, RUSSIAN, COUPLER, dict(body="paint_grey", roof="paint_grey", rim="paint_black"), covered=True, inset=2.4, spacing=1.85),
      speed=100, gauge=RUSSIAN, tare=24.0, payload=68.0, kind="bulk", m3=108.0, loading=30, available="1975", units=70, price=80_000)
wagon(EU, "ru-log-wagon", "Stanchion wagon for logs, 1520 mm", "A four-axle flat wagon with six pairs of stanchions for logs and sawn timber, on 1520 mm track.",
      stanchion_wagon(13.9, 3.1, 1.3, 2.4, 12.5, RUSSIAN, COUPLER, dict(body="livery_maroon"), pairs=6, stacks=3, inset=2.6, spacing=1.85),
      speed=100, gauge=RUSSIAN, tare=22.0, payload=62.0, kind="timber", m3=96.0, loading=40, available="1965", units=60, price=60_000)


def tank_wagon_8(L, W, deck, R, gauge, coupling, liv):
    """An eight-axle tank wagon: two four-axle bogies under one barrel on cradles."""
    def build(m):
        underframe(m, L, W, deck, gauge, coupling, inset=4.2, axles=4, spacing=1.4, r=0.46)
        cy = deck + R + 0.05
        z0, z1 = -L / 2 + 1.0, L / 2 - 1.0
        m.tube(liv["body"], (0, cy, z0), (0, cy, z1), R, R, seg=12)
        for z, s in ((z0, -1), (z1, 1)):
            m.tube(liv["body"], (0, cy, z), (0, cy, z + s * 0.32), R, R * 0.7, seg=12)
        for z in (z0 + 2.5, z1 - 2.5):
            m.box("paint_black", -R * 0.75, R * 0.75, deck, cy - R * 0.55, z - 0.25, z + 0.25)
        m.frustum(liv.get("dome", "paint_grey"), 0, 0, 0.45, 0.42, cy + R - 0.15, cy + R + 0.22, seg=8)
        m.frustum("paint_black", 0, 0, 0.33, 0.33, cy + R + 0.22, cy + R + 0.23, seg=8)  # the manway
        lid = m.child("hinge-x-100", (0.0, cy + R + 0.22, -0.43))  # the dome's lid lifts while the wagon loads (#944)
        lid.frustum(liv.get("dome", "paint_grey"), 0, 0.43, 0.42, 0.42, 0.0, 0.06, seg=8)
        m.box("paint_grey", -0.45, 0.45, cy + R - 0.05, cy + R + 0.03, z0 + 0.6, -0.5)
    return build


wagon(EU, "ru-tank-wagon-8", "Eight-axle tank wagon, 1520 mm", "An eight-axle tank wagon of 140 cubic metres for oil and chemicals, 125 t of payload.",
      tank_wagon_8(21.0, 3.1, 1.25, 1.5, RUSSIAN, COUPLER, dict(body="paint_black", dome="paint_grey")),
      speed=100, gauge=RUSSIAN, tare=46.0, payload=125.0, kind="liquid", m3=140.0, loading=90, axles=8, units=45, available="1975", price=140_000)

# --- 1520 mm: livestock wagons (#1365) -------------------------------------------------
# After the types 11-240 and 11-267 of the album of freight wagons 002I-2006 (meganorm.ru): length over couplers, bogie
# base, width, height, floor height, door, floor area, tare, speed and first year are the album's. What they carry is what
# stands on the floor, not the rated 26.46 and 25 t: 38 m2 at the pens' 375 kg/m2, and the album's 29 cattle at 0.6 t
# (docs/ASSETS.md, "Livestock vehicles"). Prices, loading times, the 11-267's volume and the colours are estimates.
def livestock_wagon_2_deck(m):
    """The 11-240: two decks for sheep or pigs, 10.59 m long inside a frame of 13.87 m. That its feed and water are in a
    closed store at each end is an estimate from the two lengths."""
    L, W, H, floor, inside, end = 14.73, 3.28, 5.13, 1.28, 10.59, 0.63
    underframe(m, L, W, floor - 0.08, RUSSIAN, COUPLER, inset=2.365, spacing=1.85)
    half = inside / 2 + 0.06
    slatted_body(m, W, -half, half, floor, H, dict(body="livery_brown", frame="paint_black", roof="paint_grey"), decks=2, pens=4,
                 animal="sheep", door=(0.0, 2.0))
    for s in (-1, 1):
        z0, z1 = sorted((s * (half + 0.05), s * (L / 2 - end)))
        m.box("livery_brown", -W / 2 + 0.04, W / 2 - 0.04, floor - 0.08, H - 0.1, z0, z1)
        m.taper("paint_grey", W - 0.08, W - 0.38, H - 0.1, H, z0, z1, z0, z1)


wagon(EU, "ru-livestock-wagon", "Double-deck livestock wagon, 1520 mm",
      "A four-axle wagon with two slatted decks for sheep and pigs and stores for feed and water at its ends, on 1520 mm track: 220 sheep, 14 tonnes.",
      livestock_wagon_2_deck,
      speed=120, gauge=RUSSIAN, tare=25.4, payload=14.2, kind="livestock", m3=109.0, loading=60, available="1975", units=40, price=110_000)
wagon(EU, "ru-livestock-wagon-long", "Long cattle wagon, 1520 mm",
      "A 24.7 m four-axle wagon with one slatted deck for 29 cattle, on 1520 mm track, 17 tonnes.",
      livestock_wagon(24.73, 3.25, 1.2, 4.63, RUSSIAN, COUPLER, dict(body="livery_maroon", frame="paint_black", roof="paint_grey"),
                      pens=6, door=1.98, end=0.63, inset=3.865, spacing=1.85),
      speed=120, gauge=RUSSIAN, tare=32.5, payload=17.4, kind="livestock", m3=160.0, loading=45, available="1987", units=30, price=140_000)

# --- Great Britain: the four-wheeled cattle wagon (#1365) ----------------------------------
# The standard cattle wagon of 1949 and after: 18 ft 6 in over headstocks and 11 ft wheelbase (rmweb.co.uk, topic 11970), about
# seven cattle (Science Museum, co205936), built from 1949, and British railways took no more livestock after 1975
# (steve-banks.org, "Cattle traffic"). Seven cattle at 0.6 t. The length over the buffers, the width, the height, the tare,
# the speed and the price are estimates.
wagon(EU, "uk-cattle-wagon", "Cattle wagon, four-wheeled",
      "A short four-wheeled wagon with slatted sides for seven cattle, 4 tonnes, once at the dock of every market town in Britain.",
      livestock_wagon(6.6, 2.6, 1.15, 3.5, STANDARD, BUFFERS, dict(body="livery_brown", frame="paint_black", roof="paint_grey"),
                      pens=2, door=1.4, end=0.63, axles=1, inset=1.625),
      speed=72, gauge=STANDARD, tare=7.0, payload=4.2, kind="livestock", m3=27.0, loading=20, axles=2, available="1949", discontinued="1975", units=50,
      price=45_000)

# --- Finland: 1524 mm, 25 kV ---------------------------------------------------------
emu(EU, "fi-emu", "Commuter unit, 25 kV, 1524 mm", "A four-car 25 kV unit for 1524 mm commuter lines, wide and tall for the Finnish loading gauge, with doors a side for winter coats, 160 km/h.",
    cars=4, speed=160, gauge=FINNISH, power=[AC25], L=26.0, W=3.2, H=4.2, doors=2, door_w=1.4, floor=1.0, ends=("slope", "slope"), nose=2.0,
    liv=dict(body="paint_white", band="livery_green", lower="livery_green", front="livery_green"), seats=80, standing=110, available="1995")
freight_loco(EU, "fi-freight-electric", "Four-axle 25 kV freight locomotive, 1524 mm",
             "A four-axle 25 kV 50 Hz locomotive for freight and passenger trains on 1524 mm lines, 140 km/h.",
             box_loco(19.4, 3.1, 4.3, dict(body="livery_orange", band="paint_black", front="livery_orange"), FINNISH, COUPLER, nose=0.8),
             speed=140, gauge=FINNISH, power=[AC25], kw=6100, mass=88.0, axles=4, per_km=26.0, available="1995", price=4_200_000)

# --- The Nordic countries: 15 kV 16.7 Hz --------------------------------------------------
emu(EU, "nordic-regional-emu", "Regional unit, 15 kV 16.7 Hz", "A three-car regional unit for 15 kV 16.7 Hz, heated and insulated for the winter, 200 km/h.",
    cars=3, speed=200, gauge=STANDARD, power=[AC15], L=24.0, W=3.2, H=4.2, doors=2, door_w=1.3, floor=1.0, ends=("slope", "slope"), nose=2.4,
    liv=dict(body="paint_white", band="livery_dark_green", lower="livery_dark_green", front="livery_dark_green"), seats=75, standing=60, available="2000")
hauled(EU, "nordic-intercity-loco", "Four-axle 15 kV locomotive, Nordic", "A four-axle 15 kV 16.7 Hz locomotive for intercity and freight trains, 160 km/h.",
       "nordic-intercity-coach", "Intercity coach, Nordic", "A 26.4 m intercity coach, heated for the winter.",
       cars=8, speed=160, gauge=STANDARD, power=[AC15], loco_liv=dict(body="livery_dark_green", band="paint_white", front="livery_dark_green"),
       coach_liv=dict(body="paint_white", band="livery_dark_green"), L_loco=15.5, W=3.0, H=4.2, kw=5200, loco_mass=80.0, per_km=22.0,
       loco_dates=("1975", None), coach_dates=("1980", None))

# --- The Netherlands: 1.5 kV DC ----------------------------------------------------------------
emu(EU, "nl-double-deck-emu", "Double-deck unit, 1.5 kV DC", "A four-car double-deck unit for the Dutch 1.5 kV DC lines, 160 km/h.",
    cars=4, speed=160, gauge=STANDARD, power=[DC15], double=True, L=26.4, W=2.88, H=4.3, doors=2, door_w=1.3, seats=130, standing=80, ends=("slope", "slope"), nose=2.4,
    liv=dict(body="livery_cream", band="livery_light_blue", lower="livery_light_blue", front="yellow_paint", band_y=(2.55, 2.7)), empty=55.0, gross=72.0,
    available="1994")
emu(EU, "nl-intercity-emu", "Intercity unit, 1.5 kV DC", "A single-deck intercity unit for 1.5 kV DC, 160 km/h.",
    cars=4, speed=160, gauge=STANDARD, power=[DC15], L=26.0, W=2.95, H=4.0, doors=2, door_w=1.3, ends=("slope", "slope"), nose=2.4,
    liv=dict(body="livery_cream", band="livery_light_blue", lower="livery_light_blue", front="yellow_paint"), seats=70, standing=90, available="2012")

# --- Poland and Czechia: 3 kV DC ---------------------------------------------------------------------
emu(EU, "pl-suburban-emu-3kv", "Suburban unit car, 3 kV DC", "A car of a three-car suburban unit for 3 kV DC, doors to every seating bay, 120 km/h.",
    cars=3, speed=120, gauge=STANDARD, power=[DC3], L=21.0, W=2.95, H=4.2, doors=3, door_w=1.2, floor=1.2, ends=("slope", "slope"), nose=1.2,
    liv=dict(body="livery_light_blue", band="paint_white", lower="paint_white", front="paint_white"), seats=60, standing=120, available="1962")
emu(EU, "cz-double-deck-emu", "Double-deck unit, 3 kV DC and 25 kV", "A three-car double-deck unit for 3 kV DC and 25 kV 50 Hz, for the commuter lines of the Czech and Slovak cities, 140 km/h.",
    cars=3, speed=140, gauge=STANDARD, power=[DC3, AC25], double=True, L=26.0, W=2.9, H=4.6, doors=2, door_w=1.3, seats=140, standing=90, ends=("slope", "slope"), nose=2.4,
    liv=dict(body="paint_white", band="livery_red", lower="livery_red", front="livery_red", band_y=(2.55, 2.7)), empty=55.0, gross=72.0, available="1996")
freight_loco(EU, "pl-freight-electric-3kv", "Six-axle 3 kV DC locomotive", "A six-axle 3 kV DC locomotive for freight and passenger trains, 125 km/h.",
             box_loco(19.2, 2.95, 4.2, dict(body="livery_green", band="yellow_paint", front="livery_green"), STANDARD, BUFFERS, trucks=(3, 3), r=0.6),
             speed=125, gauge=STANDARD, power=[DC3], kw=3000, mass=120.0, axles=6, per_km=22.0, available="1969", price=3_500_000)

# --- Ireland: 1600 mm ---------------------------------------------------------------------------------
IRISH_LIV = dict(body="livery_green", band="paint_white", front="paint_silver")
emu(EU, "ie-commuter-emu", "Commuter unit, 1.5 kV DC, 1600 mm", "A four-car 1.5 kV DC unit for 1600 mm coastal commuter lines, 100 km/h.",
    cars=4, speed=100, gauge=IRISH, power=[DC15], L=20.4, W=2.9, H=3.55, doors=2, door_w=1.4, floor=1.0, ends=("slope", "slope"), nose=1.4,
    liv=dict(body="livery_green", band="paint_white", lower="paint_white", front="paint_white"), seats=60, standing=90, available="1984")
emu(EU, "ie-intercity-dmu", "Intercity diesel railcar, 1600 mm", "A diesel railcar for 1600 mm intercity lines, run as three to six cars, 160 km/h.",
    cars=3, speed=160, gauge=IRISH, power=[], diesel=True, L=23.0, W=2.9, H=3.95, doors=2, door_w=1.2, ends=("slope", "slope"), nose=2.0,
    liv=dict(body="paint_silver", band="livery_green", front="livery_green"), seats=64, standing=30, kind="intercity", available="2003")
freight_loco(EU, "ie-freight-diesel", "Six-axle diesel locomotive, 1600 mm", "A six-axle diesel-electric locomotive for freight and passenger trains on 1600 mm track, 120 km/h.",
             box_loco(18.9, 2.9, 3.85, dict(body="livery_orange", band="paint_black", front="paint_black"), IRISH, BUFFERS, trucks=(3, 3), electric=False, r=0.5),
             speed=120, gauge=IRISH, power=[], electric=False, kw=2400, mass=112.0, axles=6, per_km=7.0, train=(20, "ie-container-flat"),
             available="1994", price=3_000_000)
wagon(EU, "ie-container-flat", "Container flat wagon, 1600 mm", "A four-axle flat wagon for a 40 ft and a 20 ft container, on 1600 mm track.",
      flat_wagon(19.74, 2.9, 1.17, IRISH, BUFFERS, [(12.19, 2.59, BOXES[5]), (6.06, 2.59, BOXES[0])], r=0.46, spacing=1.8),
      speed=100, gauge=IRISH, tare=20.0, payload=60.0, kind="container", m3=85.0, loading=20, available="1990", units=20)
