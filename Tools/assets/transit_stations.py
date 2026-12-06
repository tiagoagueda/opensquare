"""Bus and rail stations of core.europe-transit that have a model of their own (issue #890): the BRT station, the coach terminal, the bus charger, the main and the high-speed rail stations.

Part of Tools/assets/europe_transit.py, which calls register() with its own
globals (the asset decorator, Mesh and the helpers), so these models are
written into the same package by the same run:

    python3 Tools/assets/europe_transit.py [--list]

Orientation as everywhere in the pack: the front (+Z) is the side the vehicles
stop on, the kerb or the track; passengers wait behind it, facing +Z. Each is
built for its type in core.transport/transport/facilities.toml
(TransportModelTests keeps the width and depth in step):

- bus-brt-station (bus.brt): the interchange's 42 x 4.5 m, but a raised
  platform at the bus floor's height for level boarding, a fare line of
  ticket gates at each end (fares are paid before boarding), validators,
  ticket machines and a long canopy with its coloured stripe.
- coach-terminal (coach.terminal): the same 42 x 4.5 m with a terminal
  building at the back, a glazed waiting hall with ticket windows, and a tall
  canopy over three numbered bays with an open waiting shelter at each end.
- bus-charger (bus.charger): a bus shelter with a charging cabinet and a mast
  whose arm carries the contacts the bus raises its pantograph to (450 kW).
- rail-station-main (rail.station.main): a station hall with a gabled
  glazed front between two wings, a clock, a forecourt portico and a long
  canopy over the platform side.
- rail-station-highspeed (rail.station.highspeed): a glazed concourse under a
  steel vault between two stone wings, a departures hall, a clock tower and a
  deep canopy over the platforms.

The platforms are drawn separately from the facility's platform_metres; the
models are the buildings only.
"""

import math


def register(g):
    """Registers this module's assets with europe_transit's asset decorator, g["asset"]."""
    asset = g["asset"]
    lowpoly = g["lowpoly"]
    Mesh = g["Mesh"]
    place = g["place"]
    panel = g["panel"]
    bench = g["bench"]
    lamp = g["lamp"]
    bus_flag = g["bus_flag"]
    ramp = g["ramp"]
    departure_board = g["departure_board"]
    recentre_all = g["recentre_all"]
    rect, ngon = g["rect"], g["ngon"]
    bar = g["bar"]
    lowpoly.MATERIALS.setdefault("brt_stripe", (0.85, 0.20, 0.12, 0.0, 0.5))

    def roof_slab(m, mat, x0, x1, y_back, y_front, z0, z1, thick=0.25):
        """A canopy roof sloping from y_back at z0 down or up to y_front at z1."""
        m.solid(mat, [(x0, y_back, z0), (x1, y_back, z0), (x1, y_front, z1), (x0, y_front, z1),
                      (x0, y_back + thick, z0), (x1, y_back + thick, z0), (x1, y_front + thick, z1), (x0, y_front + thick, z1)],
                [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])

    def clock_face(m, x, y, z, r, yaw=0.0):
        """A round clock on a wall at (x, y, z), facing +Z (yaw 180 for -Z)."""
        def draw(f):
            f.plate("trim_white", ngon(r, 24), 1)
            f.plate("sign_black", bar(0.0, 0.0, 0.0, r * 0.7, r * 0.1), 2)
            f.plate("sign_black", bar(0.0, 0.0, r * 0.5, 0.0, r * 0.11), 2)
        panel(m, (x, y - r, z), yaw, r, draw)

    def pylon(m, x, z, h):
        """A BRT or coach stop totem: a coloured pillar with a lit head."""
        m.box("steel", x - 0.1, x + 0.1, 0.0, h, z - 0.1, z + 0.1)
        m.box("brt_stripe", x - 0.3, x + 0.3, h - 0.5, h + 0.3, z - 0.12, z + 0.12)
        m.box("paint_white", x - 0.24, x + 0.24, h - 0.42, h + 0.22, z + 0.12, z + 0.14)

    def gate_line(m, x, z0, z1, floor):
        """A fare line across the platform: a ticket gate every 1.1 m, a validator on each post."""
        n = int((z1 - z0) / 1.1)
        step = (z1 - z0) / n
        for i in range(n + 1):
            z = z0 + i * step
            m.box("steel", x - 0.35, x + 0.35, floor, floor + 1.05, z - 0.07, z + 0.07)
            m.box("brt_stripe", x - 0.35, x + 0.35, floor + 1.05, floor + 1.12, z - 0.08, z + 0.08)
            m.box("screen_text", x - 0.1, x + 0.1, floor + 1.12, floor + 1.2, z - 0.05, z + 0.05)  # the validator
            if i < n and i % 2 == 0:
                m.box("glass", x - 0.02, x + 0.02, floor + 0.15, floor + 0.95, z + 0.1, z + step - 0.1)   # a closed paddle

    # ---------------------------------------------------------------- BRT

    @asset("bus-brt-station", "Bus rapid transit station", "A long raised platform at the bus floor's height for level boarding at every door, a fare line of ticket gates at each end, ticket machines and validators, and one long canopy with a coloured stripe over three bays.",
           "transport", storeys=1, depth_m=1.0, icon="bus", transport=dict(stop_bays=3))
    def bus_brt_station(m):
        L, D, H = 42.0, 4.5, 3.4
        floor = 0.34                                                # a low-floor bus's floor
        m.box("concrete_light", -L / 2, L / 2, 0.0, floor, -D / 2, D / 2)
        m.box("concrete_dark", -L / 2, L / 2, 0.0, floor + 0.04, D / 2 - 0.3, D / 2)         # the docking kerb
        m.box("brt_stripe", -L / 2, L / 2, floor, floor + 0.01, D / 2 - 0.55, D / 2 - 0.3)   # the line to stand behind
        m.box("tactile_yellow", -L / 2, L / 2, floor, floor + 0.012, D / 2 - 1.0, D / 2 - 0.6)
        zb = -D / 2 + 0.25
        # The canopy: posts at the back every 6 m, a roof falling a little to the kerb, a red stripe along its edge.
        for x in range(-18, 19, 6):
            m.box("steel", x - 0.1, x + 0.1, floor, H, zb - 0.1, zb + 0.1)
        roof_slab(m, "aluminium", -L / 2, L / 2, H, H - 0.3, -D / 2, D / 2 - 0.6, thick=0.2)
        m.box("brt_stripe", -L / 2, L / 2, H - 0.42, H - 0.12, D / 2 - 0.62, D / 2 - 0.55)
        # A glass screen behind, with a gap at each bay's end for the way out.
        for x0 in range(-18, 18, 6):
            m.box("glass", x0 + 0.15, x0 + 5.85, floor + 0.1, 2.6, zb - 0.02, zb + 0.02)
        # Ticket gates: a fare line across the platform at each end, the 1.1 m passages between posts.
        for x in (-L / 2 + 3.0, L / 2 - 3.0):
            gate_line(m, x, -D / 2 + 0.7, D / 2 - 1.2, floor)
        # Ramps down at both ends, stepless.
        ramp(m, "concrete_light", -L / 2 - 0.0, -L / 2 + 2.0, -D / 2 + 1.0, D / 2 - 1.0, floor, rising_to_x1=True)
        ramp(m, "concrete_light", L / 2 - 2.0, L / 2, -D / 2 + 1.0, D / 2 - 1.0, floor, rising_to_x1=False)
        # Furniture under the canopy: ticket machines, benches, stop pillars, route screens.
        for x in (-12.0, 0.0, 12.0):
            m.box("brt_stripe", x - 0.4, x + 0.4, floor, floor + 1.6, zb + 0.15, zb + 0.5)
            m.box("screen", x - 0.25, x + 0.25, floor + 1.1, floor + 1.5, zb + 0.5, zb + 0.52)
            bench(m, x + 3.0, zb + 0.5, floor)
            pylon(m, x - 3.5, D / 2 - 1.3, 3.0)
            departure_board(m, x, 2.6, zb + 0.15, width=1.6, lines=3)
        for x in (-6.0, 6.0):
            lamp(m, x, D / 2 - 1.5, floor, height=H + 0.6)
        recentre_all(m)

    # ---------------------------------------------------------------- coach terminal

    @asset("coach-terminal", "Coach terminal", "A terminal building with a glazed waiting hall and ticket windows at the back, a tall canopy over three numbered coach bays, and an open waiting shelter with benches and a luggage store at each end.",
           "transport", storeys=1, depth_m=1.0, icon="bus", transport=dict(stop_bays=3))
    def coach_terminal(m):
        L, D = 42.0, 4.5
        floor = 0.16
        m.box("paving", -L / 2, L / 2, 0.0, floor, -D / 2, D / 2)
        m.box("concrete_light", -L / 2, L / 2, 0.0, floor + 0.02, D / 2 - 0.25, D / 2)
        m.box("tactile_yellow", -L / 2, L / 2, floor, floor + 0.012, D / 2 - 1.0, D / 2 - 0.6)
        # The hall: a one-storey box at the back, the glass front with its doors, a flat roof with a deep fascia.
        hz0, hz1, hx, hh = -D / 2, -D / 2 + 2.3, 9.5, 4.4
        m.box("render_grey", -hx, hx, floor, hh, hz0, hz1)
        m.box("glass", -hx + 0.4, hx - 0.4, floor + 0.2, hh - 0.6, hz1 - 0.02, hz1 + 0.04)
        for x in range(-9, 10, 3):
            m.box("aluminium", x - 0.04, x + 0.04, floor + 0.2, hh - 0.6, hz1 + 0.02, hz1 + 0.07)
        for x in (-1.0, 1.0):
            m.box("door", x - 0.45, x + 0.45, floor, 2.5, hz1 + 0.03, hz1 + 0.09)
        m.box("paint_navy", -hx - 0.3, hx + 0.3, hh, hh + 0.5, hz0, hz1 + 0.5)
        # Ticket windows on the side walls of the hall are on the front: two counters behind glass.
        for x in (-6.0, 6.0):
            m.box("timber", x - 1.2, x + 1.2, floor, floor + 1.0, hz1 - 0.6, hz1 - 0.1)
        # The sign over the hall: a coach in white on blue.
        def coach_picto(f):
            f.plate("sign_blue", rect(-2.6, -0.5, 2.6, 0.5), 1)
            f.plate("sign_white", rect(-1.5, -0.2, 1.5, 0.25), 2)
            f.plate("sign_white", [(1.5, -0.2), (1.9, -0.2), (1.9, 0.0), (1.5, 0.25)], 2)
            for wx in (-1.0, 1.0):
                f.plate("sign_black", rect(wx - 0.16, -0.22, wx + 0.16, -0.05), 3)
            for wx in (-1.1, -0.4, 0.3, 1.0):
                f.plate("sign_blue", rect(wx - 0.2, 0.0, wx + 0.2, 0.18), 3)
        panel(m, (0.0, hh + 0.5, hz1 + 0.52), 0.0, 0.5, coach_picto)
        # The canopy: tall enough for coaches, over the whole length, on posts at the kerb side.
        H = 4.2
        roof_slab(m, "aluminium", -L / 2, L / 2, H, H, hz1 + 0.5, D / 2 - 0.05, thick=0.22)
        m.box("paint_navy", -L / 2, L / 2, H - 0.12, H + 0.3, D / 2 - 0.12, D / 2 - 0.05)
        for x in range(-20, 21, 8):
            m.box("steel", x - 0.1, x + 0.1, floor, H, D / 2 - 0.5, D / 2 - 0.3)
        # The wings: an open shelter with a back wall at each end, benches and a luggage store.
        for s in (-1, 1):
            x0, x1 = (s * 10.0, s * 20.8) if s > 0 else (s * 20.8, s * 10.0)
            m.box("glass", x0, x1, floor + 0.1, 2.8, hz0 + 0.1, hz0 + 0.14)
            m.box("paint_navy", x0, x1, 2.8, 3.0, hz0 + 0.05, hz0 + 0.3)
            for x in (s * 13.0, s * 17.0):
                bench(m, x, hz0 + 0.8, floor, length=2.2)
            m.box("paint_grey", s * 19.2 - 0.8, s * 19.2 + 0.8, floor, floor + 1.4, hz1 - 0.9, hz1 - 0.1)   # a left-luggage locker block
            for k in range(3):
                m.box("paint_orange", s * 19.2 - 0.7 + k * 0.5, s * 19.2 - 0.3 + k * 0.5, floor + 0.2, floor + 1.2, hz1 - 0.1, hz1 - 0.08)
        # A pillar at each of the three bays with its number as bars, and a departure screen.
        for i, x in enumerate((-14.0, 0.0, 14.0)):
            m.frustum("steel", x, D / 2 - 1.3, 0.05, 0.05, floor, 3.1, seg=8)
            m.box("paint_navy", x - 0.3, x + 0.3, 2.2, 3.1, D / 2 - 1.36, D / 2 - 1.24)
            for k in range(i + 1):
                m.box("paint_white", x - 0.22 + k * 0.17, x - 0.12 + k * 0.17, 2.4, 2.9, D / 2 - 1.24, D / 2 - 1.22)
            departure_board(m, x, 3.3, hz1 + 0.8, width=2.0, lines=3)
        m.box("steel", -9.0, 9.0, 3.55, 3.6, hz1 + 0.5, hz1 + 0.55)
        recentre_all(m)

    # ---------------------------------------------------------------- bus charger

    @asset("bus-charger", "Bus stop with a fast charger", "A bus shelter with a bench and a charging cabinet, and a mast whose arm holds the contacts an electric bus raises its pantograph to while passengers get on: 450 kW in a few minutes at the terminus.",
           "transport", storeys=1, depth_m=0.6, icon="bus", transport=dict(stop_bays=1))
    def bus_charger(m):
        W, D = 4.2, 1.65
        z_back = -D / 2
        # The shelter at the -X end: 2.5 m wide, open to the kerb.
        sx = -W / 2 + 1.35
        m.box("concrete_light", -W / 2, W / 2, 0.0, 0.12, -D / 2, D / 2)
        for x in (sx - 1.2, sx + 1.2):
            for z in (z_back + 0.1, z_back + 1.15):
                m.box("aluminium", x - 0.05, x + 0.05, 0.12, 2.4, z - 0.05, z + 0.05)
        m.box("glass", sx - 1.15, sx + 1.15, 0.2, 2.3, z_back + 0.08, z_back + 0.12)
        for x in (sx - 1.2, sx + 1.15):
            m.box("glass", x, x + 0.05, 0.2, 2.3, z_back + 0.15, z_back + 1.0)
        m.box("aluminium", sx - 1.35, sx + 1.35, 2.4, 2.52, z_back, D / 2 - 0.2)
        m.box("timber", sx - 0.9, sx + 0.9, 0.55, 0.6, z_back + 0.15, z_back + 0.5)
        for x in (sx - 0.6, sx + 0.6):
            m.box("steel", x - 0.03, x + 0.03, 0.12, 0.55, z_back + 0.25, z_back + 0.35)
        departure_board(m, sx, 1.7, z_back + 0.12, width=0.9, lines=2)
        # The charging cabinet beside it: a cabinet with its door and a display, and a green status light.
        cx = sx + 1.7
        m.box("paint_teal", cx - 0.35, cx + 0.35, 0.12, 1.9, z_back + 0.2, z_back + 0.75)
        m.box("paint_grey", cx - 0.35, cx + 0.35, 1.9, 1.98, z_back + 0.15, z_back + 0.8)
        m.box("screen", cx - 0.2, cx + 0.2, 1.3, 1.6, z_back + 0.75, z_back + 0.77)
        m.box("sign_green", cx - 0.2, cx + 0.2, 1.65, 1.75, z_back + 0.75, z_back + 0.77)
        m.box("sign_yellow", cx - 0.28, cx + 0.28, 0.4, 0.55, z_back + 0.75, z_back + 0.76)    # the hazard band
        # The mast at the +X end, at the kerb, and its arm over the bay: a head with two contact rails, the 450 kW pantograph's target.
        mx, mz = W / 2 - 0.35, D / 2 - 0.4
        m.frustum("paint_grey", mx, mz, 0.12, 0.08, 0.12, 5.3, seg=10)
        m.box("paint_teal", mx - 0.2, mx + 0.2, 0.12, 0.7, mz - 0.2, mz + 0.2)      # its base unit
        m.beam("paint_grey", (mx, 5.1, mz), (mx - 0.5, 5.4, mz + 0.35), 0.1)
        m.beam("paint_grey", (mx, 4.6, mz), (mx - 0.5, 5.3, mz + 0.35), 0.06)
        m.box("paint_grey", mx - 1.1, mx - 0.1, 5.3, 5.45, mz + 0.3, mz + 0.4)      # the head over the bus's roof
        for z in (mz + 0.31, mz + 0.39):
            m.box("sign_yellow", mx - 1.0, mx - 0.2, 5.25, 5.3, z - 0.01, z + 0.01)  # the contact strips
        m.box("paint_orange", mx - 0.12, mx + 0.12, 1.3, 1.5, mz - 0.14, mz + 0.14)  # a lightning-bolt plate on the mast
        # The stop flag.
        bus_flag(m, mx - 0.9, z_back + 0.25)
        recentre_all(m)

    # ---------------------------------------------------------------- main rail station

    def wing(m, x0, x1, z0, z1, wall, roof_mat="roof_red", plinth=True):
        """A station wing: a box with a plinth, windows front and back, and a hipped roof."""
        hw, hd = (x1 - x0) / 2, (z1 - z0) / 2
        cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
        sub = Mesh()
        sub.box("render_cream", -hw, hw, 0.0, wall, -hd, hd)
        if plinth:
            sub.box("concrete_dark", -hw - 0.1, hw + 0.1, 0.0, 0.6, -hd - 0.1, hd + 0.1)
        sub.gable_roof(roof_mat, -hw - 0.4, hw + 0.4, -hd - 0.4, hd + 0.4, wall, 2.4, along="x", hip=1.2)
        n = max(1, int((x1 - x0 - 3.0) // 3.6))
        for side in ("front", "back"):
            sub.windows("window", side, hw, hd, [0.8], 1.3, 2.2, wall - 0.9, margin=1.2, frame="trim_white")
        place(sub, m, cx, 0.0, cz)

    @asset("rail-station-main", "Main rail station", "A main station for 240 m platforms: a high central hall with a glazed gable front and a clock between two long wings, a portico over the forecourt entrance and a deep steel canopy over the platform side.",
           "transport", storeys=2, jobs=6, basement_levels=1, depth_m=5.0, icon="train-front")
    def rail_station_main(m):
        # The platform side is +Z. Wings 10 x 12 m either side of a hall 16 m wide; the canopy 5 m out beyond them.
        hall_w, hall_d, hall_h = 8.0, 6.5, 8.5
        wing(m, -19.0, -hall_w, -6.0, 6.0, 5.0)
        wing(m, hall_w, 19.0, -6.0, 6.0, 5.0)
        # The hall: tall render walls, its gable to the platform and the forecourt, a big glazed gable window.
        m.box("render_cream", -hall_w, hall_w, 0.0, hall_h, -hall_d, hall_d)
        m.box("concrete_dark", -hall_w - 0.1, hall_w + 0.1, 0.0, 0.6, -hall_d - 0.1, hall_d + 0.1)
        m.gable_roof("roof_red", -hall_w - 0.5, hall_w + 0.5, -hall_d - 0.5, hall_d + 0.5, hall_h, 4.2, along="z")
        for z, d in ((hall_d, 1), (-hall_d, -1)):
            z0, z1 = (z, z + 0.08) if d > 0 else (z - 0.08, z)
            m.box("glass", -hall_w + 1.2, hall_w - 1.2, 2.8, hall_h - 0.4, z0, z1)
            for x in (-4.0, -2.0, 0.0, 2.0, 4.0):
                m.box("trim_white", x - 0.05, x + 0.05, 2.8, hall_h - 0.4, z0 - 0.02 if d < 0 else z0, z1 if d > 0 else z1 + 0.02)
            m.box("door", -2.0, 2.0, 0.0, 2.8, z0, z1)
        for side in (-1, 1):
            m.box("glass", side * hall_w - 0.04, side * hall_w + 0.04, 3.0, 7.0, -3.5, 3.5)
        clock_face(m, 0.0, hall_h + 3.2, hall_d + 0.55, 0.9)
        # A portico on the forecourt side: a flat roof on four columns over the doors.
        pz = -hall_d - 3.5
        m.box("concrete_light", -4.2, 4.2, 3.6, 4.0, pz, -hall_d)
        for x in (-3.8, -1.3, 1.3, 3.8):
            m.frustum("concrete_light", x, pz + 0.35, 0.28, 0.28, 0.0, 3.6, seg=10)
        m.box("paint_navy", -4.2, 4.2, 4.0, 4.5, pz, pz + 0.2)
        # The canopy over the platform side, on a row of columns at the platform edge, over 36 m; benches under it.
        cz0, cz1, ch = hall_d, hall_d + 5.0, 4.4
        for x in range(-17, 18, 6):
            m.frustum("steel", x, cz1 - 0.4, 0.12, 0.12, 0.0, ch, seg=8)
            m.beam("steel", (x, ch, cz1 - 0.4), (x, ch + 0.8, cz0 + 0.05), 0.14)
        m.solid("aluminium", [(-19.0, ch, cz1), (19.0, ch, cz1), (19.0, ch + 0.8, cz0), (-19.0, ch + 0.8, cz0),
                              (-19.0, ch + 0.1, cz1), (19.0, ch + 0.1, cz1), (19.0, ch + 0.9, cz0), (-19.0, ch + 0.9, cz0)],
                [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        for x in (-14.0, -8.0, 8.0, 14.0):
            bench(m, x, hall_d + 1.5, 0.0)
        for x in (-12.0, 12.0):
            departure_board(m, x, 3.2, hall_d + 0.12, width=1.6, lines=3)
        recentre_all(m)

    # ---------------------------------------------------------------- high-speed rail station

    def vault(m, x0, x1, z_half, springing, rise, ribs, panel_mat="glass"):
        """A glazed barrel vault over a concourse: steel ribs along Z-Y arcs, glass panels between."""
        segs = 6
        pts = []
        for i in range(segs + 1):
            a = math.pi * i / segs
            pts.append((-z_half * math.cos(a), springing + rise * math.sin(a)))     # (z, y), left to right
        step = (x1 - x0) / ribs
        for k in range(ribs + 1):
            x = x0 + k * step
            for (za, ya), (zb, yb) in zip(pts, pts[1:]):
                m.beam("steel", (x, ya, za), (x, yb, zb), 0.35)
        for (za, ya), (zb, yb) in zip(pts, pts[1:]):
            # a panel as a thin slab across the whole length, a hair above the ribs' centre line
            m.solid(panel_mat, [(x0, ya, za), (x1, ya, za), (x1, yb, zb), (x0, yb, zb),
                                (x0, ya + 0.08, za), (x1, ya + 0.08, za), (x1, yb + 0.08, zb), (x0, yb + 0.08, zb)],
                    [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        return pts

    @asset("rail-station-highspeed", "High-speed rail station", "A grand station for 400 m platforms: a long glazed concourse under a steel barrel vault between two stone wings, a clock tower over the departures hall at the front, glass walls at both ends of the vault and a deep steel canopy over the platform side.",
           "transport", storeys=3, jobs=6, basement_levels=1, depth_m=5.0, icon="train-front")
    def rail_station_highspeed(m):
        zh = 11.0                       # half the vault's span, along Z
        w = 30.0                        # half its length, along X: the concourse 60 m long
        m.box("concrete_dark", -w - 12.0, w + 12.0, 0.0, 0.6, -zh - 0.2, zh + 0.2)
        # The vault: ribs every 7.5 m on a stone-coloured base wall, glazed.
        m.box("stair_stone", -w, w, 0.6, 3.0, -zh, -zh + 0.5)
        m.box("stair_stone", -w, w, 0.6, 3.0, zh - 0.5, zh)
        vault(m, -w, w, zh, 3.0, 9.0, 8)
        # The two ends of the vault are glass walls with a steel grid.
        for x in (-w, w):
            for k in range(-4, 5):
                m.beam("steel", (x, 3.0, k * zh / 4.5), (x, 3.0 + 9.0 * math.sqrt(max(0.0, 1 - (k * 1.0 / 4.5) ** 2)), k * zh / 4.5), 0.18)
            m.box("glass", x - 0.05, x + 0.05, 0.6, 3.0, -zh, zh)
        # The wings: two storeys of stone with tall windows and a flat roof with a parapet.
        for s in (-1, 1):
            x0, x1 = (w, w + 12.0) if s > 0 else (-w - 12.0, -w)
            m.box("stair_stone", x0, x1, 0.6, 11.0, -zh, zh)
            m.box("paint_grey", x0 - 0.2, x1 + 0.2, 11.0, 11.5, -zh - 0.2, zh + 0.2)
            for k in range(4):
                xc = x0 + 1.5 + k * 3.0
                for z, face in ((zh, 1), (-zh, -1)):
                    m.box("glass", xc - 0.7, xc + 0.7, 1.4, 4.4, z + (0.0 if face > 0 else -0.06), z + (0.06 if face > 0 else 0.0))
                    m.box("glass", xc - 0.7, xc + 0.7, 6.4, 9.4, z + (0.0 if face > 0 else -0.06), z + (0.06 if face > 0 else 0.0))
        # A clock tower over the departures hall: a stone shaft, a clock on the platform side, a pyramid cap.
        m.box("stair_stone", w - 8.0, w - 4.0, 11.5, 22.0, -2.0, 2.0)
        m.pyramid_roof("slate", w - 8.3, w - 3.7, -2.3, 2.3, 22.0, 3.5)
        clock_face(m, w - 6.0, 18.0, 2.02, 1.3)
        clock_face(m, w - 6.0, 18.0, -2.02, 1.3, yaw=180.0)
        # A forecourt portico on the -Z side, over the main doors.
        pz = -zh - 4.0
        m.box("paint_grey", -8.0, 8.0, 5.0, 5.4, pz, -zh)
        for x in (-7.4, -2.5, 2.5, 7.4):
            m.frustum("steel", x, pz + 0.4, 0.2, 0.2, 0.6, 5.0, seg=10)
        m.box("door", -2.0, 2.0, 0.6, 3.4, -zh - 0.08, -zh)
        for x in (-12.0, 0.0, 12.0):
            m.box("door", x - 2.0, x + 2.0, 0.6, 3.0, zh - 0.02, zh + 0.06)       # the way out to the platforms
        # The steel canopy over the platform side: a long, deep cantilever on slender columns.
        cz0, cz1, ch = zh, zh + 6.0, 5.2
        for x in range(-27, 28, 9):
            m.frustum("steel", x, cz1 - 0.5, 0.15, 0.15, 0.6, ch, seg=8)
            m.beam("steel", (x, ch, cz1 - 0.5), (x, ch + 1.2, cz0 + 0.05), 0.2)
        m.solid("aluminium", [(-w, ch, cz1), (w, ch, cz1), (w, ch + 1.2, cz0), (-w, ch + 1.2, cz0),
                              (-w, ch + 0.12, cz1), (w, ch + 0.12, cz1), (w, ch + 1.32, cz0), (-w, ch + 1.32, cz0)],
                [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        for x in (-20.0, -6.0, 6.0, 20.0):
            bench(m, x, zh + 2.5, 0.6)
            departure_board(m, x + 3.0, 3.6, zh + 0.1, width=2.0, lines=3)
        recentre_all(m)
