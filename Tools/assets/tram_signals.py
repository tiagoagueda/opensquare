"""Tram signal heads by region and the tram points indicator (#1259).

Used by europe_railways.py, which writes them into core.europe-railways:

    python3 Tools/assets/europe_railways.py [--list]

The game draws them beside tram track (Presentation/Traffic/TrafficPresenter.TramSignals.cs),
the style the ruleset names for the game's country (`tram_signals`, docs/RULESETS.md), and lights
their lamps itself, lying on the dark lenses here: each lit bar or disc is centred on its lens, 3 mm
proud of the lens face, within the lens's outline. The plates, the lenses and the lens faces' depth
follow Core's TramSignals.PlateOf, LensOf and LensFace, in metres in the driver's view: change both together.

- tram-signal-bars: white bars on black, most of Europe (Germany's BOStrab F signals, France's R17,
  the Netherlands, Belgium, the United Kingdom): the stop lamp on top, the lamp of the ways to go,
  the dot, and the small call lamp ("the tram's call was heard") at the bottom.
- tram-signal-bars-north-america: the MUTCD's light rail signal (2009, Figure 8C-3): a stop lamp
  over a go lamp in a black case, lunar white bars.
- tram-signal-arrows: Japan's tram arrows, a row of three yellow-arrow lamps hung under a car signal.
- tram-signal-four-lights: Russia's and its neighbours' tram signal: four white lights set as a T.
- tram-signal-t-lights: Australia's and New Zealand's T lights (#1297): a red, a yellow and a white
  letter T, one above the other in a black case. Source: Australian Road Rules (9 June 2023), rules
  274, 275, 277 and 278 and the dictionary's "red", "yellow" and "white T light"; Transport for NSW,
  T LR SC 08001 ST v4.0, 9.4, which takes them from AS 1742.14:2014. The sizes, and the order down
  the case (as a car signal's), are the game's.
- tram-points-indicator: one lamp in a small case beside the track before facing points, its bar
  showing which way they lie.

Every head is left-right symmetric (each leaning bar or arrow lamp has its mirror image on the other
side, or the lamp shows both), so the game's mirroring of glTF X changes nothing. Each model is only
the head, facing +Z (the driver), built centred on its depth as infra.Pack would recentre it anyway,
so its lens faces stand LENS_FACE in front of the origin; the game stands it on a post of its own.
Original work, MIT like the rest of the repository.
"""

import lowpoly

lowpoly.MATERIALS.update({
    "lens_off_white": (0.30, 0.30, 0.28, 0.2, 0.25),    # a lunar white lens, unlit
    "lens_off_yellow": (0.36, 0.28, 0.06, 0.2, 0.25),   # a yellow arrow lens, unlit
    "lens_off_t": (0.10, 0.10, 0.10, 0.2, 0.25),        # a T light's smoked lens, unlit (its LEDs do not show)
})

# Plates (width, height) and lenses (x, y, diameter), metres: as Core's TramSignals.PlateOf and LensOf.
BARS_PLATE = (0.38, 0.98)
BARS_LAMPS = ((0.0, 0.33, 0.26), (0.0, 0.07, 0.26), (0.0, -0.19, 0.16))
CALL_LAMP = (0.0, -0.38, 0.1)
ARROWS_PLATE = (0.96, 0.34)
ARROW_LAMPS = ((-0.3, 0.0, 0.24), (0.0, 0.0, 0.24), (0.3, 0.0, 0.24))
FOUR_PLATE = (0.62, 0.52)
FOUR_LAMPS = ((-0.19, 0.11, 0.15), (0.0, 0.11, 0.15), (0.19, 0.11, 0.15), (0.0, -0.13, 0.15))
T_LAMPS = ((0.0, 0.3, 0.26), (0.0, 0.0, 0.26), (0.0, -0.3, 0.26))
POINTS_PLATE = (0.34, 0.34)
POINTS_LAMPS = ((0.0, 0.0, 0.26),)

CASE = 0.14      # the case's depth, metres
LENS = 0.015     # every lens's thickness
HOOD = 0.12      # how far a lamp's hood reaches forward
BRACKET = 0.08   # how far the bracket for the post reaches back
# The head is built from z = Z0 (the bracket's back) so that its depth is centred on the origin; its lens
# faces then stand LENS_FACE in front of the origin, Core's TramSignals.LensFace, where the game lays the
# lit lamps.
Z0 = -(BRACKET + CASE + HOOD) / 2 + BRACKET
LENS_FACE = 0.065
assert abs(Z0 + CASE + LENS - LENS_FACE) < 1e-9


def head(m, plate, lamps, lens="lens_off_white", hoods=True, small=()):
    """A black case `plate` wide and high, its bottom at y = 0, its back at z = Z0, facing +Z, a round lens
    with a hood over it at each lamp (x, y, diameter), measured from the plate's centre; `small`
    lamps get a lens without a hood."""
    w, h = plate
    cy = h / 2
    front = Z0 + CASE
    m.box("signal_black", -w / 2, w / 2, 0.0, h, Z0, front)
    m.box("signal_black", -0.04, 0.04, cy - 0.1, cy + 0.1, Z0 - BRACKET, Z0)       # the bracket for the post
    for x, y, d in lamps:
        r = d / 2
        m.tube(lens, (x, cy + y, front), (x, cy + y, front + LENS), r, r, 12)
        if hoods:
            m.box("signal_black", x - r - 0.02, x + r + 0.02, cy + y + r, cy + y + r + 0.02, front, front + HOOD)
    for x, y, d in small:
        r = d / 2
        m.tube(lens, (x, cy + y, front), (x, cy + y, front + LENS), r, r, 10)


def register(asset):
    """Registers the heads with a pack's `asset` decorator (infra.Pack.asset)."""

    @asset("tram-signal-bars", "Tram signal (white bars)",
           "A tram signal head of most of Europe: white bars on black, a stop lamp on top, the lamp of the ways to go, the dot that warns of a stop and the call lamp.",
           "prop", depth_m=0.3, icon="circle-dot")
    def tram_signal_bars(m):
        head(m, BARS_PLATE, BARS_LAMPS, small=(CALL_LAMP,))

    @asset("tram-signal-bars-north-america", "Light rail signal (North America)",
           "A North American light rail signal: lunar white bars in a black case, the stop lamp over the go lamp.",
           "prop", depth_m=0.3, icon="circle-dot")
    def tram_signal_bars_north_america(m):
        head(m, BARS_PLATE, BARS_LAMPS[:2])
        m.box("signal_black", -BARS_PLATE[0] / 2 - 0.05, BARS_PLATE[0] / 2 + 0.05, 0.0, 0.03, Z0, Z0 + CASE)   # the case's foot

    @asset("tram-signal-arrows", "Tram arrows (Japan)",
           "A row of three yellow arrows for trams, hung under a car signal: a tram goes the way a lit arrow points.",
           "prop", depth_m=0.3, icon="circle-dot")
    def tram_signal_arrows(m):
        head(m, ARROWS_PLATE, ARROW_LAMPS, lens="lens_off_yellow")

    @asset("tram-signal-four-lights", "Tram signal (four lights)",
           "A tram signal of Russia and its neighbours: four white lights set as a T; a tram goes while the bottom light and the top light of its way are lit.",
           "prop", depth_m=0.3, icon="circle-dot")
    def tram_signal_four_lights(m):
        head(m, FOUR_PLATE, FOUR_LAMPS)

    @asset("tram-signal-t-lights", "Tram signal (T lights)",
           "A tram signal of Australia and New Zealand: a letter T lit red to stop, yellow before a stop or white to go.",
           "prop", depth_m=0.3, icon="circle-dot")
    def tram_signal_t_lights(m):
        head(m, BARS_PLATE, T_LAMPS, lens="lens_off_t")

    @asset("tram-points-indicator", "Tram points indicator",
           "A small lamp beside tram track before facing points: its white bar shows which way the points lie.",
           "prop", depth_m=0.3, icon="circle-dot")
    def tram_points_indicator(m):
        head(m, POINTS_PLATE, POINTS_LAMPS)
