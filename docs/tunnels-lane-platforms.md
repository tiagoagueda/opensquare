# Tunnels: platforms below ground (#1679, platforms lane)

To be folded into TUNNELS.md, TRANSIT.md, COMMANDS.md, RULESETS.md and SAVES.md. No new command-line switches.

## Seen from inside

Where platforms lie below ground, the bores that run through leave their lining out (`TunnelBore.Gaps`) and the station is a room of its own (`TunnelBore.Room`) with walls, floor, ceiling lamps and end walls with openings for the bores. The camera goes from tunnel through station to tunnel.

- `Core/Underground/StationRooms.cs` works out rooms and gaps; `Simulation/Underground/StationHalls.cs` gives it the halls: boxes and caverns of drawn platforms, old station boxes, stops and rescue platforms in tunnels.
- Boxes that overlap at one level (two facing platforms) become one room.
- Drawn platforms and their furniture are drawn as before. Old stations and halls dug at tunnels get plain platforms along the walls.

## Stops in road and tram tunnels

A bus station or tram stop at a road, bus road or tram tunnel already dug (`Core/Underground/TunnelHalls.cs`, `Simulation/Underground/TunnelHallEditor.cs`): a cavern in rock, a concrete box in soil, with a platform for each direction and stairs and lifts to the street.

- **Stop lanes** (buses and trams stop in their lane) or **bays** beside the road (buses only).
- **Refused, with the reason**: no tunnel, two decks, an immersed or floating tube, too short a stretch, a road where stopping is not allowed, bays in a tram tunnel, too little ground over it, soft ground, something in the way, more than 105 m deep, or no room for stairs in the street.
- The tunnel closes for the works, one bore at a time where the other can carry both ways. The city pays. The equipment joins the tunnel's, so upkeep, electricity and renewal follow.
- The stops are ordinary bus stops for lines and passengers. Passengers walk in by the stairs; the time inside counts.
- Taking away the last stop fills the hall in. Nothing is paid back.

## Rescue platforms

For railway tunnels of 20 km and more with a second bore or a service bore: a pair of narrow platforms, as in the Gotthard and Lötschberg base tunnels. Nobody gets on or off there in normal running.

A burning train that reaches a platform, or gets out, does less harm: a smaller chance of major damage, a shorter closure and a faster evacuation, by the share of the tunnel within reach. Old saves have none and change nothing. The line's owner pays.

## Platform screen doors

The leaves of both kinds slide with the doors of the train at their edge, above and below ground and in the inside view (`Core/Assets/ScreenDoorOpening.cs`). Every section beside the train opens; sections are 5 m apart whatever the train's doors. Rules are unchanged: one door layout at a platform, none for buses. They have no effect on ventilation cost or drag: no simple rule with a source was found.

## Monorail stations below ground

Each station can lie below ground, at least as deep as its hall and the ground over it need, at most 60 m. The hall holds both beams and both platforms; stairs and a lift come up in a small building and are priced as two exit shafts. End stations of a suspended monorail stay above ground, as its trains turn on a loop beyond them. Between a station below ground and the next the beam runs straight unless a dive is asked for.

## Console

| Command | What it does |
| --- | --- |
| `tunnel stop [lanes\|bays] [metres] [build]` | Price, days or the reason against a stop in the tunnel where the camera looks; `build` builds it |
| `tunnel rescue [build]` | The same for rescue platforms |
| `monorail straddle\|suspended ... tunnel [<depth>\|- ...] stations <depth>\|- ...` | After `stations`, metres below ground for each station: 0 as shallow as it can be, `-` above ground, the last for the rest |

Command: `BuildTunnelPlatformsCommand(point, kind, length, stopType)`. `AddMonorailLineCommand` has `StationDepths`.

## Ruleset (table `tunnels.running`)

| Key | Default | Meaning |
| --- | --- | --- |
| `rescue_platform_from` | 20000 | Tunnel length from which they are offered, m |
| `rescue_platform_length` | 450 | Platform length, m |
| `rescue_platform_reach` | 20000 | How far a burning train still runs, m |
| `rescue_fire_share` | 0.5 | Closure and evacuation time left where a platform is in reach |
| `rescue_damage_share` | 0.5 | Chance of major damage left there |

## Save

Section `underground.tunnel-halls`, version 1, order 593: halls dug at tunnels, their way, stairs and works. Monorail stations need nothing new.

## Limits

- No undo command for stops and rescue platforms.
- A hall is kept by its place. A road relaid through one is refused as running into a station; a junction made later inside a hall is not checked.
