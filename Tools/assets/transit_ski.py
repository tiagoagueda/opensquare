"""Ski lifts of core.europe-transit (issue #426): chairlift chairs, a T-bar, a ski-lift tower and two lift stations.

Part of Tools/assets/europe_transit.py, which calls register() with its own
globals (the asset decorator, Mesh and the helpers), so these models are
written into the same package by the same run:

    python3 Tools/assets/europe_transit.py [--list]

They are drawn by RopewayView like the gondolas' (Tools/assets/transit_lines.py
explains the frame): a chair or T-bar has its origin at the grip on the rope,
hanging below it and travelling along +Z, its LIVERY parts in the line's
colour; a tower stands with the rope on its sheaves SKI["tower"] up, at
SKI["gauge"]; a station with its rope SKI["rope"] (TBAR["rope"]) above its
floor. Built for the types' figures in core.transport/transport/cable-cars.toml
(ski.chairlift, ski.chairlift.detachable, ski.tbar, ski.carpet;
EuropeTransitPackTests keeps the two in step).

The magic carpet (ski.carpet) is a belt on the snow: carpet-station is one
end of it (a loading or an unloading end: the belt over its roller, the
handrails, the stop button and a low canopy over the drive at the -Z end),
carpet-support a low frame of rollers under the belt every 20 m or so, and
carpet-rider one piece of the belt with a skier standing on it, the jacket
in the line's colour.
"""

LIVERY = "line_livery"
# Chairlift terminals: rope 3.6 m over the floor, the chair's seat at knee height; 24 x 12 m.
SKI = dict(rope=3.6, length=24.0, width=12.0, gauge=5.0, tower=10.0, mast=0.7)
# T-bar terminals: a small bullwheel frame and a hut, rope 4.5 m up; 10 x 7 m.
TBAR = dict(rope=4.5, length=10.0, width=7.0)
# How far a chair's seat hangs below the grip (the rope).
SEAT_DROP = 3.1
# Magic carpet: the belt 0.4 m over the snow (station_rope_height, tower_height), 1.2 m between its rails; 3.0 x 2.5 m ends.
CARPET = dict(rope=0.4, length=3.0, width=2.5, gauge=1.2, tower=0.4)


def register(g):
    """Registers this module's assets with europe_transit's asset decorator, g["asset"]."""
    asset = g["asset"]
    lowpoly = g["lowpoly"]
    lowpoly.MATERIALS.setdefault(LIVERY, (0.62, 0.63, 0.65, 0.2, 0.4))
    recentre_all = g["recentre_all"]

    def grip(m, detachable):
        """The grip clamping the rope at the origin; a detachable one has rollers for the station rails."""
        m.box("steel", -0.15, 0.15, -0.2, 0.25, -0.35, 0.35)
        if detachable:
            m.box("paint_grey", -0.25, 0.25, 0.25, 0.35, -0.3, 0.3)
            for z in (-0.22, 0.22):
                m.wheel("tyre", -0.3, 0.1, z, 0.11, 0.07, seg=10)

    def chair(m, seats, bubble, detachable):
        """An open chair for `seats` riders, hung from its grip by a straight hanger, the seat SEAT_DROP below the rope."""
        w = 0.6 * seats + 0.2
        seat = -SEAT_DROP
        grip(m, detachable)
        m.tube("steel", (0.0, -0.2, 0.0), (0.0, seat + 1.35, -0.1), 0.06, 0.06, seg=8)
        # The frame: a crossbar over the back, the seat and its backrest in the line's colour, armrests.
        m.box("steel", -w / 2, w / 2, seat + 1.25, seat + 1.4, -0.2, 0.0)
        for x in (-w / 2, w / 2 - 0.06):
            m.box("steel", x, x + 0.06, seat, seat + 1.3, -0.15, -0.05)
            m.box("steel", x, x + 0.06, seat + 0.25, seat + 0.32, -0.15, 0.45)
        m.box(LIVERY, -w / 2 + 0.06, w / 2 - 0.06, seat, seat + 0.1, -0.15, 0.45)
        m.box(LIVERY, -w / 2 + 0.06, w / 2 - 0.06, seat + 0.1, seat + 0.75, -0.2, -0.1)
        # The safety bar and footrest, lowered.
        m.box("steel", -w / 2, w / 2, seat + 0.55, seat + 0.6, 0.6, 0.65)
        m.box("steel", -w / 2 + 0.2, w / 2 - 0.2, seat - 0.45, seat - 0.4, 0.55, 0.85)
        for x in (-w / 4, w / 4):
            m.box("steel", x - 0.02, x + 0.02, seat - 0.45, seat + 0.6, 0.6, 0.64)
        if bubble:
            # The hood, raised over the backrest: tinted glass on a frame.
            m.taper("glass", w, w - 0.2, seat + 0.8, seat + 1.25, -0.25, 0.1, -0.2, 0.0)
            m.box("paint_grey", -w / 2, w / 2, seat + 1.25, seat + 1.32, -0.25, 0.05)

    @asset("chairlift-chair", "Chairlift chair", "A fixed-grip four-seat chairlift chair: an open seat and backrest under a crossbar, a safety bar with a footrest, hung from its grip on the rope.",
           "prop", depth_m=3.6, icon="cable-car")
    def chairlift_chair(m):
        chair(m, 4, bubble=False, detachable=False)

    @asset("chairlift-chair-bubble", "Detachable chairlift chair with a bubble", "A detachable six-seat chairlift chair with a tinted bubble hood raised over the backrest, its grip's rollers for the station rails.",
           "prop", depth_m=3.6, icon="cable-car")
    def chairlift_chair_bubble(m):
        chair(m, 6, bubble=True, detachable=True)

    @asset("tbar-hanger", "T-bar", "A T-bar of a drag lift: the spring box at the grip, its line and the wooden-look crossbar that pulls two skiers up on their skis.",
           "prop", depth_m=4.2, icon="cable-car")
    def tbar_hanger(m):
        grip(m, detachable=False)
        m.box("paint_grey", -0.12, 0.12, -0.75, -0.2, -0.12, 0.12)        # the spring box
        m.tube("steel", (0.0, -0.75, 0.0), (0.0, -3.4, 0.25), 0.02, 0.02, seg=6)  # its line, paid out
        m.tube(LIVERY, (0.0, -3.4, 0.25), (0.0, -4.0, 0.3), 0.03, 0.03, seg=6)
        m.tube(LIVERY, (-0.55, -4.05, 0.3), (0.55, -4.05, 0.3), 0.04, 0.04, seg=8)  # the T

    @asset("ski-lift-tower", "Ski lift tower", "A ski lift tower: a tapered steel tube on a concrete footing, a crossarm with a sheave train at each end carrying the rope 10 m up, and a ladder.",
           "transport", depth_m=1.5, icon="cable-car")
    def ski_lift_tower(m):
        h, half, t = SKI["tower"], SKI["gauge"] / 2, SKI["mast"] / 2
        arm = h - 0.9
        m.box("concrete", -0.9, 0.9, 0.0, 0.4, -0.9, 0.9)
        m.frustum("paint_grey", 0.0, 0.0, t, t * 0.7, 0.4, arm, seg=12)
        m.box("paint_grey", -half - 0.6, half + 0.6, arm, arm + 0.4, -0.2, 0.2)
        for x in (-0.12, 0.12):
            m.box("steel", x - 0.02, x + 0.02, 0.6, arm, t, t + 0.1)       # the ladder's rails
        for s in (-1, 1):
            xc = s * half
            m.box("steel", xc - 0.08, xc + 0.08, arm + 0.4, arm + 0.6, -0.15, 0.15)
            m.box("steel", xc - 0.1, xc + 0.1, arm + 0.55, h - 0.25, -1.1, 1.1)
            for z in (-0.8, -0.27, 0.27, 0.8):
                m.wheel("tyre", xc, h - 0.2, z, 0.2, 0.1, seg=10)
        recentre_all(m)

    def terminal(m, t, roof_clear, hut):
        """A lift terminal: a concrete deck where riders board, the bullwheel on its frame at the -Z end, a roof over it and an operator's hut."""
        L, W, rope = t["length"], t["width"], t["rope"]
        hl, hw, half = L / 2, W / 2, SKI["gauge"] / 2
        roof = rope + roof_clear
        m.box("concrete", -hw, hw, 0.0, 0.3, -hl, hl)
        m.box("paving", -half - 1.0, half + 1.0, 0.3, 0.32, -hl + 2.0, hl)        # the loading carpet of snow-mat
        # The bullwheel and its frame at the -Z end, the drive under the roof.
        wheel_z = -hl + half + 0.6
        m.frustum("steel", 0.0, wheel_z, half, half, rope - 0.15, rope + 0.15, seg=20)
        for x in (-0.6, 0.6):
            for z in (wheel_z - 0.6, wheel_z + 0.6):
                m.box("paint_grey", x - 0.15, x + 0.15, 0.3, rope - 0.15, z - 0.15, z + 0.15)
        m.box("paint_grey", -1.0, 1.0, rope + 0.15, roof - 0.3, wheel_z - 1.0, wheel_z + 1.0)
        m.box("zinc", -half - 1.2, half + 1.2, roof - 0.3, roof, -hl, -hl + 2 * half + 2.0)
        # The operator's hut beside the boarding point, glazed towards the line.
        hx0, hx1 = hw - hut, hw - 0.3
        m.box("timber", hx0, hx1, 0.3, 2.8, -1.2, 1.2)
        m.box("glass", hx0 - 0.02, hx0, 1.2, 2.3, -1.0, 1.0)
        m.gable_roof("zinc", hx0 - 0.2, hx1 + 0.2, -1.4, 1.4, 2.8, 0.6, along="z")
        recentre_all(m)

    @asset("chairlift-station", "Chairlift station", "A chairlift terminal on the snow: a boarding deck, the bullwheel on its steel frame under a roof with the drive, and the operator's glazed hut.",
           "transport", depth_m=1.0, icon="cable-car")
    def chairlift_station(m):
        terminal(m, SKI, 2.2, 2.4)

    @asset("tbar-station", "T-bar station", "A drag lift's valley station: a small bullwheel on its frame under a roof, the T-bars' loading point and the operator's hut.",
           "transport", depth_m=1.0, icon="cable-car")
    def tbar_station(m):
        terminal(m, TBAR, 1.6, 1.8)

    @asset("snowmaking-station", "Snowmaking pump house", "The pump house of a run's snowmaking (#426): pumps and compressors in a timber-clad hall, its cooling tower, a water pond beside it and a fan snow gun on its mast.",
           "transport", jobs=2, depth_m=2.0, icon="mountain")
    def snowmaking_station(m):
        m.box("timber", -6.0, 6.0, 0.0, 5.0, -4.0, 4.0)
        m.gable_roof("zinc", -6.3, 6.3, -4.3, 4.3, 5.0, 1.5, along="x")
        m.box("glass", -4.0, 4.0, 2.5, 3.5, 3.98, 4.02)
        m.frustum("concrete", 9.0, -1.0, 2.0, 1.4, 0.0, 6.0, seg=12)        # the cooling tower
        m.box("paint_navy", -6.0, 6.0, 0.0, 0.05, -12.0, -6.0)              # the pond
        # A fan snow gun on its mast by the door.
        m.frustum("steel", -9.0, 3.0, 0.12, 0.1, 0.0, 6.0, seg=8)
        m.tube("paint_orange", (-9.0, 6.0, 2.6), (-9.0, 6.4, 3.8), 0.6, 0.45, seg=12)
        recentre_all(m)

    @asset("carpet-station", "Magic carpet end", "One end of a magic carpet: the belt turning over its roller, handrails along both sides, a stop button on a post and a low canopy over the drive at the far end; the same model loads at the foot and unloads at the top.",
           "transport", depth_m=0.5, icon="cable-car")
    def carpet_station(m):
        rope, L, W = CARPET["rope"], CARPET["length"] + 0.1, CARPET["width"] + 0.1
        hl, hw = L / 2, W / 2
        m.box("concrete", -hw, hw, 0.0, 0.3, -hl, hl)
        m.box("rubber", -0.55, 0.55, 0.3, rope, -hl + 0.45, hl)               # the belt's run, its top at the rope
        m.wheel("tyre", 0.0, rope - 0.1, -hl + 0.45, 0.1, 1.1, seg=12)       # the roller the belt turns over
        # The drive housing and the canopy over it, on four posts.
        m.box("paint_grey", -hw + 0.1, hw - 0.1, 0.3, rope + 0.5, -hl, -hl + 0.4)
        roof = 2.65
        for x in (-hw + 0.1, hw - 0.1):
            for z in (-hl + 0.1, 0.2):
                m.box("paint_grey", x - 0.05, x + 0.05, 0.3, roof, z - 0.05, z + 0.05)
        m.box("zinc", -hw, hw, roof, roof + 0.12, -hl - 0.05, 0.35)
        m.box(LIVERY, -hw, hw, roof + 0.12, roof + 0.2, 0.3, 0.35)           # the coloured edge
        # Handrails along both sides of the belt, kerb and rail, running on towards the line.
        for s in (-1, 1):
            x = s * 0.7
            m.box("steel", x - 0.03, x + 0.03, 0.3, 0.9, 0.55, 0.62)
            m.box("steel", x - 0.03, x + 0.03, 0.3, 0.9, hl - 0.1, hl - 0.04)
            m.box("steel", x - 0.03, x + 0.03, 0.88, 0.94, 0.55, hl - 0.04)
            m.box("paint_grey", x - 0.06 * s - 0.04, x - 0.06 * s + 0.04, 0.3, 0.42, -hl + 0.45, hl)   # a kerb
        # The stop button on its post.
        m.box("paint_grey", hw - 0.35, hw - 0.25, 0.3, 1.2, -0.3, -0.2)
        m.box("paint_orange", hw - 0.4, hw - 0.2, 1.2, 1.35, -0.35, -0.15)
        recentre_all(m)

    @asset("carpet-support", "Magic carpet support", "A low support under a magic carpet's belt every 20 m or so: a concrete sleeper with two roller frames carrying the belt 0.4 m over the snow.",
           "transport", depth_m=0.3, icon="cable-car")
    def carpet_support(m):
        half = CARPET["gauge"] / 2 + 0.7
        m.box("concrete", -half, half, 0.0, 0.2, -0.3, 0.3)
        for s in (-1, 1):
            m.box("steel", s * 0.6 - 0.05, s * 0.6 + 0.05, 0.2, 0.34, -0.2, 0.2)
        for z in (-0.12, 0.12):
            m.wheel("tyre", 0.0, CARPET["tower"] - 0.06, z, 0.06, 1.2, seg=8)
        recentre_all(m)

    @asset("carpet-rider", "Magic carpet belt with a skier", "A 2.2 m length of a magic carpet's belt with a skier standing on it, skis together and poles in hand; the jacket and the edge strips are in the line's colour.",
           "prop", depth_m=0.1, icon="cable-car")
    def carpet_rider(m):
        m.box("rubber", -0.3, 0.3, -0.06, 0.0, -1.05, 1.05)
        for s in (-1, 1):
            m.box(LIVERY, s * 0.3 - 0.015, s * 0.3 + 0.015, -0.06, 0.0, -1.05, 1.05)   # the edge strips
        # Skis, boots, legs, jacket, head with a helmet, arms and poles.
        for x in (-0.12, 0.12):
            m.box("steel", x - 0.04, x + 0.04, 0.0, 0.02, -0.5, 0.7)
            m.box("paint_black", x - 0.05, x + 0.05, 0.02, 0.2, -0.1, 0.15)
            m.box("paint_navy", x - 0.06, x + 0.06, 0.2, 0.85, -0.07, 0.07)
        m.box(LIVERY, -0.23, 0.23, 0.85, 1.4, -0.14, 0.14)
        m.box("paint_navy", -0.23, 0.23, 0.8, 0.88, -0.14, 0.14)
        m.box("render_pink", -0.08, 0.08, 1.4, 1.46, -0.07, 0.07)
        m.ellipsoid("paint_orange", 0.0, 1.57, 0.0, 0.12, 0.13, 0.13, seg=8, rings=3)
        for s in (-1, 1):
            m.box(LIVERY, s * 0.23 - (0.04 if s > 0 else 0.0), s * 0.23 + (0.0 if s > 0 else 0.04), 0.95, 1.35, -0.06, 0.06)
            m.tube("steel", (s * 0.28, 0.95, 0.12), (s * 0.31, 0.0, 0.6), 0.015, 0.015, seg=4)

