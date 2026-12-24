# Plazas and painted ground

The surface layer (issues #701 and #702) holds what is laid on the ground and
on roads after they are built: paved plazas, painted areas, strips and ground
stamps. Road markings painted by hand (#1406) are kinds of the same layer; see
"Changing and adding markings" in [ROADS.md](ROADS.md).

## In the game

The tools are in Landscape, "Plazas, paths and paint"; the plaza and the
freehand path show beside the streets too. Rows of pictures under them pick
the paving, the stamp, the strip's width and the stamp's size and turn; names
and prices are on mouse-over, and the size and price of what is drawn are on
the card by the cursor.

| Tool | Draws | Keys |
| --- | --- | --- |
| Plaza | Corner by corner, up to 64 corners and 4 ha; at least 25 m² | Enter or a click on the first corner builds |
| Path drawn freehand | Hold the button and draw (see [ROADS.md](ROADS.md), "Free paths") | Let go to build |
| Area | Corner by corner, any of the eight surfaces | As a plaza |
| Strip | A band of 0.2 to 20 m along a line | `[` and `]`: width; Enter builds |
| Stamp | A manhole cover, drain, cracks, oil, puddle, leaves, worn grass or tyre marks | `R` turns, `[` and `]`: size |
| Eraser | Takes away what is under the cursor | |

Undo takes back the last thing laid and gives all its price back; the eraser
gives nothing back.

**A plaza is walkable.** Every street corner or path end within 15 m of its rim
is an entrance (the twelve nearest), and people walk straight between any two,
round the plaza's inner corners (`PlazaLinks`, one walkway a pair). A
carriageway or track built over it since stops the walkways it cuts. It needs
clear ground: no road, track, building, water or other plaza, though footpaths
may cross it. Houses do not grow on it. Homes within 400 m gain up to 15
leisure points, by its size (`PlazaRules`), and its cleaning is a monthly line
in the budget.

**Road markings** (#1406, `Core/Roads/Paint/RoadPaint`) lie on roads and
junctions only: `Hatching`, `BoxJunction`, `KeepClear`, `LaneTint`, `RoadText`
and `RoadSymbol`. Traffic reads the first three through their `SurfaceEffects`
and anchors; `LaneTint` is drawn with the road's own mesh, under its lines.

**Painted ground is decoration.** It may lie on anything but water, costs its
surface by the square metre, and changes nothing people do: painted paving over
a road drives, wears and floods as the road under it.

## How it works

- `Core/Surfaces/` is Unity-free and tested in plain .NET. A `SurfaceItem` has
  a kind (`SurfaceKinds`, a registry), a material key (`SurfaceMaterials`,
  `SurfaceStamps`), points, and an **anchor**: the ground, a road segment or a
  junction. `SurfaceLayer` keeps them by number, by place and by drawing chunk.
- Points on a road are metres along and across it, so paint moves with its
  road. When a road is split, joined or removed `SurfaceAnchoring.Reanchor`
  finds each item's place again from where it lay on the map; with no road
  left there it falls to the ground.
- Commands: `PaintSurfaceCommand` (every kind) and `RemoveSurfaceCommand`. A
  strip along a street becomes one item for each stretch, all one undo.
- `SurfaceMesher` cuts each shape to follow the ground, a little above it, one
  level higher for each item it overlaps, so nothing flickers.
  `SurfaceLayerPresenter` draws a mesh for each 256 m square, with the roads'
  own materials and one atlas for the stamps, painted in code.
- Saved in the section `surfaces.layer` ([SAVES.md](SAVES.md)).
- The walkways run level between their corners' heights, and people are drawn
  on the ground under them, so ground shaped later never makes one machine's
  network differ from another's.

**A new kind** registers a `SurfaceKindDef` with
how it is drawn, how it is picked and how many points it takes, and any flat
paint as a `SurfaceMaterial` with `Offered = false`; the layer, anchoring,
saving, undo and drawing then serve it as they are.

## Not yet

- Painted ground is not whitened by snow, nor worn.
- Decorations of a plaza (benches, trees, a fountain) are placed with the props
  tool; a plaza has no furniture of its own.
- A built plaza is not reshaped: undo or erase it and draw it again.
