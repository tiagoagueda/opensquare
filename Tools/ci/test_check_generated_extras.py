#!/usr/bin/env python3
"""Tests of the checks for what the generators check does not cover (issue #1036).

    python3 Tools/ci/test_check_generated_extras.py

Covers Tools/ci/check_pictures.py (with Tools/assets/pictures_sources.py), Tools/ci/check_audio.py,
Tools/people/tables.py --check, Tools/people/countries.py --check and Tools/icon/draw_icon.py --check.
"""

import hashlib
import json
import os
import sys
import tempfile
import unittest
from decimal import Decimal
from unittest import mock

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
for sub in ("Tools/ci", "Tools/assets", "Tools/people", "Tools/icon"):
    sys.path.insert(0, os.path.join(REPO, sub))
import asset_pictures  # noqa: E402
import check_audio  # noqa: E402
import check_pictures  # noqa: E402
import countries  # noqa: E402
import draw_icon  # noqa: E402
import pictures_sources as ps  # noqa: E402
import tables  # noqa: E402


class Temp(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)

    def write(self, name, data):
        path = os.path.join(self.dir.name, name)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "wb") as f:
            f.write(data)
        return path

    def model(self, name, data):
        package, asset = name.split("/", 1)
        self.write("%s/assets/%s/model.glb" % (package, asset), data)


class PictureTests(Temp):
    def test_a_changed_model_names_its_pictures_only(self):
        self.model("core.x/bus", b"one")
        self.model("core.x/tram", b"two")
        manifest = {"pictures": {"dock/a": ps.entry(["core.x/bus"], self.dir.name),
                                 "dock/b": ps.entry(["core.x/tram"], self.dir.name)}}
        self.assertEqual(ps.stale(manifest, self.dir.name), [])
        self.model("core.x/bus", b"changed")
        self.assertEqual(ps.stale(manifest, self.dir.name), [("dock/a", "core.x/bus changed")])

    def test_a_removed_model_is_named(self):
        self.model("core.x/bus", b"one")
        manifest = {"pictures": {"dock/a": ps.entry(["core.x/bus"], self.dir.name)}}
        os.remove(ps.model_path("core.x/bus", self.dir.name))
        self.assertEqual(ps.stale(manifest, self.dir.name), [("dock/a", "core.x/bus is gone")])

    def test_an_lfs_pointer_hashes_as_the_file_behind_it(self):
        real = b"the real glb bytes"
        sha = hashlib.sha256(real).hexdigest()
        self.model("core.x/real", real)
        self.model("core.x/pointer", ("version https://git-lfs.github.com/spec/v1\noid sha256:%s\nsize 18\n" % sha).encode())
        self.assertEqual(ps.file_hash(ps.model_path("core.x/real", self.dir.name)), sha)
        self.assertEqual(ps.file_hash(ps.model_path("core.x/pointer", self.dir.name)), sha)

    def test_a_missing_png_is_named_but_a_glyph_needs_none(self):
        manifest = {"pictures": {"dock/a": {"models": {}}, "glyph/x": {"models": {}}}}
        out = os.path.join(self.dir.name, "pictures")
        self.assertEqual(check_pictures.problems(manifest, self.dir.name, out), ["dock/a: the picture is missing: render it"])
        self.write("pictures/dock/a.png", b"png")
        self.assertEqual(check_pictures.problems(manifest, self.dir.name, out), [])

    def test_an_assets_own_picture_is_in_its_folder_and_named_by_it(self):
        manifest = {"pictures": {"asset/core.x/bus": {"models": {}}}}
        self.assertEqual(check_pictures.problems(manifest, self.dir.name), ["asset/core.x/bus: the picture is missing: render it"])
        self.write("core.x/assets/bus/picture.png", b"png")
        self.write("core.x/assets/bus/asset.toml", b'id = "bus"\n')
        self.assertEqual(len(check_pictures.problems(manifest, self.dir.name)), 1)
        self.write("core.x/assets/bus/asset.toml", b'id = "bus"\npicture = "picture.png"\n')
        self.assertEqual(check_pictures.problems(manifest, self.dir.name), [])

    def test_every_asset_that_ships_a_picture_is_rendered(self):
        keys = asset_pictures.keys()
        self.assertEqual(len(keys), 26 + 45 + 6 + 9)
        self.assertEqual(check_pictures.unrendered({"pictures": {k: {} for k in keys}}), [])
        self.assertEqual(len(check_pictures.unrendered({"pictures": {k: {} for k in keys[1:]}})), 1)
        self.assertEqual(check_pictures.unrendered(ps.load()), [])

    def test_the_generators_name_the_picture_of_the_assets_that_ship_one(self):
        toml = 'id = "x"\nmodel_units = "m"\nwidth_m = 1.0\n'
        self.assertEqual(asset_pictures.with_picture(toml, "core.europe-airports", "hangar"), toml)
        self.assertIn('model_units = "m"\npicture = "picture.png"\nwidth_m', asset_pictures.with_picture(toml, "core.europe-airports", "papi"))

    def test_the_committed_manifest_covers_every_picture_key(self):
        manifest = ps.load()
        self.assertGreater(len(manifest["pictures"]), 300)
        self.assertIn("dock/roads", manifest["pictures"])
        self.assertEqual(check_pictures.problems(manifest), [])


class AudioTests(Temp):
    def stamp(self, synth, sounds):
        return self.write("synth.sha256", json.dumps({"synth.py": check_audio.source_hash(synth), "sounds": sounds}).encode())

    def test_a_current_stamp_passes_and_a_changed_script_fails(self):
        synth = self.write("synth.py", b"print(1)\n")
        self.write("core.audio/a.ogg", b"x")
        stamp = self.stamp(synth, 1)
        folder = os.path.join(self.dir.name, "core.audio")
        self.assertEqual(check_audio.problems(stamp, synth, folder), [])
        self.write("synth.py", b"print(2)\n")
        self.assertEqual(check_audio.problems(stamp, synth, folder), ["Tools/audio/synth.py changed since the sounds were made"])

    def test_line_endings_do_not_change_the_hash(self):
        a = self.write("a.py", b"x\ny\n")
        b = self.write("b.py", b"x\r\ny\r\n")
        self.assertEqual(check_audio.source_hash(a), check_audio.source_hash(b))

    def test_a_sound_that_came_or_went_fails(self):
        synth = self.write("synth.py", b"print(1)\n")
        self.write("core.audio/a.ogg", b"x")
        stamp = self.stamp(synth, 2)
        found = check_audio.problems(stamp, synth, os.path.join(self.dir.name, "core.audio"))
        self.assertEqual(len(found), 1)
        self.assertIn("1 .ogg", found[0])

    def test_a_missing_stamp_fails(self):
        self.assertEqual(len(check_audio.problems(os.path.join(self.dir.name, "none"))), 1)

    def test_the_committed_stamp_matches(self):
        self.assertEqual(check_audio.problems(), [])


class TablesTests(Temp):
    def test_the_committed_source_holds_the_computed_tables(self):
        self.assertEqual(tables.check(), 0)

    def test_a_changed_number_is_found(self):
        with open(tables.DEMOGRAPHY, encoding="utf-8") as f:
            text = f.read()
        want = tables.tables()["s_DailyBirth"][0]
        path = self.write("Demography.cs", text.replace(str(want), str(want + 1), 1).encode())
        self.assertEqual(tables.check(path), 1)

    def test_every_table_is_read_from_the_source(self):
        found = tables.in_source()
        self.assertEqual([len(found[n]) for n in sorted(found)], [35, 111, 111])


class CountryTests(Temp):
    def test_the_committed_files_are_what_the_recorded_tables_make(self):
        self.assertEqual(countries.differences(countries.load()), [])

    def test_a_changed_figure_names_its_file(self):
        table = countries.load()
        values, source, year, stand_in = table["PT", "life_expectancy"]
        table["PT", "life_expectancy"] = ([values[0] + 1, values[1]], source, year, stand_in)
        found = countries.differences(table)
        self.assertEqual(len(found), 1)
        self.assertIn("europe.toml", found[0])

    def test_shares_that_do_not_add_to_100_are_refused(self):
        table = {("PT", "ages"): ([10, 10, 10, 10, 10, 10], "wpp2024", 2025, False)}
        self.assertEqual(countries.problems(table), ["PT ages: does not add to 100"])

    def test_percentages_add_to_100(self):
        self.assertEqual(countries.percents([1, 1, 1]), [34, 33, 33])

    def households(self, *rows):
        """The household figures countries.py takes from rows of (code, year, average, four sizes, four kinds)."""
        names = ("ISO2 Code", "Reference year", "Average household size (number of members)", "1 member",
                 "2-3 members", "4-5 members", "6 or more members", "One-person", "Couple only", "Couple with children",
                 "Single parent with children")
        sheet = [dict(enumerate(row)) for row in (names,) + rows]
        table = {}
        with mock.patch.object(countries, "xlsx_rows", lambda path, name: iter(sheet)):
            countries.households("", table, {"AA": Decimal(300), "BB": Decimal(300)})
        return table

    def test_an_average_its_own_sizes_contradict_gives_way_to_the_row_before(self):
        kinds = (2, 3, 40, 5)
        table = self.households(("AA", 2013, 6.8, 1, 13, 25, 61) + kinds, ("AA", 2017, 0.81, 2, 16, 27, 55) + kinds)
        self.assertEqual(table["AA", "household_size"][0::2], ([680], 2013))
        self.assertEqual(table["AA", "household_sizes"][0::2], ([2, 16, 27, 55], 2017))

    def test_the_world_counts_households_not_people(self):
        # 300 people in homes of 2 and 300 in homes of 6: 150 and 50 homes, so 600 people in 200.
        table = self.households(("AA", 2020, 2, 40, 50, 10, 0, 40, 20, 20, 10), ("BB", 2020, 6, 0, 10, 30, 60, 0, 0, 40, 0))
        self.assertEqual(table["world", "household_size"][0], [300])
        self.assertEqual(table["world", "household_sizes"][0], [30, 40, 15, 15])


class IconTests(unittest.TestCase):
    def test_the_committed_svgs_are_what_the_script_draws(self):
        self.assertEqual(draw_icon.check(), 0)


if __name__ == "__main__":
    unittest.main()
