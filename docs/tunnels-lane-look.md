# Tunnels lane "look" (#1679)

## For any system with a bore: `ITunnelBores`

`Assets/OpenSquare/Core/Underground/TunnelBores.cs` and `TunnelBoreRegistry.cs`, Unity-free. Whoever has tunnels
says what they are; the look lane draws the entrance, the hole in the ground, the inside and its darkness, and lets
the camera in. Nothing else is needed.

```csharp
sealed class FunicularBores : ITunnelBores
{
    public uint BoresVersion => /* changes when the bores do */;
    public void AddBores(List<TunnelBore> into) { /* the same object for a bore that has not changed */ }
}
TunnelBoreRegistry.Register(new FunicularBores());   // once, main thread
```

One `TunnelBore` is one tube between two ends:

| Field | What |
|---|---|
| `Path` | the running surface along that bore's own middle (top of rails, path, water), world metres |
| `Outline` | `BoreOutline.Round`, `.Box`, `.Arched`, or `BoreOutline.Of(TunnelSection)`; heights are above the running surface |
| `Lining`, `Use` | wall thickness; what runs inside |
| `Start`, `End` | `TunnelMouth.Opens(kind, hood)` where it comes out; leave the default where it goes on underground (ends within 5 m of each other are joined by themselves) |
| `Tunnel` | the same number on bores that come out side by side, so they get one entrance; 0 for none |
| `FloorLevel` | the flat floor drawn, against the running surface (a canal: minus its depth) |
| `WalkwayLeft/Right/Width/Height` | raised walkways, stairs or a towpath along the walls |
| `Lit`, `LampSpacing` | whether the lamps burn, metres between them (0: no lamps) |
| `RingLength` | joints of a bored lining; 0 for a smooth wall |
| `Gaps` | stretches without lining: a station box or chamber drawn by others |
| `DeckUnder`, `DeckTop` | a second deck across the bore: its underside and its surface |
| `DeckFrom`, `DeckTo` | the stretch that deck reaches across, metres along the path; `DeckTo` 0 for all of it |
| `Room` | a chamber other bores run into: a junction, a cavern. Its path is its middle line, its walls are opened where the others' `Gaps` lie in it |
| `Shapes` | a room that is not alike all along: its outline at each point of `Path`; `Outline` then encloses them |
| `Closed`, `OpenLeft` | a room whose path ends where it starts (a ring); one without a wall on its left (dug out to the middle) |
| `Columns`, `ColumnHalf` | columns in a room, on the ground plane |
| `Ramps` | where the upper of two roads climbs beside the lower one: its height along the way, its edge, its side and the wall between |

`TunnelMouth` also takes `Approach` and `ApproachHalf` (the running surface from the mouth outwards, for the walls of an open
box or a street ramp) and `Building`, `BuildingHood` (what is being built there now).

`TunnelBoreRegistry.Through(room)` says which bores run in a room, `Rooms(bore)` and `RoomAt(bore, along)` the other way round.

In a gap there is no lining and no darkness: whoever draws the room there gives both, most simply as a `Room` bore.

Do not change a `TunnelBore` after handing it over: make a new one and change `BoresVersion`.

## How it is drawn

No new switches, commands or ruleset keys.

- **Entrances** (`TunnelEntrances`, `SharedEntrance` in Core; `TunnelEntranceDrawer`): a model for each kind of
  entrance, made from the bores' outlines, so any shape of bore fits. Mouths of one tunnel, or closer than 4 m, share
  one. Built when the camera comes within 5 km, again only when its bores or the ground round it change. Where the
  ground behind a mouth is lower than the bore (the approach's cutting does that), earth is laid over the crown.
  An open box and a street ramp have walls on both sides for as long as the road lies more than 0.5 m under the ground
  beside it (followed up to 250 m, to the next junction), 1 m over that ground, with earth behind them where the
  cutting's slope was dug away. While an entrance or hood is being built, scaffolding stands beside the mouth, and a
  new hood's ribs stand over the track.
- **The opening** (`GroundHoles`, `TunnelHoles.hlsl`): within 800 m of the camera the ground is cut in the bore's own
  outline, from the road's surface up (from the bore's floor where that lies well below: a canal's bed, under a hanging train), until the hill covers the crown: colour, shadow and depth passes of
  `Terrain.shader` alike. Only the chunks with a mouth use that variant, at most 16 straight pieces each, the nearest
  mouths first. Reference pictures laid on the ground are cut the same. Further away a mouth is a dark face.
- **Inside** (`TunnelInsides`, `TunnelInsideDrawer`, `TunnelInside.shader`): lining, floor, walkways, lamps, a second
  deck, in sections of 120 m, built when first seen. From outside the first 260 m of open bores; with the camera in a
  tunnel 1.3 km along the bores and through their joints.
- **Darkness** (`TunnelDark.shader`): what stands in a bore (road, vehicles, wires) is drawn in the light of the open
  sky, then multiplied by the light there over the light outside. Daylight falls to 37 % over 18 m from a mouth; a lit
  tunnel keeps a level of its own, day and night. Lamp and headlight glows are drawn after it. It needs the camera's
  depth texture, asked for only while an inside is drawn. Nothing outside a bore is touched.
- **Bores as drawn** (`TunnelLayouts`): vehicles keep to their road's lanes and tracks, which do not spread apart
  before a tunnel with twin bores as real ones do. So the drawn bores stand round the lanes, with a wall between. The
  underground view still shows the works at their true distance. Two decks are drawn as one bore wide enough for both
  carriageways side by side, as they are near the mouths, with the slab across it from where the upper one has climbed
  (`DeckLayout`), and a wall with a parapet beside the climbing road. The roads on both decks are the road presenter's; the camera keeps to the deck it is on.
- **Floating tunnels**: tube, cables or floats are drawn where the tube hangs in open water.
- **Camera** (`TunnelCamera`, `RtsCameraController`): chase and orbit views up to 60 m from their target go into the
  bore with it, come nearer when there is no room, and level out. The free camera goes in through a mouth when it is
  low before it and less than 40 m from what it looks at; it follows the bore, comes out at either end, and rises
  out of the ground when zoomed out. In a cavern it moves freely, round a ring too, and turns into the arm it is moved
  towards. Let go of a vehicle on a deck, it stays on that deck, down the ramp too. Moving over a mouth from above never drops it in.
- **Junction chambers** (`RoadTunnelBores.AddChamber`) are rooms of their own shape, one for all nodes that share one: a
  ring round its pillar or island, or dug out with columns; a cavern that widens slice by slice along a slip road or
  branch; a rectangle for the others, crossovers too. Lamps hang in rows under the roof as high as it is there.
- **Lines** (`LineTunnelBores`): a funicular's walkway is steps where it is steep; a hanging monorail's lies at the
  train's floor; over a canal the camera stays above the water. A foot or cycle tunnel has light tiles, a coloured
  band, a white ceiling, and lamps every 5 m nearly twice as bright as a road tunnel's.
