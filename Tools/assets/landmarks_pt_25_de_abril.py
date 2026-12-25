"""The Ponte 25 de Abril's stages and its visitor centre, for core.landmarks-portugal (#1682, #1667).

Part of Tools/assets/landmarks_portugal.py, which draws the bridge and its north viaduct and calls register() with
its own globals:

    python3 Tools/assets/landmarks_portugal.py [--list]

Three stages, each a blueprint of its own (landmark_blueprints.py):

- 1966-08, ponte-25-de-abril-1966: as it opened on 6 August 1966 as the Ponte Salazar. Four lanes, two each way, with a
  dividing guardrail (Wikipedia, "25 de Abril Bridge"); one pair of main cables; the truss built for a railway which was
  left out for economy; the Lisbon viaduct a road deck on its twin columns and nothing under it. The guardrail went for a
  fifth, reversible lane on 23 July 1990, and on 6 November 1998 the side walls were moved out for the sixth (the same;
  pt.wikipedia has 24 July 1990): neither gets a stage, the one being paint and the other months before the railway. The
  width of the four-lane deck (16.4 m), the open strips between it and the trusses, the cross heads of the viaduct's piers
  and the plain face of the Almada anchorage, where the railway tunnel's portal is today, are estimates. The towers were
  made a little taller for the second cables (Wikipedia, no figure): drawn at today's height.
- 1999-07, ponte-25-de-abril-1999: the railway on the lower deck, inaugurated on 29 July 1999 (RTP's archive, IMT), the
  second pair of main cables and six lanes. Its pieces are today's bridge and viaduct.
- 2017-09, ponte-25-de-abril: today, with the Pilar 7 Bridge Experience beside the pier, opened on 27 September 2017
  (Observador, ECO).

The Pilar 7 Bridge Experience (ponte-25-de-abril-pilar-7), in the bridge's own axes (+x west, +z to Almada) until it is
moved to its own middle. Plan: OpenStreetMap, read 25 December 2026, moved 1.4 m east so that its Pilar 7 (way 485215117)
is the model's: the lift tower against the pier's river side (way 801565797, 6.4 x 5.2 m), the viewpoint on the pier's
west side (way 1385138192, "Miradouro do Pilar 7") and the glass box beyond the tower to the river (way 1385138195, surface
glass, and node 12824086260, a viewpoint facing 170 degrees), the covered walkway along the pier from the anchorage to the
lift (way 1385138194), the reception and shop to the east (way 801565801, one storey), the pavilion of the last part of the
visit to the west (way 1385138196) and the fence on Avenida da India (way 801565800). Heights: the lift climbs about 67 m
(Liftech, its maker), to the 26th floor, signed "cota 65.72 m" (ECO's photographs), beside the road, whose level here is
71 m above the sea over a street at 4 to 5 m (Copernicus): so the viewpoint is at the ROAD deck's level, as Observador,
Time Out and Sabado say, and the often quoted 80 m is rounded up. The walkway is 10.72 m up (Time Out). The look is that of
ECO's photographs of the opening day: a frame of galvanised steel behind sheets of expanded metal and upright fins, a box
with a glass floor and glass walls and no roof, dark steel and glass pavilions, the white figures "P7" by the gate. The
glass box's length (4 m), the pavilions' heights and the stairs in the tower (372 steps) that are not drawn are estimates.
Figures: 5.3 million euros, about 150 000 visitors a year expected (410 a day; more than 500 came on the first), 6 euros
(ECO), 10:00 to 18:00, until 20:00 from May to September (Time Out); the visit's hour is an estimate.
"""

import math

from landmarks_pt_monuments import prism

ID = "ponte-25-de-abril"
VIADUCT = "ponte-25-de-abril-viaduto-norte"
BRIDGE_1966, VIADUCT_1966 = ID + "-1966", VIADUCT + "-1966"
PILAR = ID + "-pilar-7"

STREET = 4.5                                     # the street's level above the sea at the pier's foot (Copernicus GLO-90: 4 to 5 m)
FOOT = 1.0                                       # walls go down to here, so none floats where the ground is lower
WALKWAY = STREET + 10.72                         # the covered walkway's floor
TOWER = (12.25, 18.55, -1191.3, -1186.2)         # x0, x1, z0, z1
BOX = (13.3, 17.5, -1182.2)                      # the glass box: x0, x1 and its river end
DECK = [(12.25, -1191.3), (18.4, -1191.3), (16.5, -1198.0), (14.6, -1198.0), (14.6, -1202.6), (12.8, -1202.6), (12.8, -1198.0), (12.25, -1198.0)]
RECEPTION = [(-45.9, -1208.8), (-52.5, -1211.3), (-51.4, -1214.2), (-53.8, -1215.1), (-55.1, -1211.8), (-62.4, -1214.6),
             (-59.0, -1223.6), (-61.0, -1224.3), (-59.7, -1228.0), (-58.0, -1232.2), (-55.8, -1231.4), (-52.3, -1240.8),
             (-45.3, -1238.1), (-52.2, -1220.0), (-50.2, -1219.2), (-49.5, -1221.1), (-42.2, -1218.4), (-44.0, -1213.6)]
PAVILION = [(28.3, -1209.6), (34.2, -1207.4), (35.4, -1207.0), (34.6, -1204.4), (37.1, -1203.6), (34.9, -1198.3),
            (33.0, -1199.1), (29.2, -1189.8), (22.0, -1192.5)]
FENCE = [(38.1, -1176.0), (28.5, -1179.0), (11.9, -1183.9), (-14.7, -1192.0), (-63.3, -1212.2)]
GATE = (-34.0, -27.0)                            # the opening in the fence, by x


def register(g):
    landmark, TABLES, LIGHTS, STAGES, SITES = g["landmark"], g["TABLES"], g["LIGHTS"], g["STAGES"], g["SITES"]
    bridge, rows, num = g["BRIDGE"], g["rows"], g["num"]
    at = g["PONTE_LOCATION"]
    place = dict(heading_deg=at["heading_deg"], elevation_m=0.0)

    @landmark(BRIDGE_1966, "25 de Abril Bridge (1966)",
              "Lisbon's suspension bridge as it opened on 6 August 1966, under the name Ponte Salazar: a 1013 m main span between red towers 190 m high, hung from one pair of main cables, with four lanes on the deck, two each way. The truss was made deep enough for a railway, but none was built until 1999.",
              "Ponte Salazar",
              dict(latitude=at["latitude"], longitude=at["longitude"], osm="way/485215103", **place),
              storeys=1, jobs=25, basement_levels=0, depth_m=11.0, icon="landmark",
              structure=dict(road_speed_kmh=70, datum="sea"))
    def bridge_of_1966(m):
        g["ponte_25_de_abril"](m, BRIDGE_1966, rail=False)
        g["to_game_axes"](m, BRIDGE_1966)

    @landmark(VIADUCT_1966, "25 de Abril Bridge North Viaduct (1966)",
              "The Lisbon approach to the bridge over the Tagus as it opened in 1966: nearly a kilometre of concrete deck over Alcântara and up the side of the valley, two lanes each way, on twin columns up to 65 m tall. The railway under it came in 1999.",
              "Viaduto de acesso norte da Ponte Salazar",
              dict(latitude=g["VIADUCT_LAT"], longitude=g["VIADUCT_LON"], osm="way/485215103", **place),
              storeys=1, jobs=8, basement_levels=0, depth_m=8.0, icon="landmark",
              structure=dict(road_speed_kmh=70, datum="sea"))
    def viaduct_of_1966(m):
        g["viaduto_norte"](m, VIADUCT_1966, rail=False)
        g["to_game_axes"](m, VIADUCT_1966)

    g["ponte_tables"](BRIDGE_1966, with_rail=False)
    g["viaduct_tables"](VIADUCT_1966, with_rail=False)

    # -------------------------------------------------------------------------
    # The Pilar 7 Bridge Experience
    # -------------------------------------------------------------------------

    road = round(g["road_y"]((DECK[0][1] + BOX[2]) / 2), 2)         # the viewpoint, level with the road
    pier_top = g["road_y"](bridge["north_end"]) - 0.6 - bridge["truss_depth"]
    xs = [x for x, _ in RECEPTION + PAVILION + FENCE + DECK]
    zs = [z for _, z in RECEPTION + PAVILION + FENCE + DECK] + [BOX[2]]
    ox, oz = round((min(xs) + max(xs)) / 2, 1), round((min(zs) + max(zs)) / 2, 1)

    def pavilion(m, lights, outline, base, top):
        """A low house of dark steel and glass: glass walls between posts, a dark roof with an eave."""
        prism(m, "concrete_dark", outline, FOOT, base)
        prism(m, "window", outline, base, top - 0.7)
        prism(m, "paint_black", outline, top - 0.7, top)
        for (xa, za), (xb, zb) in zip(outline, outline[1:] + outline[:1]):
            n = max(1, round(math.hypot(xb - xa, zb - za) / 3.0))
            for k in range(n):
                x, z = xa + (xb - xa) * k / n, za + (zb - za) * k / n
                m.cbox("paint_black", x, z, 0.3, 0.3, base, top - 0.7)
        cx, cz = math.fsum(p[0] for p in outline) / len(outline), math.fsum(p[1] for p in outline) / len(outline)
        lights.append(("warm", cx, top + 0.3, cz))

    def lift_tower(m):
        """A frame of galvanised steel behind expanded metal and upright fins, from the street past the road's level."""
        x0, x1, z0, z1 = TOWER
        top = road + 5.4
        # The mesh reads as dark sheets, a hand's breadth inside the fins; the lift's own glass looks out to the river and the west.
        m.box("paint_grey", x0 + 0.25, x1 - 0.25, FOOT, road - 0.3, z0 + 0.25, z1 - 0.25)
        m.box("glass", x0 + 2.0, x1 - 2.0, STREET + 1.0, road - 2.6, z1 - 0.25, z1 - 0.15)
        for x in (x0 + 0.2, x1 - 0.2):
            for z in (z0 + 0.2, z1 - 0.2):
                m.cbox("steel", x, z, 0.4, 0.4, FOOT, top)
        floors = 13                                                    # a ring every second floor of the 26
        for k in range(floors + 1):
            y = STREET + (road - STREET) * k / floors - 0.35
            m.box("steel", x0, x1, y, y + 0.35, z0, z1)
        for k in range(floors):                                        # the crossed braces seen through the mesh
            ya, yb = (STREET + (road - STREET) * i / floors for i in (k, k + 1))
            s = 1 if k % 2 else -1
            xm, dx = (x0 + x1) / 2, (x1 - x0) / 2 - 0.4
            m.beam("steel", (xm - s * dx, ya, z1 - 0.16), (xm + s * dx, yb - 0.35, z1 - 0.16), 0.2)
            zm, dz = (z0 + z1) / 2, (z1 - z0) / 2 - 0.4
            m.beam("steel", (x1 - 0.16, ya, zm - s * dz), (x1 - 0.16, yb - 0.35, zm + s * dz), 0.2)
        n = 10
        for k in range(1, n):                                          # the fins, on the river, west and east sides
            x = x0 + (x1 - x0) * k / n
            if BOX[0] < x < BOX[1]:
                m.box("paint_silver", x - 0.05, x + 0.05, FOOT, road - 0.35, z1 - 0.1, z1 + 0.22)
                m.box("paint_silver", x - 0.05, x + 0.05, road + 3.1, top, z1 - 0.1, z1 + 0.22)
            else:
                m.box("paint_silver", x - 0.05, x + 0.05, FOOT, top, z1 - 0.1, z1 + 0.22)
        for k in range(1, 9):
            z = z0 + (z1 - z0) * k / 9
            m.box("paint_silver", x1 - 0.1, x1 + 0.22, FOOT, top, z - 0.05, z + 0.05)
            m.box("paint_silver", x0 - 0.1, x0 + 0.05, FOOT, top, z - 0.05, z + 0.05)
        # The 26th floor: open to the viewpoint on both sides, its corners meshed, a light roof over it.
        m.box("steel", x0 + 0.1, x1 - 0.1, road - 0.1, road, z0 + 0.1, z1 - 0.1)
        for xa, xb in ((x0 + 0.3, BOX[0] - 0.2), (BOX[1] + 0.2, x1 - 0.3)):
            for z in (z0 + 0.3, z1 - 0.3):
                m.box("paint_grey", xa, xb, road, top - 0.3, z - 0.04, z + 0.04)
        for x in (x0 + 0.3, x1 - 0.3):
            m.box("paint_grey", x - 0.04, x + 0.04, road, top - 0.3, z0 + 0.3, z1 - 0.3)
        for z in (z0 + 0.3, z1 - 0.3):                                  # over the openings
            m.box("paint_grey", BOX[0] - 0.2, BOX[1] + 0.2, road + 3.1, top - 0.3, z - 0.04, z + 0.04)
        m.box("steel", x0, x1, top - 0.3, top, z0, z1)
        m.box("steel", x0 + 0.7, x0 + 3.0, road, road + 3.0, z0 + 1.2, z1 - 1.2)       # the lift's head

    def viewpoint(m, lights):
        x0, x1, z_end = BOX
        z0 = TOWER[3] - 0.1
        # The glass box over the river side: a steel rim, a glass floor on one cross beam, glass walls with a top rail, no roof.
        for x in (x0, x1):
            m.box("paint_silver", x - 0.12, x + 0.12, road - 0.4, road, z0, z_end)
            m.box("glass", x - 0.03, x + 0.03, road, road + 2.4, z0 + 0.35, z_end)
            m.box("paint_silver", x - 0.05, x + 0.05, road + 2.4, road + 2.5, z0 + 0.35, z_end)
            m.beam("steel", (x, road - 0.4, z_end - 0.6), (x, road - 5.0, z0), 0.22)       # the struts under it
        m.box("paint_silver", x0 - 0.12, x1 + 0.12, road - 0.4, road, z_end - 0.12, z_end + 0.12)
        m.box("glass", x0, x1, road, road + 2.4, z_end - 0.03, z_end + 0.03)
        m.box("paint_silver", x0 - 0.05, x1 + 0.05, road + 2.4, road + 2.5, z_end - 0.05, z_end + 0.05)
        m.box("glass", x0 + 0.12, x1 - 0.12, road - 0.12, road - 0.04, z0, z_end - 0.12)
        for x in (x0, x1):
            m.cbox("paint_silver", x, z_end, 0.14, 0.14, road, road + 2.5)
        lights.append(("warm", (x0 + x1) / 2, road + 2.2, (z0 + z_end) / 2))
        # The deck beside the pier's head: concrete and grating, a glass parapet, on struts from the pier.
        prism(m, "concrete_light", DECK, road - 0.35, road)
        for (xa, za), (xb, zb) in zip(DECK[1:6], DECK[2:7]):
            m.beam("paint_silver", (xa, road + 1.2, za), (xb, road + 1.2, zb), 0.1)
            m.beam("glass", (xa, road + 0.62, za), (xb, road + 0.62, zb), 0.06)
            m.beam("glass", (xa, road + 0.95, za), (xb, road + 0.95, zb), 0.06)
            m.beam("glass", (xa, road + 0.3, za), (xb, road + 0.3, zb), 0.06)
            n = max(1, round(math.hypot(xb - xa, zb - za) / 1.8))
            for k in range(n):
                m.cbox("paint_silver", xa + (xb - xa) * k / n, za + (zb - za) * k / n, 0.09, 0.09, road, road + 1.2)
        for z, xe in ((-1194.0, 17.3), (-1197.6, 16.3), (-1201.8, 14.3)):
            m.beam("steel", (13.2, pier_top - 0.2, z), (13.2, road - 0.35, z), 0.3)
            m.beam("steel", (14.3, pier_top - 0.2, z), (xe, road - 0.35, z), 0.3)
        lights.append(("warm", 14.0, road + 2.2, -1196.0))

    def walkway(m, lights):
        """The covered way from the anchorage's rooms to the lift, 10.7 m over the street."""
        x0, x1, z0, z1 = 16.9, 20.3, -1204.6, TOWER[2]
        m.box("paint_black", x0, x1, WALKWAY - 0.4, WALKWAY, z0, z1 + 0.2)
        m.box("glass", x0 + 0.1, x1 - 0.1, WALKWAY, WALKWAY + 2.7, z0, z1 + 0.2)
        m.box("paint_black", x0 - 0.1, x1 + 0.1, WALKWAY + 2.7, WALKWAY + 3.0, z0, z1 + 0.2)
        for k in range(6):
            z = z0 + 0.8 + (z1 - z0 - 1.0) * k / 5
            for x in (x0 + 0.08, x1 - 0.08):
                m.cbox("paint_black", x, z, 0.2, 0.2, WALKWAY, WALKWAY + 2.7)
        for z in (z0 + 3.5, z1 - 2.0):
            for x in (x0 + 0.4, x1 - 0.4):
                m.cbox("paint_black", x, z, 0.35, 0.35, FOOT, WALKWAY - 0.4)
        lights.append(("warm", x1 + 0.3, WALKWAY + 2.4, (z0 + z1) / 2))

    def forecourt(m, lights):
        """The fence of dark slats on Avenida da India and, by its gate, the white P7 and a piece of the main cable in its red clamp."""
        for (xa, za), (xb, zb) in zip(FENCE, FENCE[1:]):
            run = math.hypot(xb - xa, zb - za)
            n = max(1, round(run / 1.6))
            for k in range(n):
                t = (k + 0.5) / n
                x, z = xa + (xb - xa) * t, za + (zb - za) * t
                if GATE[0] < x < GATE[1]:
                    continue
                ux, uz = (xb - xa) / run * 0.55, (zb - za) / run * 0.55
                m.beam("iron", (x - ux, STREET + 1.3, z - uz), (x + ux, STREET + 1.3, z + uz), 0.12)
                m.cbox("iron", x - ux * 0.7, z - uz * 0.7, 0.35, 0.2, FOOT, STREET + 2.6)
                m.cbox("iron", x + ux * 0.7, z + uz * 0.7, 0.35, 0.2, FOOT, STREET + 2.6)
        # The figures read from the avenue: seen from +z, the reader's left is the west, +x.
        y, z0, z1 = STREET - 1.0, -1192.2, -1191.4
        def figure(x_left, boxes):
            for a, b, ya, yb in boxes:
                m.box("trim_white", x_left - b, x_left - a, y + ya, y + yb, z0, z1)
        figure(-20.0, [(0.0, 0.9, 0.0, 6.0), (0.9, 2.4, 5.1, 6.0), (0.9, 2.4, 2.6, 3.5), (2.4, 3.3, 2.6, 6.0)])
        figure(-24.0, [(0.0, 3.3, 5.1, 6.0)])
        m.solid("trim_white", [(-24.0 - a, y + h, z) for z in (z0, z1) for a, h in ((2.4, 5.1), (3.3, 5.1), (1.9, 0.0), (0.9, 0.0))],
                [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        m.cbox("concrete", -40.0, -1206.6, 3.4, 1.6, FOOT, STREET + 0.5)
        m.tube("bridge_red", (-41.3, STREET + 1.5, -1206.6), (-38.9, STREET + 1.5, -1206.6), 1.0, 1.0, seg=12)
        m.tube("paint_silver", (-41.6, STREET + 1.5, -1206.6), (-38.6, STREET + 1.5, -1206.6), 0.72, 0.72, seg=12)
        lights.append(("warm", -23.5, STREET + 6.0, -1190.4))

    @landmark(PILAR, "Pilar 7 Bridge Experience",
              "The visitor centre of the 25 de Abril Bridge, open since September 2017 in Alcântara. The visit starts on Avenida da Índia, passes through the anchorage where the main cables are held, and takes a panoramic lift in a steel tower beside Pilar 7 to a viewpoint at the level of the road, about 70 m over the street, with a glass box whose floor and walls look down on the city, the Tagus and the traffic.",
              "Experiencia Pilar 7",
              dict(zip(("latitude", "longitude"), g["offset_location"](at, ox, oz)), osm="way/1385138192", **place),
              storeys=2, jobs=20, visitors=60, basement_levels=0, depth_m=4.0, icon="landmark", structure=dict(datum="sea"))
    def pilar_7(m):
        lights = LIGHTS.setdefault(PILAR, [])
        lights.clear()
        lift_tower(m)
        viewpoint(m, lights)
        walkway(m, lights)
        pavilion(m, lights, RECEPTION, STREET + 0.4, STREET + 4.4)
        pavilion(m, lights, PAVILION, STREET + 0.4, STREET + 4.4)
        forecourt(m, lights)
        for pos, _, _ in m.parts.values():
            pos[:] = [(round(x - ox, 4), y, round(z - oz, 4)) for x, y, z in pos]
        lights[:] = [(k, round(x - ox, 2), round(y, 2), round(z - oz, 2)) for k, x, y, z in lights]
        g["to_game_axes"](m, PILAR)

    def solid(x0, x1, z0, z1, top):
        return (-((x0 + x1) / 2 - ox) + 0.0, (z0 + z1) / 2 - oz, (x1 - x0) / 2, (z1 - z0) / 2, top)

    def around(outline, top):
        px, pz = [p[0] for p in outline], [p[1] for p in outline]
        return solid(min(px), max(px), min(pz), max(pz), top)

    # What stands on the ground, so that the street, the paths and the houses round it keep their places.
    solids = [solid(*TOWER, road + 5.4), solid(16.9, 20.3, -1204.6, TOWER[2], WALKWAY + 3.0),
              around(RECEPTION, STREET + 4.4), around(PAVILION, STREET + 4.4)]
    TABLES[PILAR] = "\n".join([
        # What is visited on the bridge, so it carries the bridge's fame: the bridge and the viaduct declare no attraction.
        "[attraction]", 'kind = "landmark"', "points = 220", "capacity = 500", "open = 10.0", "close = 18.0", 'days = "daily"',
        "ticket = 6", "stay = 60", "outdoor = true", "storm_closes = true", "",
        "[clearance]", f"solids = {rows([[round(v, 2) + 0.0 for v in s] for s in solids])}", ""])

    # -------------------------------------------------------------------------
    # The stages
    # -------------------------------------------------------------------------

    SITES[ID] = {
        "name": "25 de Abril Bridge", "real_name": "Ponte 25 de Abril", "main": ID,
        "description": "The suspension bridge over the Tagus as one landmark: the bridge, the viaduct that brings the motorway and the railway to it from Lisbon, and the Pilar 7 Bridge Experience, whose lift takes visitors up to a glass viewpoint beside the road.",
        "pieces": [VIADUCT, ID, PILAR], "ground": None}
    STAGES[ID] = {
        "upgrade": 6.3,                                   # 5.3 million euros, 2017 (ECO, Observador)
        "earlier": [
            {"id": BRIDGE_1966, "name": "25 de Abril Bridge (1966)", "main": BRIDGE_1966, "pieces": [VIADUCT_1966, BRIDGE_1966],
             "description": "The suspension bridge over the Tagus as it opened in 1966, with its viaduct from Lisbon: a road of four lanes, one pair of main cables and no railway.",
             "since": "1966-08", "price": 850},           # 2.2 billion escudos, 1966 (Wikipedia)
            {"id": ID + "-1999", "name": "25 de Abril Bridge (1999)", "main": ID, "pieces": [VIADUCT, ID],
             "description": "The suspension bridge over the Tagus since the railway came in 1999: six lanes on the deck, a double-track electrified railway in the truss under it and in a red truss under the viaduct, and a second pair of main cables to carry it.",
             "since": "1999-07", "price": 1100, "upgrade": 250}]}        # estimates: no source found gives the bridge's part of the North-South railway line's cost
