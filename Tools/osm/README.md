# OSM QA for motorway and trunk data

Some import failures are faults in the OpenStreetMap data, not in the importer. `motorway_check.py` finds the data faults (after [checkautopista2](https://github.com/k1wiosm/checkautopista2)) so a failed route in the network audit can be labelled "OSM data" or "import". It reads local files only and never downloads anything.

## Run

```
uv run -q --no-project --python 3.11 --with osmium python Tools/osm/motorway_check.py <extract>.osm.pbf \
    --bbox 38.675 -9.198 38.765 -9.082 --centre 38.72 -9.14 --out osm_defects.tsv
```

- `--bbox SOUTH WEST NORTH EAST` in degrees. Only defects inside it are written; a way that reaches into the box is read whole.
- `--centre LAT LON` is the map centre (the same centre the import uses), so places come out in the game's map metres. Default: the middle of the box.
- `--out` defaults to `osm_defects.tsv`. The counts by kind are printed.
- `.osm` files work too. The big extract is read in three light passes (ways, nodes, the other highways), with no node index.

Output columns: `kind`, `osm_ids` (`way/1;node/2`), `x`, `z` (map metres: x east, z north, as `OsmStreetNetwork.Project` does), `lat`, `lon`, `note`. Rows are sorted, so a run is repeatable.

## Rules

From checkautopista2:
- `exit-no-ref`: a `motorway_junction` with neither `ref` nor `noref=yes`.
- `exit-no-name`: no `destination`, `exit_to` or `name`.
- `exit-off-road`: a `motorway_junction` on no motorway, trunk or link way.
- `lanes-missing`, `maxspeed-missing`: a motorway or trunk way without `lanes` (or `lanes:forward`/`:backward`), or without `maxspeed` (or `:forward`/`:backward`).
- `link-direction`: a one-way link that leaves, or joins, a one-way main road against that road's direction of travel.

More:
- `link-open-end`: an end of a `*_link` way that no other highway uses.
- `lane-tag-count`: `turn:lanes`, `change:lanes`, `width:lanes` or `destination:lanes` (also `:forward`/`:backward`) with a different number of `|` entries than `lanes` (or `lanes:forward`/`:backward`).
- `lane-balance`: at a node of one-way ways with a link and three or more arms, lanes in and lanes out differ by 2 or more (one lane of drop or gain is allowed). Needs `lanes` on every arm.
- `placement-invalid`: `placement` that is not `left_of:N`, `right_of:N` or `middle_of:N`, or whose lane N is not in `lanes`.
- `placement-jump`: `placement` read as a sideways offset (lane widths of 3.5 m, left of the carriageway's centre) moves by more than half a lane between two joined one-way pieces of the same class. A piece without `placement` counts as centred. `transition` is skipped.
- `trunk-link-no-oneway`: `trunk_link` without `oneway`, or with `oneway=no`.
- `carriageways-cross`: two one-way motorway or trunk ways with the same `ref`, on the same layer and not bridges or tunnels, whose lines cross with no shared node.
- `carriageways-touch`: such ways that share a node and meet head on there.

A motorway is one-way by default, a trunk is not. `oneway=-1` is read as reversed.

## Join with the audit

```
uv run -q --no-project --python 3.11 python Tools/osm/label_breaks.py breaks.tsv osm_defects.tsv [--within 10]
```

Writes `breaks_labelled.tsv`: each break plus `label` (`OSM data` when a defect lies within `--within` metres, default 10; `import` when none does; `unplaced` when the break has no place), the nearest defect's `osm_defect` kind, its `osm_defect_ids` and `osm_defect_m`. The audit's columns are found by header name: `x` and `z` (also `place_x`/`place_z`, `x_m`/`z_m`); other columns, such as the cause, are carried through. Use the same `--centre` as the import.

## Tests

```
uv run -q --no-project --python 3.11 --with osmium --with pytest python -m pytest Tools/osm
```

One tiny hand-written `.osm` per rule is in `fixtures/`.

## Height fixtures

The Unity-free tests of the motorway height plan (#1254, `DotNet/OpenSquare.Pure.Tests/HeightFixtures`) read a clip and the ground under it, both in `DotNet/OpenSquare.Pure.Tests/Fixtures/Heights`. The boxes are in `height_clips.tsv`.

```
uv run -q --no-project --python 3.11 --with osmium python Tools/osm/cut_clips.py --extract <extract>.osm.pbf \
    --boxes Tools/osm/height_clips.tsv --out DotNet/OpenSquare.Pure.Tests/Fixtures/Heights
uv run -q --no-project --python 3.11 --with tifffile --with imagecodecs --with numpy python Tools/osm/cut_ground.py \
    --tiles <the game's Cache>/copernicus
```

`cut_ground.py` writes `<name>.ground`: the Copernicus GLO-30 heights over the box and 100 m round it, from a tile already on disk (the game's own cache). It never downloads anything. The junction clips in `Fixtures/Osm` that the two-level tests read (`TwoLevelRoomTests`, #1205) have a `.ground` beside them too, made the same way with `--out` there.
