# Tunnel forms, floating tunnels, prices and entrances (#1679)

## Forms

A tunnel has a form (`TunnelForm`, `Core/Underground/TunnelForms.cs`), picked by the game or asked for with `road form`.

| Form | What it is | Where |
| --- | --- | --- |
| Plain | Bores for the road or track alone | Everywhere |
| Service bore | A 4.8 m bore between twin bores, or beside a single one, as in the Channel Tunnel. Cross-passages lead to it and it replaces the escape gallery. In a box it is a 3 m passage between the two cells. | Roads and railways; not afloat; a box needs two cells |
| Shared box | One box with a road and a railway side by side and one wall between, as at Øresund | Made with `structure add` beside a tunnel dug from the surface or sunk; beside a bored one the new line gets a bore of its own |
| Two decks | One bore or box with a carriageway over the other, as the A86 Duplex and the Eurasia Tunnel. 3 m of clear height, vehicles up to 2.8 m, 70 km/h. | Divided roads (four lanes, or a median), bored or as a box |
| Flat arch | One wide arch, its rise 0.45 of half its width, at most 25 m wide | Blasted in rock |

Left to the game, main, high-speed and maglev lines from 30 km get a service bore when bored or blasted. Everything else gets plain bores. A method that cannot have the form says why, and the game recommends another.

Tunnels saved before forms were kept have plain bores.

## Floating tunnels

`road dig floating`. A tube hanging in open water at least 100 m deep, 25 m under the surface for ships and 5 m clear of the bed. Its ends are bored in the ground or dug from the surface; at most 400 m in one piece may lie between the ground and the open water. Cables hold it in water up to 600 m deep, floats in deeper water; `road mooring` picks. No floating tunnel has ever been built, so all its prices are estimates.

A road drawn across deep water with this method dives to the depth ships need, not under the bed.

## Entrances

Each end gets its own entrance, by the slope of the ground 20 m inwards, the ground there, and whether the first 50 m are dug from the surface. `road portals` sets the player's own. An end that goes on into another tunnel has no entrance and costs nothing. Roads from 80 km/h in tunnels from 1 km get daylight screens.

## Console

- `road dig floating`
- `road form auto|plain|service|decks|arch`
- `road mooring auto|cables|floats`
- `road fittings none|ducts|cooling` (several words may follow)
- `road portals <start> [<end>]`: a kind of entrance for both ends or one for each, a hood with its metres as `hood:40`; `auto` for the game's

## Ruleset keys, table `tunnels`

| Key | Default |
| --- | --- |
| `relief_duct_per_metre`, `cooling_per_metre` | 2 000, 4 750 € |
| `rail_service_bore_from` | 30 000 m |
| `service_bore_inner`, `service_cell_width` | 4.8, 3 m |
| `service_bore_setup`, `service_bore_per_metre` | 10 000 000, 22 000 € |
| `double_deck_clearance` | 3 m |
| `double_deck_per_metre` | 8 000 € |
| `double_deck_speed_limit` | 70 km/h |
| `flat_arch_max_span`, `flat_arch_premium` | 25 m, 0.2 |
| `immersed_max_water_depth` | 60 m |
| `floating_from_water_depth`, `floating_ship_depth`, `floating_bed_clearance` | 100, 25, 5 m |
| `floating_max_landfall`, `floating_tether_max_water` | 400, 600 m |
| `floating_upkeep_per_metre` | 3 000 € a year |

## Prices

Changed: boring in soil from 900 to 600 € a m³ and in soft rock from 800 to 550 €; blasting in soft rock from 450 to 500 €; immersed elements from 900 to 750 € a m³ of their true outside. Cut and cover, boring and blasting in hard rock are unchanged. Tunnels already built keep what they cost.

Millions of euros a kilometre in today's money, against what the game asks for a tunnel of the same length and lanes (`TunnelFormsTests.DiggingCostsAboutWhatRealTunnelsDid`). The sources and the original prices are in the comment of `DigRates`.

| Tunnel | Real | Game |
| --- | --- | --- |
| Westerschelde, 2+2, bored in soil | 172 | 244 |
| Katzenberg, two tracks, bored | 97 | 121 |
| HS2's guide, two tracks, bored in soft ground | 118 | 132 |
| Rennsteig, 2+2, blasted | 49 | 99 |
| Hamburg-Altona, 4+4, cut and cover, with the motorway's widening | 354 | 252 |
| Warnow, 2+2, immersed, 790 m | 527 | 294 |
| Drogden, scaled to 2+2 without its railway, immersed | 185 | 235 |

The game's road bores are larger than most (4.7 m of clear height, fans, a walkway each side), which is most of the difference at Westerschelde and Rennsteig.

Old prices were brought to today by construction costs: about 2.0 times from 1995-99, 1.85 from 2003, 1.65 from 2007, 1.5 from 2012 and 1.4 from 2015. These factors are estimates.

## Limits

- Traffic does not know the height limit of two decks: lorries still drive in.
- The lanes of a two-deck road stay side by side at one height in the road network. `TunnelSection.DeckShift` gives the move for drawing vehicles and markings on their decks; nothing uses it yet.
- A form or entrance asked for is not kept when a road is built by the state or through a lobby (`LobbyCommands` saves only the bridge type and the end heights).
