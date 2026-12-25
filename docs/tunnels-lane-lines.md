# Tunnels for funiculars, monorails, paths and canals (#1679, lane "lines")

Notes to fold into TUNNELS, COMMANDS, RULESETS and SAVES.

## Lines the road network does not carry

A funicular, a monorail and a canal tunnel keep their tunnels on their own entity (`LineTunnels`): pieces of bore with
their entrances, price, equipment and works. They use the same ground, water, dig methods, prices, days, clash checks,
upkeep rules and tunnel view as roads and railways. The approaches are graded as open cuttings down to each entrance; a
road or railway in the way of a cutting, or water, refuses the line. A line does not run while its tunnels are dug.
Equipment is renewed when the rules say so. Electricity is booked with the upkeep.

A shift in the bore (a passing loop, a station cavern) is priced by its extra cross-section: an estimate.

### Funiculars

- Each station and each bend may lie at a depth, so the line can end inside the hill or go right through it.
- The grade is even between those points; the line must climb all the way, within its type's steepest grade.
- The passing loop may be below ground, in a wider bore. A station 5 m down or more has an entrance building, stairs and a
  lift, priced as two exit shafts. 60 m is the deepest.
- Street funiculars never go into a tunnel.

### Monorails

- Between two stations the beam goes straight on through a hill, or dives under the lowest ground between them.
- Both beams share one bore. No piers stand in the tunnel or in its cuttings.
- Stations stay above ground. No switch, branch or depot can leave a beam that runs in the ground, and a line with a
  tunnel has stations of its own at both ends.

### Canals

- A canal tunnel joins two still waters whose levels differ by 0.3 m at most, for boats up to a waterway class (CEMT I to Va).
- Boats go one way at a time in turns; a tunnel made for two lets them pass. One way at a time, 3 km is the longest.
- Boats sail at 4 km/h inside (an estimate). Boats too wide, deep or tall for the class are routed another way.
- Its water is a level stretch of its own. It takes no part in the water simulation: nothing flows through it, floods do
  not pass, and it feeds no lock.

## Foot and cycle tunnels

Drawn with the road tool's tunnel mode and a footway section. They are always lit, have no car limits, may be 8 % steep
and need 0.6 m of ground over them. A path drawn across a street or railway dives under it and comes up again.
They may be shut at night; the hours follow the calendar only at paces where a day lasts 8 minutes or more.

## Trams and bus roads

Texts, grades and limits follow the use; the length limits of road tunnels and the fans are for roads. Wires hang from the
roof as in road tunnels. `StreetEnds.Of` tells whether an end lies in a street, for the ramp entrance.

## Console

| Command | What it does |
| --- | --- |
| `tunnel hours <from> <to>` / `tunnel hours always` | Shuts the foot or cycle tunnel where the camera looks between two times of day, or opens it always |
| `funicular ... tunnel [<from depth> <to depth> [<bend depth>\|- ...]]` | Builds a funicular that may go into the ground; depths in metres at each end and bend |
| `monorail straddle\|suspended ... tunnel [<depth>\|- ...]` | After the points: 0 goes straight on through hills, more dives so many metres; one number for each pair of stations, the last for the rest, `-` for none |
| `canaltunnel` | Lists the canal tunnels |
| `canaltunnel <class 1-5> [twoway] [towpath] <x1> <z1> <x2> <z2>...` | Digs a canal tunnel, both ends in water |
| `canaltunnel remove <number>` | Fills one in |

There are no new command-line switches.

## Ruleset

`tunnels.uses.foot_cycle.max_grade` is now 0.08 by default (it was 0.05). No new keys. The share of the entrance price that a use pays
(`PortalShare`: funicular 0.5, foot and cycle 0.2, canal 0.5) has no key.

## Saves

| Section | Version | What is new |
| --- | --- | --- |
| `roads.path-tunnel-hours` | 1 (new) | Hours of foot and cycle tunnels |
| funiculars | 4 | Grades and tunnels |
| `transport.monorails` | 6 | Tunnels, after each line's calls |
| `water.canal-tunnels` | 1 (new) | Canal tunnels |

Older saves open unchanged, without tunnels on these lines. A canal tunnel's lane is saved with the boats' network
(`shipping.boats`, unchanged) and made again when it is missing.
