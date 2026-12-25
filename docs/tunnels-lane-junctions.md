# Tunnels: junctions below ground (#1679, junctions lane)

To be folded into TUNNELS.md, COMMANDS.md and GOVERNANCE.md. No new ruleset keys, switches or save data.

## Roundabouts

A roundabout can lie in a tunnel, as in the Eysturoy tunnel (Faroe Islands) and at Karmøy (Norway). Its ring is level.

- **On a tunnel or a junction of tunnels**: the roundabout tool finds the tunnel under the point when no road on the ground is there. `BuildRoundaboutCommand.Depth` (metres below the ground) picks the level where several lie over each other.
- **Anew**: a depth where there is no tunnel puts a ring there; tunnels drawn to it later join it.
- **What is dug** (`Core/Underground/RoundaboutCaverns.cs`): a cavern round a pillar of rock where there is rock from its floor to well over its crown; else, dry and shallow enough for cut and cover, a concrete box, round an island of ground or, when that is small, dug out whole with columns.
- **Refused, with the reason**: too soft and deep, too little ground or rock over it, under water without enough rock, something else in its way, or tunnels that would get too steep to reach the level ring. Lines in the way are moved at a price.
- **Price, days, upkeep and power**: one bill for the cavern, shared over the ring's segments by length (`RoadTunnel` with `Part`). Fans come from the length at which the tunnel rules ask for ventilation, an emergency exit (a shaft, or a gallery where it is too deep) from the length at which they ask for exits.
- The ring has a kerb strip instead of a pavement when none of its tunnels has a pavement.
- **Undo** within the undo minute, for its builder only. The tunnels it cut are laid as they were. What was set at the far junctions for those tunnels alone (lane rules, signal stages) is not put back. A ring that took another ring's place is not undone.

## Slip roads

A ramp that leaves or joins a tunnel at less than 30° gets a cavern that widens along it until the tubes part (at most 250 m), not a long rectangle. Its slope limit is that of its use (`TunnelUses`). It is drawn with the road tool in tunnel mode, to its own entrance or to another tunnel.

## Railway crossovers and branches

- `BuildTunnelCrossoverCommand(point)` lays a scissors crossover in a railway tunnel with two tracks. Twin bores get a cavern between them (a box when they were dug from the surface); two tracks in one bore need none. Both tracks are closed while the switches go in. The line's owner pays.
- `TunnelLine.Of(em, segments)` reads a tunnel's crossovers; `KeepsOneOpen(at, out from, out to)` says between which two one track stays open while the other is closed.
- Turnouts for a branch are the ordinary track junctions; below ground they get the same flared cavern as slip roads.
- Undo as for roundabouts; the tunnel stays cut in two where the crossover was.

## Ordinary junctions

- Lights, give-way rules, lane connections and stages work as on the ground.
- **Crossings**: none where the tunnels have no pavements. Where they do, no zebra of the game's own at a junction without lights: people cross without one. A crossing the player marks, or one with lights, is painted.
- **Turn pockets** are not added in tunnels: between twin bores the median is rock.
- **Changing lanes** is allowed over the last 300 m (estimate) before a junction of three or more roads, or drivers could not reach the lane of their turn. Everywhere else the tunnel rules' solid line holds.
- **Speed**: at most 60 km/h over the last 150 m (estimates) before lights, a roundabout or a line to give way at. Not for traffic with the right of way, nor where roads fork and join without stopping.
- Signals stand at the road's height in tunnels and on bridges, not on the ground above or below.

## Console

| Command | What it does | Where |
| --- | --- | --- |
| `road roundabout <size> here <depth>` | Places the roundabout where the camera looks, `<depth>` metres below the ground (up to 1000): on the tunnel or junction of tunnels at about that depth, or anew | Simulation, through the command queue (`BuildRoundaboutCommand`, `roads.build`) |
| `tunnel crossover` | Lists the crossovers of the railway tunnel where the camera looks, and what one more there would cost | This computer |
| `tunnel crossover build` | Builds a crossover there | Simulation, through the command queue (`BuildTunnelCrossoverCommand`, `roads.build`, or the state's permission for its railways) |

## Figures that are estimates

The least rock over a cavern for its span, the least pillar and island, the 300 m, 150 m and 60 km/h on the way to a junction, 10 m of plain track beside a crossover, and 14 days of works on its switches.

## Permissions (for GOVERNANCE.md)

`BuildTunnelCrossoverCommand`, `UndoTunnelCrossoverCommand` and `UndoRoundaboutBelowCommand` need `roads.build`, or `state.rail` / `state.roads` where the railway or road is the state's.
