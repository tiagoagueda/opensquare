"""Sleepers under the rails a model draws itself (#988).

Track the game lays (RoadMeshBuilder, SleeperLayout) has a sleeper every
0.65 m, 2.6 m long on standard gauge, drawn as a flat strip a little above
the ballast. Track inside a
model (a landmark bridge's rail deck, a depot's roads) used to be two bare
rails on a slab, which from the game's camera reads as two thin lines, not
as track. These helpers draw the same sleepers under such rails: one flat
quad each (two triangles), so a long deck stays affordable; long decks
(LONG_TRACK) space them twice as far apart, which still reads as track from
the game's camera and halves their triangles.

Sleepers are symmetric about the track's centre line, so models the game
mirrors in X need nothing more.
"""

from lowpoly import _mean

SPACING = 0.65          # SleeperLayout.Spacing (Assets/OpenSquare/Core/Rail/SleeperLayout.cs)
LENGTH = 2.6            # SleeperLayout.LengthFor(1.435): standard gauge
DEPTH = 0.26            # SleeperLayout.Depth
MATERIAL = "concrete_light"
LONG_TRACK = 1500.0     # a track longer than this in one model gets every other sleeper


def spacing_for(length):
    """The sleeper spacing for a track this long in one model: the game's, or twice it on a long deck."""
    return SPACING if length <= LONG_TRACK else 2 * SPACING


def sleepers(m, at, s0, s1, spacing=None, length=LENGTH, mat=MATERIAL):
    """Sleepers across a track from s0 to s1 metres along it, evenly about
    `spacing` apart (spacing_for the length if not given). at(s, across)
    is the point on the sleepers' top s metres along the track and `across`
    metres to one side of its centre line (either side: they are symmetric)."""
    if s1 < s0:
        s0, s1 = s1, s0
    run = s1 - s0
    if run < DEPTH:
        return
    spacing = spacing_for(run) if spacing is None else spacing
    n = max(1, int(round(run / spacing)))
    step = run / n
    h, d = length / 2, DEPTH / 2
    for i in range(n):
        s = s0 + (i + 0.5) * step
        corners = [at(s - d, -h), at(s + d, -h), at(s + d, h), at(s - d, h)]
        c = _mean(corners)
        m.face(mat, corners, (c[0], c[1] - 1.0, c[2]))     # facing up


def sleepers_z(m, x, y, z0, z1, spacing=None, length=LENGTH, mat=MATERIAL):
    """Sleepers under a straight track along Z centred on x, their tops at y."""
    sleepers(m, lambda s, a: (x + a, y, s), z0, z1, spacing, length, mat)


def sleepers_x(m, z, y, x0, x1, spacing=None, length=LENGTH, mat=MATERIAL):
    """Sleepers under a straight track along X centred on z, their tops at y."""
    sleepers(m, lambda s, a: (s, y, z + a), x0, x1, spacing, length, mat)
