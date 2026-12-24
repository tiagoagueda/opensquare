"""Boarding data of the shipped passenger vehicles (#1382, #1371): the door-floor height, the doors' clear
width and height, boarding aids, kneeling and, where a car's doors differ, its door groups.

A helper of the vehicle generators (country_vehicles.py, europe_vehicles.py and, through
country_vehicles.vehicle_toml, world_trams.py and guided_trams.py); it writes nothing itself. The keys are
those of docs/ASSETS.md, "[vehicle] boarding" (#1382): integer millimetres; heights above the top of rail for
rail vehicles and above the road for road vehicles, empty vehicle, at the doors.

Sources: the vehicle research on #1346 (comment 36433), which gives every figure below with its source; the
region packs and the Chinese high-speed stock (merge of main, wave 15) were researched for that merge, sources in the comments.
[P] primary (maker or operator data), [S] secondary, [E] estimate. Every passenger vehicle that boards at a
platform or kerb (roles bus, trolleybus, coach, tram, metro, train) must have an entry, or come from a family
whose builder passes its own model figures (the Paris metro types, `board=`): `lines()` stops the generator
otherwise, so a new vehicle cannot ship without boarding data. Car-shuttle wagons (carries_vehicles) are left
out: their passengers stay in their cars.

`step_free` (#1371): the generators keep writing today's flag, the answer old platforms keep until converted
(second gap audit X18); STEP_FREE corrects the wrong ones. Once stops compare platform heights with floor_mm
(#1391, #1393), the flag is only an override for files without floor_mm (decision V2).

Door counts (`doors`, doorways a side) were held back until the dwell fix #1368 (second gap audit X16), so that
dwell times shift once; DOORS_WITH_1368 lists the counts the research found wrong and the real ones, and doors()
applies them (#1368, #1371).
"""

PLATFORM_ROLES = ("bus", "trolleybus", "coach", "tram", "metro", "train")

AIDS = ("none", "ramp", "powered_ramp", "bridge_plate", "lift", "sliding_step", "gap_filler")


def b(floor, width, height, aid="none", kneel=0, sides="", groups=()):
    """One vehicle's boarding: floor, door width and height (mm), aid (a word of AIDS or a tuple of them),
    kneel (mm), sides ("" both, "left" or "right") and door groups ((count, floor, width, height, accessible), ...)."""
    return dict(floor=floor, width=width, height=height, aid=aid, kneel=kneel, sides=sides, groups=groups)


# Buses, trolleybuses, coaches: low-floor city buses kneel and put out a ramp (the heights decision: a bus stop
# checks only a minimum kerb). EU 2001/85/EC: doors at least 650 (single) or 1,200 (double) wide and 1,800 high.
_CITY_BUS = b(320, 1250, 2000, "ramp", 70)      # Citaro entry 320 [P], 3 double doors 1,250 clear [P], kneel ~70 [E]
_TROLLEYBUS = b(330, 1200, 2000, "ramp", 70)    # Trollino 320-340 [S/E], ~1,200 doors [E]
_UK_BUS = b(325, 1200, 2000, "ramp", 80)        # Enviro200/400 325, kneeled 245 [P]; TfL doors >= 1,200 [P]
_COACH = b(370, 900, 1800, "lift")              # Setra entry 370 [P] then steps; doors 900 [P]; coaches need a lift
_TRAM = b(350, 1300, 2000)                      # Urbos / CRRC 350 [P], ~1,300 doors [E]
_HERITAGE_TRAM = b(850, 750, 1900)              # two-axle cars ~850-900 with steps [E]
_METRO = b(1100, 1300, 1900)                    # ~1,100 [E], doors ~1,300 [E]
_INTERCITY_COACH = b(1200, 800, 1900)           # ~1,200 with 3 steps [E], ~800 doors [E]

BOARDING = {
    # --- core.europe-vehicles (europe_vehicles.py) ---
    "city-bus": _CITY_BUS,
    "articulated-bus": _CITY_BUS,                       # Citaro G [P]
    "biarticulated-bus": b(330, 1250, 2000, "ramp", 70),  # ExquiCity 24 330 [P, excerpt]
    "electric-midibus": b(340, 1200, 2000, "ramp", 70),   # e-ATAK 340, 270 kneeling [P]
    "electric-minibus": b(270, 1000, 1900, "powered_ramp"),  # e-JEST 270 [P], electric ramp [P], door ~1,000 [E]
    "autonomous-shuttle": b(350, 1300, 1900, "powered_ramp"),  # ~300-450 [E], built-in ramp [P], 1.3 m drawn
    "trolleybus": _TROLLEYBUS,
    "articulated-trolleybus": _TROLLEYBUS,
    "coach": _COACH,
    "double-deck-coach": _COACH,                        # S 531 DT entry 370 [P]
    "tram": b(320, 1300, 2000),                         # Citadis access 320 [P], double door 1,300 [P]
    "heritage-tram": _HERITAGE_TRAM,
    "hill-tram": _HERITAGE_TRAM,
    "heritage-streetcar": b(850, 1000, 1900),           # PCC / Peter Witt type ~850-900 [E], ~1,000 doors [E]
    "metro-car": b(1100, 1300, 1950),                   # generic ~1,000-1,130 [E]; 1.3 x 1.95 drawn
    "commuter-train-car": b(1150, 1400, 1900),          # generic ~1,100-1,200 [E]; 1.4 m drawn
    "high-speed-coach": b(1250, 900, 1900),             # the role's 1,250 [E]; 0.9 m drawn
    # --- buses of the country packs ---
    "fr-city-bus": _CITY_BUS,
    "fr-articulated-bus": _CITY_BUS,
    "uk-city-bus": _UK_BUS,
    "uk-double-deck-bus": _UK_BUS,
    # --- trams and light rail ---
    "de-tram": b(300, 1300, 2000),                      # Combino 300 [P], Avenio double 1,300 [P]
    "fr-tram": b(325, 1300, 2000),                      # Citadis X05 325 [P, excerpt]
    "es-tram": _TRAM, "it-tram": _TRAM, "pt-tram": _TRAM, "ch-tram": _TRAM, "cn-tram": _TRAM,
    "uk-tram": b(350, 1300, 2061),                      # Flexity Swift 350, doors 1,300 x 2,061 [P]
    "jp-tram": b(330, 1000, 1900),                      # Green Mover Max 330 [S], ~800-1,000 doors [E]
    "us-streetcar": b(350, 1300, 2000),                 # Skoda 10T low section 350 [S]
    "ca-toronto-streetcar": b(355, 1300, 2000, "powered_ramp", sides="right"),  # 350-360 [E], ramp at door 2 [S]
    "tram-train": b(550, 1300, 2000),                   # Karlsruhe "Mittelflur" 550 [S]
    "au-w-class-tram": b(650, 1400, 1900),              # drop centre ~600-700 [E]; 1.4 m sliding doors drawn
    "hk-double-deck-tram": b(750, 800, 1900, sides="left"),  # ~700-800 with steps [E], ~800 doors [E]
    "translohr-ste*": b(250, 1300, 2000),               # ~250 [E], ~1,300 [E]
    "pt-light-metro": b(350, 1300, 2000),               # 100 % low floor, ~350 [E]
    "us-light-rail": b(991, 1300, 2000),                # SD-100 991 [S], high-floor
    "pt-lisbon-two-axle-tram": b(870, 800, 1900),       # high floor ~850-900 with 2 steps [E]; the model's floor too
    # Lisbon 501-510: partly low floor, ~350 at the middle door, ~800+ at the ends [E].
    "pt-lisbon-articulated-tram": b(350, 1300, 2000, groups=((1, 350, 1300, 2000, True), (2, 800, 1000, 1900, False))),
    # --- metros ---
    "de-u-bahn-car": b(1100, 1400, 1900),               # Munich C2 1,100, doors 1,400 [P]
    "it-metro-car": _METRO,                             # Leonardo ~1,100 [S]
    "es-metro-car": _METRO,
    "pt-metro-car": _METRO,
    "jp-subway-car": b(1060, 1300, 1850),               # Ginza 1000 1,060 [S]
    "cn-metro-car": b(1130, 1400, 1900),                # Type A ~1,130 [E], 1,300-1,400 [E]
    "us-subway-car": b(1146, 1270, 1900),               # R160 1,146, doors 50 in [S]
    "uk-tube-car": b(735, 1600, 1800, groups=((2, 735, 1600, 1800, True), (1, 735, 800, 1800, False))),  # 2009 stock ~735 [S]; 2 double doors 1,600 [P] and a single-leaf door 800 [E] (1-2 a side)
    "fr-metro-car": b(1015, 1300, 1900),                # MF 01-like 1,015 [S]
    "fr-rubber-metro": b(1120, 1300, 1900),             # MP 89-like ~1,120 [S]; 1.3 m drawn
    "ch-rubber-metro": b(1050, 1300, 1900),             # Lausanne M2, not found; model 1.05
    "cn-maglev": b(1200, 1100, 1900),                   # level with its own platforms by design; model floor
    "jp-maglev": b(1700, 1100, 1900),                   # boarding bridges [S]; model floor over the track's line
    "fu-vacuum-*": b(830, 1200, 1890),                  # a concept: the model's door sill
    # --- suburban and regional units ---
    "de-s-bahn-emu": b(995, 1400, 1900),                # DB 423 entrance 995 [S]; 1.4 m drawn
    "de-s-bahn-third-rail": b(1000, 1300, 1900),        # 481/483 1,000, doors 1,300 [P]
    "de-double-deck-regional": b(600, 1300, 2000),      # Twindexx low entry 600 [S]
    "ch-double-deck-commuter": b(500, 1400, 2000, "sliding_step"),  # KISS entrance 500, doors 1,400, headroom 2,000 [P]
    "ch-intercity-double-deck": b(550, 1300, 2000, "gap_filler"),   # IC2000 entrance 550, level with gap bridging [S]
    "it-double-deck-regional": b(620, 1500, 2000, "sliding_step"),  # Rock ~600-650 [E], 1,500 [S], movable step [P]
    "it-regional-emu": b(600, 1300, 1900),              # Pop ~600-620 [E], 1,300 [P]
    "fr-regional-bimode": b(600, 1300, 1900, "gap_filler"),  # Régiolis ~600 [E], gap filler [S]
    "fr-suburban-double-deck": b(980, 1950, 2000),      # Paris vestibules ~970-1,000 [E]; 1.95 m drawn
    # RER NG end cars: 970, the first door 1,300 and the other 1,950 [S]; gap fillers behind the cabs [S].
    "fr-rer-ng-6": b(970, 1950, 2000, "gap_filler", groups=((1, 970, 1300, 2000, True), (1, 970, 1950, 2000, False))),
    "fr-rer-ng-7": b(970, 1950, 2000, "gap_filler", groups=((1, 970, 1300, 2000, True), (1, 970, 1950, 2000, False))),
    "fr-rer-ng-motor": b(1000, 1950, 2000, "sliding_step"),    # intermediate cars 1,000, movable steps [S]
    "fr-rer-ng-trailer": b(1000, 1950, 2000, "sliding_step"),
    "pt-suburban-emu": b(1150, 1300, 1900),             # CP 2300/2400 ~1,100-1,200 [E], 1,300 [S]
    "pt-riverside-emu": b(1261, 900, 1900),             # CP 3150 1,261 [S], doors 900 [S]
    "pt-articulated-emu*": b(1150, 1400, 2000, "sliding_step"),  # CP 3400 not found (model 1.15), retractable step [S]
    "pt-double-deck-emu": b(1010, 1300, 2000, "sliding_step"),   # CP 3500 vestibule 1,010, folding step [S], 1,300
    "pt-double-deck-emu-car": b(1010, 1800, 2000, "sliding_step"),  # its middle cars' 1,800 doors [S]
    "pt-regional-dmu": b(1150, 1300, 1900),             # CP 0450/0600 ~1,100-1,200 [E]
    "es-commuter-emu": b(1150, 1300, 1900, "sliding_step"),  # Civia 1,150 but the low car 680 [S]; footboard
    "es-metre-gauge-emu": b(1050, 1300, 1900),          # FEVE 3500 ~1,000-1,100 [E]
    "es-metre-gauge-unit": b(600, 1300, 1900),          # 3600, partly low ~600 [E]
    "es-regional-dmu": b(1100, 1200, 1900),             # Renfe 599 ~1,100 [E], 1,200 [S]
    "ch-metre-gauge-unit": b(430, 1300, 1900),          # Allegra low 407-480, Komet 415 [P/S]
    "ch-rack-*": b(1100, 800, 1850),                    # stepped floors [P]; Pilatus doors 650-850 [P]
    "at-rack-*": b(1100, 800, 1850),
    "uk-third-rail-emu": b(1150, 1500, 1900),           # 377 ~1,150 [E], 1,500 doors [P]
    "uk-dual-voltage-emu": b(1100, 1500, 1900),         # Class 700 1,100, opening 1,500 [P]
    "uk-regional-dmu": b(1170, 800, 1900),              # 158 ~1,150-1,200 [E], 780-835 doors [P]
    "uk-slam-door-emu": b(1220, 650, 1850),             # Mk 1 ~1,200-1,250 [E], hinged ~600-650 [E]
    "cn-suburban-emu": b(1100, 1300, 1900),             # CRH6 not found; model floor
    "jp-commuter-emu": b(1130, 1300, 1850),             # E233 1,130, doors 1,300 [S]
    "jp-commuter-emu-painted": b(1200, 1300, 1850),     # 201 1,200 [S]
    "jp-regional-dmu": b(1130, 1300, 1850),             # KiHa E130 1,130, doors 1,300 [S]
    "jp-limited-express": b(1150, 1000, 1850),          # model floor; 1.0 m drawn
    "us-commuter-emu": b(1295, 1270, 1900),             # M7 1,295 at 1,219 high platforms [S]; the model's floor too
    "us-bilevel-coach": b(460, 1300, 1900),             # lower floor ~460 [S]
    # --- intercity and hauled stock ---
    "de-intercity-coach": b(1220, 750, 1900),           # Bpmz ~1,200-1,250 [E], 700-800 [E]
    "fr-intercity-coach": _INTERCITY_COACH,
    "pt-intercity-coach": _INTERCITY_COACH,
    "es-intercity-coach": _INTERCITY_COACH,
    "es-intercity-coach-standard": _INTERCITY_COACH,
    "it-intercity-coach": b(1060, 800, 1900),           # UIC-Z1 1,060 [S]
    "cn-intercity-coach": b(1150, 800, 1900),           # 25G/25T not found; model floor
    "us-intercity-coach": b(500, 1000, 1900),           # Superliner lower level ~500 [E]
    "ct-hgv-club-car": b(1200, 900, 1900),              # model floor, 0.9 m drawn
    # --- high speed ---
    "de-high-speed-*": b(1250, 900, 1900),              # ICE 3 1,250 [S]
    "es-high-speed-*": b(1265, 900, 1900),              # S-103 1,265 [S]
    "pt-high-speed-*": b(1265, 900, 1900),
    "es-variable-gauge-*": b(760, 900, 1900),           # Talgo 760, continuous [S]
    "it-high-speed-*": b(1240, 900, 1900),              # Frecciarossa 1000 1,240 [S], 900 doors [P]
    "fr-high-speed-car": b(1050, 900, 1900),            # Duplex vestibule ~1,000-1,100 [E]
    "uk-intercity-bimode-*": b(1190, 900, 1900),        # Class 800 ~1,190 [E]
    "uk-high-speed-emu": b(1235, 1120, 1900),           # Class 395 1,235, ~1,118 doors [S]
    "us-high-speed-*": b(1295, 900, 1900),              # Acela ~1,295 [E], high platforms only [S]
    "cn-high-speed-*": b(1250, 950, 1900),              # CR400AF 1,250 [S], ~900-1,000 [E]
    "jp-shinkansen-*": b(1300, 975, 1900),              # E5 1,300, doors 975 [S]
    "pt-tilting-emu*": b(1040, 800, 1900),              # Alfa Pendular interior 843 / 1,044 [S, unclear], 800 doors [S]
    "ct-class373-*": b(1200, 800, 1900),                # ~1,200 [E], >= 800 [P]
    "ct-class374*": b(1250, 900, 1900),                 # Velaro ~1,250 [E]
    # --- Chinese production high speed and maglevs (china_high_speed.py) ---
    # China's high-speed platforms are 1,250 [P]. The sets' doors are plug doors; no height found, 1,900 [E] (generic
    # coach plug doors 1,900, EN 14752 >= 1,850 [S]).
    "cn-cr400af*": b(1250, 900, 1900),                  # CR400AF 1,250 [S]; doors 800 and 900 clear [S, door paper]
    "cn-cr400bf*": b(1250, 900, 1900),                  # the standard EMU's floor and doors [E]
    "cn-cr300af*": b(1250, 900, 1900),                  # derived from CR400AF [E]
    "cn-cr300bf*": b(1250, 900, 1900),
    "cn-crh380b*": b(1260, 900, 1900),                  # CRH380B/BG/BL 1,260 [S]; Velaro doors ~900 [E]
    "cn-crh380cl*": b(1260, 900, 1900),                 # the CRH380B body [E]
    "cn-crh3*": b(1260, 900, 1900),                     # CRH3C/3A, Velaro CN body as CRH380B [E]
    "cn-crh380d*": b(1260, 900, 1900),                  # Zefiro 380 not found [E]
    "cn-crh380a*": b(1300, 900, 1900),                  # CRH2-derived; CRH2's 1,300 [E], ~800-1,000 doors [E]
    "cn-crh2*": b(1300, 900, 1900),                     # CRH2 1,300 at the doors [S, forum]; E2-type doors [E]
    "cn-crh1*": b(1200, 1000, 1900, "sliding_step"),    # Regina-derived, 500-1,200 platforms, footboard [S]; ~1,200 [E]
    "cn-crh1a-a*": b(1250, 900, 1900),                  # new-generation CRH1: 2 doors a side, 1,250 platforms [S/E]
    "cn-crh1e-ng*": b(1250, 900, 1900),
    "cn-crh5*": b(1270, 800, 1900, "sliding_step"),     # Pendolino-derived, 500-1,200 platforms [S]; floor, step [E]
    "cn-crh6*": b(1260, 1100, 1900),                    # CRH6A doors 1,100 [P]; CRH6F-A floor 1,260 [P]
    # Maglevs: floors over the guideway datum, level with their own platforms. Medium-low-speed lines follow CJ/T 375
    # (floor <= 950, doors >= 1,300 x 1,800 [P]); CRRC Zhuzhou's car 880 [S].
    "cn-maglev-changsha*": b(880, 1300, 1800),          # Changsha express and 2.0: the Zhuzhou car [S], doors [P min]
    "cn-maglev-fenghuang*": b(880, 1300, 1800),         # Zhuzhou car [E]
    "cn-maglev-qingyuan*": b(880, 1300, 1800),          # Zhuzhou car [E]
    "cn-maglev-beijing-s1*": b(950, 1300, 1800),        # Tangshan car not found; the standard's 950 [E]
    "cn-maglev-shanghai*": b(1200, 1100, 1900),         # TR08 not found; as cn-maglev, the model floor [E]
    # --- Sub-Saharan Africa (region_africa.py) ---
    # Road vehicles with steps give their first step, as `coach` does; the saloon floor is in the comment.
    "af-airport-express-emu": b(1150, 1300, 1900),      # Gautrain Electrostar, level boarding [S]; 377's ~1,150 [E]
    "af-sgr-intercity-emu": b(1250, 1000, 1900),        # Tanzania SGR Rotem EMU not found [E]
    "af-metrorail-emu": b(1100, 1400, 1950),            # X'Trapolis Mega 1,100, platforms 1,070 [S]; doors [E]
    "af-suburban-dmu-metre": b(1100, 900, 1900),        # Nairobi commuter DMU, hinged leaves [E]
    "af-regional-dmu-cape": b(1100, 800, 1900),         # Cape-gauge railcar [E]
    "af-cape-coach": b(1150, 750, 1900),                # Shosholoza Meyl coach, fixed steps [E]
    "af-sgr-coach": b(1250, 800, 1900),                 # Madaraka Express 25-type coach [E]
    "af-light-rail": b(350, 1300, 2000),                # Addis Ababa CNR 70 % low floor, entrance 350 [S]; doors [E]
    "af-low-floor-tram": _TRAM,
    "af-classic-tram": _HERITAGE_TRAM,                  # Johannesburg/Durban two-axle cars [E]
    "af-city-bus": b(400, 1100, 1900),                  # high-floor city bus: first step ~400, saloon ~900 [E]
    "af-brt-articulated": b(900, 1250, 2000),           # DART: floor level with the stations, gap < 120 [P]; 900 [E]
    "af-coach": b(380, 750, 1900),                      # first step ~380, saloon ~1,300 [E]; no lift
    "af-matatu": b(400, 700, 1800),                     # Isuzu NQR 33-seater: first step ~400, floor ~900 [E]
    "af-minibus-taxi": b(400, 1000, 1300),              # Quantum: step ~400 [E]; sliding door ~1,300-1,600 high [E]
    # --- South Asia (region_south_asia.py); Indian high-level platforms 760-840 [P IRSOD] ---
    "in-bullet-*": b(1300, 975, 1900),                  # E5 Shinkansen for Mumbai-Ahmedabad, as jp-shinkansen [S]
    "in-semi-hs-*": b(1320, 1000, 1900, "sliding_step"),  # Vande Bharat 1,320 [S], retractable footsteps [S]; ~1,000 [E]
    "in-suburban-emu": b(1225, 1400, 1900),             # Mumbai Siemens 1,220, Bombardier 1,230 [S]; doors >= 1,400 [S]
    "in-memu": b(1120, 1000, 1900),                     # MEMU ~1,100-1,150 [E], doors >= 800 [S]
    "in-demu": b(1150, 900, 1900),                      # DEMU [E]
    "in-express-coach": b(1320, 750, 1850),             # LHB 1,320 [S]; ~750 doors [E]
    "in-hill-coach": b(800, 650, 1750),                 # 762 mm hill coach [E]; the model's floor
    "in-metro-car": b(1130, 1400, 1900),                # Delhi Metro 1,130 [S]; doors [E]
    "bd-metro-car": b(1100, 1300, 1850),                # Dhaka MRT-6 (1,500 V overhead) not found [E]
    "in-light-rail": b(920, 1500, 1900),                # high-floor LRV after Manila LRT-1 Rotem: 920, 1,500 x 1,900 [S]
    "in-low-floor-tram": b(330, 1300, 2000),            # Citadis X05-class 325-342 [S]; doors [E]
    "in-classic-tram": b(850, 750, 1850),               # Kolkata car with two steps [E]
    "in-ac-low-floor-bus": b(400, 1200, 1900, "ramp", 50),  # Starbus EV 400 [P]; doors, kneel [E]
    "in-brt-bus": b(900, 1200, 1900),                   # Janmarg BRT bus 900-940, level with its stations [S]; doors [E]
    "in-city-bus": b(400, 900, 1800),                   # standard floor: saloon 900 [P], first step ~400 [E]
    "in-midibus": b(400, 800, 1800),                    # Starbus 9 m [E]
    "in-school-bus": b(400, 700, 1800),                 # [E], saloon ~950-1,000
    "in-double-decker": b(450, 1000, 1800),             # open rear platform ~450 [E]
    "in-shared-minibus": b(400, 800, 1700),             # Winger floor 495 [S], so a step ~400 [E]; door [E]
    "in-sleeper-coach": b(380, 700, 1800),              # first step ~380, saloon 1,200-1,400 [E]
    # --- Latin America (region_latin_america_vehicles.py) ---
    "lat-bimode-intercity": b(1185, 1100, 1900),        # Tren Maya X'Trapolis 1,185 [S]; doors [E]
    "lat-commuter-emu-3kv": b(1335, 1300, 1900),        # CPTM 9500 1,335, 8000 1,330 [S]; doors [E]
    "lat-commuter-emu-25kv": b(1100, 1300, 1900),       # Roca CSR EMU [E]
    "lat-intercity-coach": b(1150, 850, 1900),          # Trenes Argentinos CRRC coach [E]
    "lat-regional-dmu": b(1100, 900, 1900),             # metre-gauge railcar [E]
    "lat-metro-steel": b(1105, 1300, 1900),             # São Paulo Metro 1,105, level [S]; doors [E]
    "lat-metro-rubber": b(1140, 1295, 1900),            # MP-68 1,140 [S]; MR-63-type doors [E]
    "lat-light-rail": b(1000, 1300, 1950),              # Tren Ligero / Metrorrey high floor [E]
    "lat-low-floor-tram": b(320, 1300, 2000),           # Cuenca Citadis 302, as `tram` [P]
    "lat-bonde": b(780, 700, 1800),                     # Santa Teresa open car, running board ~350 [E]
    "lat-city-bus": b(400, 1100, 1900, "lift"),         # first step <= 400 [P NBR 15570], saloon ~950 [E]; 1,100 [S], lift [S]
    "lat-colectivo": b(400, 800, 1900, "ramp", 50),     # Decreto 467/98: low floor <= 400, kneel >= 50 [P]; doors [E]
    "lat-microbus": b(400, 1085, 1580),                 # Urvan NV350 door 1,085 x 1,580 [P]; step [E]
    "lat-school-bus": b(300, 686, 1981),                # Blue Bird Vision: door 27 x 78 in [P], first step 10-14 in [P]
    "lat-coach-double-deck": b(450, 800, 1900, "lift"),  # Paradiso 1800 DD: first step ~450 [E], lift [S]
    "lat-brt-articulated": b(950, 1120, 1900),          # TransMilenio 900-1,000, level with stations [S]; 1,120 [S]
    "lat-chiva": b(450, 700, 1700),                     # running board ~450, floor ~1,000 [E]
    # --- Middle East and North Africa (region_middle_east.py) ---
    "me-hs-*": b(1050, 900, 1900),                      # Al Boraq Euroduplex, as fr-high-speed-car [E]
    "me-intercity-emu": b(1100, 1100, 1900),            # [E]
    "me-commuter-dd": b(600, 1300, 2000),               # Israel Twindexx Vario entrance 600 [S]
    "me-commuter-emu": b(1000, 1300, 1900),             # Z2M / FLIRT [E]
    "me-dmu": b(1100, 1200, 1900),                      # [E]
    "me-intercity-coach": _INTERCITY_COACH,
    "me-sleeper-coach": _INTERCITY_COACH,               # Watania sleeper [E]
    "me-metro-car": _METRO,                             # Cairo / Tehran [E]
    "me-metro-driverless": b(1130, 1400, 1900),         # Riyadh Inspiro 1,130, doors 1,400 [P]
    "me-tram-lowfloor": b(320, 1300, 2000),             # Casablanca Citadis 302, as `tram` [P]
    "me-tram-lightrail": b(320, 1300, 2000),            # Jerusalem Citadis 302 [P]
    "me-tram-classic": _HERITAGE_TRAM,                  # Alexandria two-axle car [E]
    "me-city-bus": _CITY_BUS,                           # Citaro / Lion's City [P]
    "me-articulated-bus": _CITY_BUS,
    "me-midibus": b(340, 1200, 2000, "ramp", 70),       # Karsan Atak, as electric-midibus [P]
    "me-brt-bus": b(900, 1250, 2000),                   # high-floor BRT, level with its stations [E]
    "me-coach": b(380, 750, 1900),                      # first step ~380, saloon ~1,300 [E]; no lift
    "me-microbus": b(400, 1000, 1300),                  # HiAce / H-1: step ~400 [E]; door as af-minibus-taxi
    # --- Oceania (region_oceania.py) ---
    "oc-dd-suburban-emu": b(1150, 1250, 1900),          # Sydney Waratah: sources give 1,270 and ~1,000 [S]; [E]
    "oc-broad-gauge-emu": b(1185, 1300, 1900),          # Melbourne X'Trapolis 100 1,185 [S]; doors [E]
    "oc-cape-ac-emu": b(1100, 1300, 1900, "ramp"),      # Auckland AM 1,100 (low car 750) [S]; IMU160 doors 1,274 [P]
    "oc-cape-railcar": b(1150, 800, 1850, "ramp"),      # [E], portable ramp
    "oc-regional-railcar": b(1100, 1000, 1900, "ramp"),  # Xplorer / Endeavour [E]
    "oc-driverless-metro": b(1150, 1600, 1950),         # Sydney Metro Metropolis 1,150 [S]; doors [E]
    "oc-hst-coach": b(1100, 800, 1850, "ramp"),         # XPT coach [E]
    "oc-outback-coach": b(1200, 700, 1850),             # Budd-type stainless coach [E]
    "oc-scenic-coach": b(1150, 700, 1800, "ramp"),      # TranzAlpine AK [E]
    "oc-light-rail-vehicle": b(325, 1300, 2000),        # Citadis X05 Sydney, as fr-tram [S]
    "oc-low-floor-tram": b(350, 1200, 1900),            # Melbourne E-class [E]
    "oc-city-bus": b(340, 1200, 2000, "ramp", 80),      # Volgren Optimus, manual ramp [P]; floor, kneel [E]
    "oc-articulated-bus": b(340, 1200, 2000, "ramp", 80),
    "oc-double-deck-bus": b(322, 1000, 2000, "ramp", 70),  # Enviro500 entry 322, kneeled 250 [P]
    "oc-school-bus": b(400, 700, 1800),                 # high-floor school bus [E]
    "oc-pmv-bus": b(1100, 1000, 1700),                  # truck-bus deck ~1,100 over a step board ~500 [E]
    "oc-touring-coach": b(380, 750, 1850, "lift"),      # first step ~380 [E], side lift [E]
    # --- East Asia (region_east_asia_vehicles.py) ---
    "ea-hsr-*": b(1250, 900, 1900),                     # EMU-320 built for higher platforms [S] (KTX-II 1,125 [S]); [E]
    "ea-intercity-emu": b(1250, 1000, 1900),            # KTX-Eum, the same platforms [S/E]; the model's 1.0 m door
    "ea-commuter-cape-ac": b(1150, 1300, 1900),         # Taiwan EMU900 at 1,150 high platforms [E]
    "ea-tilting-express": b(1150, 1000, 1900),          # Taroko / Puyuma at the same platforms [E]
    "ea-commuter-dual": b(1135, 1300, 1850),            # Seoul Korail stock at 1,135 platforms [E], 1,300 doors [E]
    "ea-private-commuter": b(1130, 1300, 1850),         # Japanese private railways, as jp-commuter-emu [S]
    "ea-regional-dmu": b(1100, 1100, 1900),             # [E]; the model's 1.1 m door
    "ea-metro-third-rail": b(1100, 1300, 1900),         # Taipei high-capacity cars [E]
    "ea-light-metro": b(1000, 1300, 1900),              # 12.7 m light metro car (VAL 208-like) [E]
    "ea-lrt-3": b(340, 1300, 2000),                     # Utsunomiya HU300, Niigata Transys low floor [E]
    "ea-battery-tram": _TRAM,                           # Kaohsiung CAF Urbos with supercapacitors [P Urbos 350]
    "ea-classic-tram": b(850, 800, 1850),               # Japanese post-war bogie tram with steps [E]
    "ea-city-bus-ev": b(360, 1200, 1950, "ramp"),       # BYD K9 / Yutong E12 low entry [E]
    "ea-non-step-bus": b(340, 1000, 1850, "ramp", 70),  # Japanese non-step bus, ramp at the middle door [E]
    "ea-double-deck-bus": b(322, 1000, 2000, "ramp", 70),  # Hong Kong Enviro500, as oc-double-deck-bus [P]
    "ea-minibus": b(400, 700, 1750),                    # Toyota Coaster light bus, first step ~400 [E]
    "ea-kindergarten-bus": b(380, 700, 1750),           # Coaster / County, first step ~380 [E]
    "ea-coach": b(400, 750, 1850),                      # high-deck coach, first step ~400, saloon ~1,400 [E]; no lift
    # --- Europe's further stock (region_europe_rail.py, region_europe_road.py) ---
    "cz-double-deck-emu": b(550, 1300, 2000, "lift"),   # CityElefant 471: entrance 550, lifting platforms [P]; doors [E]
    "fi-emu": b(600, 1300, 1900),                       # Sm5 FLIRT 600, doors 1,300 [P]; height [E]
    # Regina: one vestibule at platform height with a lift inside [P], ~760 [E]; the other at the ~1,150 saloon floor [E].
    "nordic-regional-emu": b(760, 1300, 1900, groups=((1, 760, 1300, 1900, True), (1, 1150, 1300, 1900, False))),
    "nordic-intercity-coach": _INTERCITY_COACH,         # [E]
    "nl-double-deck-emu": b(1000, 1300, 2000),          # VIRM vestibule ~1,000 [E]; 1.3 m drawn
    "nl-intercity-emu": b(1100, 1300, 1900),            # [E] (the SLT's floor is 1,055 [S]); 1.3 m drawn
    "pl-suburban-emu-3kv": b(1150, 1200, 1900),         # EN57 ~1,150 [E]; 1.2 m drawn
    "ie-commuter-emu": b(1067, 1300, 1900),             # DART 8500 class 1,067 [S]; doors [E]
    "ie-intercity-dmu": b(1150, 1200, 1900),            # 22000 class [E]; 1.2 m drawn
    "ru-high-speed-*": b(1360, 900, 1900),              # Velaro RUS, for Russia's high platforms ~1,360 [E]; doors [E]
    "ru-intercity-coach*": b(1350, 750, 1900),          # TVZ / Ammendorf coach, fold-down steps [E]
    "ru-metro-car": b(1160, 1210, 1900),                # 81-765 1,160 [S], 81-717 not found; doors [E]
    "ru-regional-dmu": b(1300, 1200, 1900),             # RA2, exits for high and low platforms [S]; figures [E]
    "ru-suburban-emu": b(1350, 1250, 1900),             # ER2 [E]
    "ru-suburban-emu-dual": b(1400, 1300, 1900, "sliding_step"),  # Lastochka, listed for 1,400 platforms [S]; floor, doors, step [E]
    "eu-tram-high-floor-1435": b(900, 1343, 1900),      # Tatra T3 doors 1,343 [S]; floor ~900 [E]
    "ru-tram-high-floor-1524": b(900, 1343, 1900),      # Tatra T3SU, as the T3
    "eu-tram-articulated-1435": b(900, 1300, 1900),     # Tatra KT4: 900 in the rebuilt KTNF6's high part [S]; doors [E]
    "eu-tram-low-floor-1435": b(350, 1350, 2000),       # Variobahn 350, doors 1,350 [S]; height [E]
    "fi-tram-1000": b(350, 1350, 2000),                 # Helsinki Variotram, as the Variobahn family [S]
    # High-floor buses give their first step, as above; the saloon floor is in the comment.
    "soviet-articulated-bus": b(370, 1200, 1900),       # Ikarus 280: first step ~370 [E], saloon 920 [S]; doors [E]
    "soviet-city-bus": b(360, 1200, 1900),              # LiAZ-677: first step ~360 [E], saloon 890 [S]; doors [E]
    "soviet-trolleybus": b(360, 1200, 1900),            # ZiU-9: first step ~360, saloon ~900 [E]
    "marshrutka": b(400, 1000, 1500),                   # GAZelle 3221: step ~400, sliding door ~1,000 x 1,500 [E]
    "sightseeing-bus": _UK_BUS,                         # Enviro400-type low-floor chassis 325 [P]; as a tour bus [E]
    # --- North America (region_north_america.py) ---
    "na-corridor-coach": b(1310, 860, 1900),            # Amfleet 1,310 [S]; doors [E]
    "na-streamliner-coach": b(1295, 750, 1900),         # Budd coach ~51 in, trap and steps [E]
    "na-dome-car": b(1295, 750, 1900),                  # as the streamliner coach [E]
    "na-rail-diesel-car": b(1295, 900, 1900),           # Budd RDC ~51 in, steps [E]; 0.9 m drawn
    "na-regional-dmu": b(1220, 1300, 1900),             # Nippon Sharyo DMU, 1,220 platforms [S], so floor ~1,220 [E]; doors [E]
    "na-gallery-coach": b(1310, 1300, 1900),            # as the Highliner, steps at the centre doors [E]
    "na-gallery-emu": b(1310, 1300, 1900),              # Highliner 1,310 [S]; centre doors [E]
    "na-elevated-car": b(1150, 1270, 1900),             # Chicago 3200 / 5000 series not found [E]
    "na-low-floor-lrv": b(356, 1300, 2000),             # Siemens S700 threshold 356 [P]; doors [E]
    "na-streamliner-streetcar": b(850, 1200, 1900),     # PCC ~850 over steps [E]; 1.2 m centre door drawn
    "na-interurban-car": b(1200, 800, 1900),            # heavy interurban ~1,200 over steps [E]; the model's floor too
    "na-transit-bus": b(356, 860, 1950, "powered_ramp", 102),  # Xcelsior 356, kneeled 254, 813 ramp [P]; doors [E]
    "na-articulated-bus": b(356, 860, 1950, "powered_ramp", 102),
    "na-trolleybus": b(356, 860, 1950, "powered_ramp", 102),   # Xcelsior trolley, the same body [E]
    "na-school-bus": b(300, 686, 1981),                 # Blue Bird Vision, as lat-school-bus [P]
    "na-school-bus-flat-front": b(350, 686, 1981),      # type D: first step 12-16 in [S, Texas]; door as the Vision's [E]
    "na-intercity-coach": b(360, 750, 1900, "lift"),    # MCI J4500: lift [P]; first step ~360, door [E]
    "na-cutaway-shuttle": b(305, 787, 1905, "lift"),    # ElDorado Advantage: first step 12 in, door 31 in [P]; 75 in high [S]
    # --- South-East Asia (region_south_east_asia.py) ---
    "sea-intercity-coach": b(1100, 750, 1900),          # metre-gauge coach, fixed steps [E]
    "sea-intercity-emu": b(1100, 900, 1900),            # KTM Class 93 1,100 [S]; doors [E]
    "sea-high-speed-*": b(1250, 900, 1900),             # KCIC400AF, as cn-cr400af [S]
    "sea-commuter-emu-krl": b(1180, 1300, 1850),        # JR East 205 ~1,180 [E], 1,300 doors [E]
    "sea-commuter-emu-km": b(1100, 1300, 1900),         # KTM Class 92 1,100 [S]; doors [E]
    "sea-regional-dmu": b(1100, 1000, 1900),            # [E]; 1.0 m drawn
    "sea-metro-car": b(1160, 1400, 1900),               # Bangkok Blue and Green Lines 1,160, doors 1,400 [P]; height [E]
    "sea-light-rail-car": b(920, 1500, 1900),           # Manila LRT-1 1100 class 920, 1,500 x 1,900 [S]
    "sea-tram": _TRAM,                                  # [E]
    "sea-metre-tram": _TRAM,                            # [E]
    "sea-heritage-tram": _HERITAGE_TRAM,                # [E]
    "sea-city-bus": b(380, 1100, 1900),                 # high-floor Bangkok / Jakarta bus: first step ~380, saloon ~900 [E]
    "sea-brt-bus": b(1100, 1200, 1900),                 # TransJakarta 1,100, level with its stations [S]; doors [E]
    "sea-coach": b(380, 750, 1900),                     # first step ~380, saloon higher [E]; no lift
    # Gran Max van: sliding door 790 wide [S], load space 1,185 high [S], so the opening is ~1,150 [E]; step ~400 [E].
    "sea-angkot": b(400, 790, 1150),
    "sea-songthaew": b(400, 900, 1400),                 # rear step ~400, opening under the roof ~900 x 1,400 [E]
    "sea-jeepney": b(420, 700, 1400),                   # rear step board ~420, opening ~700 x 1,400 [E]
}

# step_free corrections (#1371, research comment 36433 section 4): the flag the generator's family gives is wrong.
STEP_FREE = {
    "pt-lisbon-two-axle-tram": False,   # a high-floor car with two steps
    "us-light-rail": False,             # high floor (991) with steps from the street
    "ch-intercity-double-deck": True,   # level at 550 platforms
    "us-commuter-emu": True,            # level at 48 in high platforms
    "jp-commuter-emu": True,            # within ~30 mm of 1,100 platforms
    "es-variable-gauge-car": True,      # level at 760
    "es-variable-gauge-end": True,
    "es-commuter-emu": False,           # only one car of the unit is level
    # Region packs (wave 15): the city-bus and tram families say step-free, these have steps.
    "af-city-bus": False, "af-city-bus-lh": False,        # high floor, two or three steps
    "af-matatu": False, "af-matatu-lh": False,            # truck-chassis midibus
    "af-minibus-taxi": False, "af-minibus-taxi-lh": False,  # van with a sill and a step
    "af-classic-tram": False,           # open end platforms with steps
    # BRT buses board level only at their raised stations; at a kerb they have steps (the checks, #1382).
    "af-brt-articulated": False, "af-brt-articulated-lh": False,
    "in-brt-bus": False, "me-brt-bus": False, "lat-brt-articulated": False,
    "sea-brt-bus": False, "sea-brt-bus-lh": False,
    "sea-city-bus": False, "sea-city-bus-lh": False,      # high floor with steps
    "soviet-articulated-bus": False,    # high floor with steps (Ikarus 280)
    "nl-double-deck-emu": False,        # vestibule ~1,000 at 760 platforms
}

# Doorways a side the research found wrong (#1371): (the file's count before, the real count). They landed with the
# dwell fix #1368 (X16), which also settles doors = doorways a side in both dwell formulas; doors() applies them.
DOORS_WITH_1368 = {
    "jp-shinkansen-car": (1, 2),
    "es-commuter-emu": (3, 2),
    "pt-riverside-emu": (2, 3),
    "jp-regional-dmu": (2, 3),
    "it-metro-car": (3, 4),
    "cn-metro-car": (4, 5),
    "uk-tram": (5, 4),
    "coach": (1, 2),
    "fr-articulated-bus": (3, 4),
    "uk-tube-car": (2, 3),              # 2 double doors and a single-leaf door (the research says 1-2; one taken) a side
    # The Translohr files counted both sides (2 x modules); the STE5 has five double doors a side.
    "translohr-ste3": (6, 3),
    "translohr-ste4": (8, 4),
    "translohr-ste5": (10, 5),
    "translohr-ste6": (12, 6),
    "cn-crh1a-car": (2, 1),             # CRH1A/1B/1E: one door a side a car [S]
    "cn-crh1a-end": (2, 1),
    "cn-crh1a-pan": (2, 1),
    "cn-crh1b-car": (2, 1),
    "cn-crh1b-end": (2, 1),
    "cn-crh1b-pan": (2, 1),
    "cn-crh1e-car": (2, 1),
    "cn-crh1e-end": (2, 1),
    "cn-crh1e-pan": (2, 1),
}


def lookup(vid):
    """The entry for an id: its own, else the longest prefix entry ("name-*") it starts with; None without one."""
    base = vid[:-3] if vid.endswith("-lh") else vid
    if base in BOARDING:
        return BOARDING[base]
    best = None
    for key, entry in BOARDING.items():
        if key.endswith("*") and base.startswith(key[:-1]) and (best is None or len(key) > len(best[0])):
            best = (key, entry)
    return best[1] if best else None


def needs_boarding(role, passengers, carries=()):
    return role in PLATFORM_ROLES and passengers > 0 and not carries


def resolve(vid, role, passengers, carries=(), fallback=None):
    """The boarding entry of a vehicle, from BOARDING or its builder's `fallback` (a dict of b()); None when it
    does not board at platforms. Stops the generator when a platform vehicle has neither."""
    if not needs_boarding(role, passengers, carries):
        return None
    entry = lookup(vid) or fallback
    if entry is None:
        raise SystemExit(f"{vid}: a {role} needs its boarding data (floor_mm, doors) in Tools/assets/vehicle_boarding.py (#1382)")
    for aid in (entry["aid"] if isinstance(entry["aid"], tuple) else (entry["aid"],)):
        if aid not in AIDS:
            raise SystemExit(f"{vid}: unknown boarding aid {aid!r}")
    return entry


def doors(vid, count):
    """The doorways a side of a vehicle (#1371, X16): DOORS_WITH_1368's real count where the research found the
    file's wrong (`count` must be what the generator wrote before), else `count`."""
    base = vid[:-3] if vid.endswith("-lh") else vid
    if base in DOORS_WITH_1368:
        was, real = DOORS_WITH_1368[base]
        if count != was:
            raise SystemExit(f"{vid}: doors = {count}, but #1371 expects the generator's {was} (to make {real})")
        return real
    return count


def step_free(vid, flag):
    """Today's step_free flag, corrected where #1371 found it wrong."""
    return STEP_FREE.get(vid, flag)


def vehicle_lines(entry):
    """The [vehicle] keys of an entry (after step_free)."""
    if entry is None:
        return []
    aid = entry["aid"]
    lines = [
        f"floor_mm = {entry['floor']}",
        f"door_width_mm = {entry['width']}",
        f"door_height_mm = {entry['height']}",
        ("boarding_aid = [" + ", ".join(f'"{a}"' for a in aid) + "]") if isinstance(aid, tuple) else f'boarding_aid = "{aid}"',
    ]
    if entry["kneel"]:
        lines.append(f"kneel_mm = {entry['kneel']}")
    if entry["sides"]:
        lines.append(f'door_sides = "{entry["sides"]}"')
    return lines


def door_group_lines(entry, doors):
    """The [[vehicle_doors]] tables of an entry with door groups, which come after every other table; [] without."""
    if entry is None or not entry["groups"]:
        return []
    if sum(g[0] for g in entry["groups"]) != doors:
        raise SystemExit(f"door groups {entry['groups']} do not add up to the file's {doors} doors")
    lines = []
    for count, floor, width, height, accessible in entry["groups"]:
        lines += ["[[vehicle_doors]]", f"count = {count}", f"floor_mm = {floor}", f"width_mm = {width}", f"height_mm = {height}"]
        if accessible:
            lines.append("accessible = true")
        lines.append("")
    return lines
