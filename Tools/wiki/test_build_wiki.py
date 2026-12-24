#!/usr/bin/env python3
"""Tests of how Tools/wiki/build_wiki.py groups the packages (issue #1476). No network, no wiki checkout.

    python3 Tools/wiki/test_build_wiki.py
"""

import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_wiki as bw  # noqa: E402


class Pack:
    def __init__(self, id, name=None, assets=1):
        self.id, self.name, self.assets = id, name or id, [None] * assets


class Groups(unittest.TestCase):
    def test_a_new_pack_finds_its_group_by_its_id(self):
        self.assertEqual(bw.group_of("core.landmarks-atlantis"), "Landmarks")
        self.assertEqual(bw.group_of("core.vehicles-atlantis"), "Vehicles")
        self.assertEqual(bw.group_of("core.region-atlantis"), "World regions")
        self.assertEqual(bw.group_of("core.europe-city"), "Buildings")
        self.assertEqual(bw.group_of("core.atlantis"), "Other")

    def test_the_named_packs_come_first_and_the_rest_by_name(self):
        packs = [Pack("core.landmarks-b", "Zed"), Pack("core.landmarks-a", "alpha"), Pack("core.europe-landmarks", "Zz"),
                 Pack("core.atlantis"), Pack("core.landmarks-empty", assets=0)]
        self.assertEqual([(g, [p.id for p in members]) for g, _, members in bw.grouped(packs)],
                         [("Landmarks", ["core.europe-landmarks", "core.landmarks-a", "core.landmarks-b"]), ("Other", ["core.atlantis"])])

    def test_every_shipped_pack_with_models_stands_once_in_a_named_group(self):
        packs = [Pack(i) for i in sorted(os.listdir(bw.PACKAGES)) if os.path.isdir(os.path.join(bw.PACKAGES, i, "assets"))]
        groups = bw.grouped(packs)
        self.assertEqual(sorted(p.id for _, _, members in groups for p in members), [p.id for p in packs])
        self.assertEqual([p.id for g, _, members in groups if g == "Other" for p in members], ["core.nature"])
        shipped = set(os.listdir(bw.PACKAGES))
        self.assertEqual([i for g in bw.GROUPS for i in g[2] if i not in shipped], [], "named but not shipped")


if __name__ == "__main__":
    unittest.main()
