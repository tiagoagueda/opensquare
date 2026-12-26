#!/usr/bin/env python3
"""Tests of the shipped bridges' foundations (issue #1686): Tools/assets/bridge_foundations.py and its tool.

    python3 Tools/foundations/test_bridge_foundations.py
"""

import contextlib
import io
import json
import os
import tempfile
import types
import unittest

import bridge_foundations_tool as tool
from bridge_foundations_tool import bf

OUTLINE = "footprint = [[-5.0, -50.0], [5.0, -50.0], [5.0, 50.0], [-5.0, 50.0]]"
TEXT = f"""id = "old-bridge"
type = "landmark"

[underground]
basement_levels = 0
depth_m = 4.0
{OUTLINE}

[clearance]
solids = [[-3.0, -40.0, 1.0, 1.0, 9.0], [3.0, -40.0, 1.0, 1.0, 9.0], [0.0, 40.0, 4.0, 2.0, 9.0], [0.0, 48.0, 4.0, 2.0, 9.0]]

[deck-road]
network = "road"
"""


def group(**kw):
    return {"name": "piers", "type": "piles", "width_m": 10, "length_m": 5, "depth_m": 12.5, "basis": "estimated", "source": "", "note": "", **kw}


ENTRY = {"asset": "old-bridge", "also": [], "groups": [group(solids=[[0, 1]], per="pier"), group(solids=[2], per="solid", heading_deg=4)],
         "extra": [{"x": 0, "z": 80, "width_m": 8, "length_m": 30, "depth_m": 20, "type": "anchorage", "basis": "estimated", "note": ""}],
         "not_ground": [3]}
FLOATS = {**ENTRY, "groups": [], "extra": [], "not_ground": [0, 1, 2, 3]}


class Foundations(unittest.TestCase):
    def test_takes_the_place_of_the_outline(self):
        out = bf.with_foundations("old-bridge", TEXT, {"old-bridge": ENTRY})
        line = "foundations = [[0.0, -40.0, 5.0, 2.5, 12.5], [0.0, 40.0, 5.0, 2.5, 12.5, 4.0], [0.0, 80.0, 4.0, 15.0, 20.0]]"
        self.assertEqual(out, TEXT.replace(OUTLINE, line))
        self.assertEqual(bf.with_foundations("old-bridge", out, {"old-bridge": ENTRY}), out, "written twice it is the same")

    def test_floating_and_unknown(self):
        self.assertIn("\nfoundations = []\n", bf.with_foundations("old-bridge", TEXT, {"old-bridge": FLOATS}))
        self.assertEqual(bf.with_foundations("old-bridge", TEXT, {}), TEXT)

    def test_an_entry_for_another_model_is_left_out_and_said(self):
        for solids in ([0, 1, 2, 4], [0, 1], [0, 1, 2, 2]):
            entry, err = {**ENTRY, "groups": [group(solids=solids, per="solid")]}, io.StringIO()
            with contextlib.redirect_stderr(err):
                self.assertEqual(bf.with_foundations("old-bridge", TEXT, {"old-bridge": entry}), TEXT)
            self.assertIn("old-bridge: left without foundations", err.getvalue())

    def test_turned_foundations_lie_as_their_piers(self):
        # A deck that runs from (0, 0) towards +x and +z, 30 degrees from +z; its piers one box each, then two across it.
        single = [[10.0 * k, 17.32 * k, 1.0, 1.0, 9.0] for k in range(4)]
        pairs = [s for k in range(4) for s in ([10.0 * k + 4.33, 17.32 * k - 2.5, 1.0, 1.0, 9.0], [10.0 * k - 4.33, 17.32 * k + 2.5, 1.0, 1.0, 9.0])]
        for heading, wrong in ((30, 0), (-150, 0), (-30, 4)):
            one = {"asset": "a", "groups": [group(solids=[0, 1, 2, 3], per="solid", heading_deg=heading)]}
            two = {"asset": "a", "groups": [group(solids=[[0, 1], [2, 3], [4, 5], [6, 7]], per="pier", heading_deg=heading)]}
            self.assertEqual(len(bf.misturned(one, single)), wrong, heading)
            self.assertEqual(len(bf.misturned(two, pairs)), wrong, heading)

    def test_a_frame_goes_by_its_sides(self):
        # Four legs 25 m apart across and 20 m along, turned 4 degrees: Great Seto's pier 4P. Its diagonal says 39.
        legs = [[35.16, -93.94, 1.9, 1.9, 73.0], [10.21, -92.24, 1.9, 1.9, 73.0], [36.44, -73.76, 1.9, 1.9, 73.0], [11.47, -72.46, 1.9, 1.9, 73.0]]
        for heading, wrong in ((5, 0), (-5, 0), (25, 1), (-20, 1), (39, 1)):
            entry = {"groups": [{"name": "frame", "solids": [[0, 1, 2, 3]], "per": "pier", "width_m": 34, "length_m": 36, "depth_m": 10, "heading_deg": heading}]}
            self.assertEqual(len(bf.misturned(entry, legs)), wrong, heading)

    def test_join_replaces_and_keeps(self):
        data = bf.DATA
        with tempfile.TemporaryDirectory() as folder, contextlib.redirect_stdout(io.StringIO()):
            try:
                bf.DATA = os.path.join(folder, "data.json")
                for entry in ({**ENTRY, "also": ["old-bridge-1900"]}, FLOATS):
                    path = os.path.join(folder, "research.json")
                    with open(path, "w", encoding="utf-8") as f:
                        json.dump([entry], f)
                    tool.join(types.SimpleNamespace(files=[path]))
                found = bf.load(bf.DATA)
            finally:
                bf.DATA = data
        self.assertEqual(found["old-bridge"]["groups"], [])
        self.assertEqual(found["old-bridge-1900"]["groups"], ENTRY["groups"], "every field kept")

    def test_shipped_data(self):
        entries = bf.load()
        self.assertGreater(len(entries), 100)
        self.assertEqual([w for e in entries.values() for w in tool.wrong_figures(e)], [])


if __name__ == "__main__":
    unittest.main()
