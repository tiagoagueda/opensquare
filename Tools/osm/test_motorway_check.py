"""pytest of motorway_check.py and label_breaks.py on tiny hand-written .osm fixtures (issue #1241).

    uv run -q --no-project --python 3.11 --with osmium --with pytest python -m pytest Tools/osm
"""

import math
import os
import sys

import pytest

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
pytest.importorskip("osmium")
import label_breaks as lb  # noqa: E402
import motorway_check as mc  # noqa: E402

CENTRE = (38.72, -9.14)


def run(name, bbox=None):
    defects, _ = mc.check(os.path.join(HERE, "fixtures", name + ".osm"), bbox, CENTRE)
    return defects


def kinds(defects, only=None):
    """(kind, ids) pairs, of the given kinds only (a fixture is written for one rule, others may fire on it too)."""
    return sorted((d.kind, d.ids) for d in defects if only is None or d.kind in only)


def test_projection_matches_the_importer():
    # Same numbers as the C# test TheProjectionMatchesTheMapImporter (LandmarksPackTests): centre 38.7110, -9.1370.
    x, z = mc.project(38.7272065, -9.1890835, (38.7110, -9.1370))
    assert z == pytest.approx((38.7272065 - 38.7110) * 111_320.0, abs=1e-6)
    assert x == pytest.approx((-9.1890835 + 9.1370) * 111_320.0 * math.cos(38.7272065 * math.pi / 180), abs=1e-6)


def test_exits():
    assert kinds(run("exits"), ("exit-no-ref", "exit-no-name", "exit-off-road")) == [
        ("exit-no-name", "node/3"),
        ("exit-no-ref", "node/3"),
        ("exit-off-road", "node/5"),
    ]


def test_lanes_and_maxspeed_coverage():
    assert kinds(run("coverage")) == [("lanes-missing", "way/200"), ("maxspeed-missing", "way/201")]


def test_lane_tag_entries():
    got = [d for d in run("lane_tags") if d.kind == "lane-tag-count"]
    assert [d.ids for d in got] == ["way/300"] * 2
    notes = sorted(d.note for d in got)
    assert notes[0].startswith("change:lanes has 2 entries") and notes[1].startswith("width:lanes has 4 entries")


def test_links():
    assert kinds(run("links"), ("link-direction", "link-open-end", "trunk-link-no-oneway")) == [
        ("link-direction", "way/402;way/400;node/4"),
        ("link-open-end", "way/403;node/21"),
        ("link-open-end", "way/404;node/30"),
        ("link-open-end", "way/404;node/31"),
        ("trunk-link-no-oneway", "way/403"),
    ]


def test_lane_balance_allows_one_lane_of_gain_or_drop():
    got = [d for d in run("balance") if d.kind == "lane-balance"]
    assert len(got) == 1
    assert got[0].ids.startswith("node/5;") and got[0].note == "2 lanes in, 4 out"


def test_placement():
    assert kinds(run("placement"), ("placement-invalid", "placement-jump")) == [
        ("placement-invalid", "way/602"),
        ("placement-invalid", "way/603"),
        ("placement-jump", "way/600;way/601;node/2"),
    ]


def test_carriageways_cross_and_touch():
    assert kinds(run("carriageways"), ("carriageways-cross", "carriageways-touch")) == [
        ("carriageways-cross", "way/700;way/701"),
        ("carriageways-touch", "way/702;way/703;node/9"),
    ]


def test_only_defects_inside_the_box_are_written():
    # The exits fixture lies on 38.72; a box north of it holds only the off-road exit at 38.73.
    got = run("exits", (38.725, -9.15, 38.735, -9.13))
    assert kinds(got, ("exit-off-road", "exit-no-ref")) == [("exit-off-road", "node/5")]


def test_places_are_map_metres(tmp_path):
    defects = run("exits")
    out = tmp_path / "d.tsv"
    mc.write(defects, CENTRE, out)
    rows = [line.split("\t") for line in out.read_text(encoding="utf-8").splitlines()]
    assert rows[0] == list(mc.COLUMNS)
    node3 = next(r for r in rows[1:] if r[1] == "node/3")
    assert float(node3[2]) == pytest.approx(2 * 0.001 * 111_320.0 * math.cos(38.72 * math.pi / 180), abs=0.1)
    assert float(node3[3]) == pytest.approx(0.0, abs=0.1)


def test_label_breaks(tmp_path):
    defects = tmp_path / "osm_defects.tsv"
    defects.write_text("kind\tosm_ids\tx\tz\tnote\nlink-open-end\tway/9;node/4\t100.0\t200.0\tn\n", encoding="utf-8")
    breaks = tmp_path / "breaks.tsv"
    breaks.write_text(
        "rank\tnode\tx\ty\tz\tcause\trank_routes\n"
        "1\t7\t104.0\t5\t203.0\tlost join\t12\n"  # 5 m away
        "2\t8\t150.0\t5\t200.0\trefused piece\t3\n"  # 50 m away
        "3\t9\t\t\t\tmissing turn\t1\n",
        encoding="utf-8",
    )
    out = tmp_path / "out.tsv"
    counts = lb.label(str(breaks), str(defects), str(out), 10.0)
    assert counts == {"OSM data": 1, "import": 1, "unplaced": 1}
    rows = [line.split("\t") for line in out.read_text(encoding="utf-8").splitlines()]
    assert rows[0][-4:] == list(lb.ADDED)
    assert rows[1][-4:] == ["OSM data", "link-open-end", "way/9;node/4", "5.0"]
    assert rows[2][-4] == "import" and rows[3][-4] == "unplaced"
