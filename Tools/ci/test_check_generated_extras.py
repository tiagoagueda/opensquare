#!/usr/bin/env python3
"""Tests of the checks for what the generators check does not cover (issue #1036).

    python3 Tools/ci/test_check_generated_extras.py

Covers Tools/ci/check_pictures.py (with Tools/assets/pictures_sources.py), Tools/ci/check_audio.py,
Tools/people/tables.py --check and Tools/icon/draw_icon.py --check.
"""

import hashlib
import json
import os
import sys
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
for sub in ("Tools/ci", "Tools/assets", "Tools/audio", "Tools/people", "Tools/icon"):
    sys.path.insert(0, os.path.join(REPO, sub))
import asset_pictures  # noqa: E402
import check_audio  # noqa: E402
import check_pictures  # noqa: E402
import draw_icon  # noqa: E402
import pictures_sources as ps  # noqa: E402
import sources  # noqa: E402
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
    """A package with one synthesised sound and one recording, with its list and stamp."""

    def setUp(self):
        super().setUp()
        self.folder = os.path.join(self.dir.name, "core.audio")
        self.write("core.audio/CREDITS.md", b"Made for OpenSquare: `sounds/*`.\n| `ambience/birds.ogg` | Ann |\n")
        self.synth = self.write("synth.py", b"print(1)\n")
        self.loops = self.write("loops.py", b"print(2)\n")
        self.files = {}
        self.add("sounds/a.ogg", b"a", origin="synth", author="OpenSquare", licence="CC0 1.0")
        self.add("ambience/birds.ogg", b"b", origin="recording", author="Ann", licence="CC BY 4.0",
                 page="https://example.org/birds", checked="2027-01-01", original_sha256="0" * 64)
        self.list = os.path.join(self.dir.name, "sources.json")
        self.stamp = self.write("synth.sha256", json.dumps({
            "synth.py": check_audio.source_hash(self.synth), "sounds": 1,
            "loop_recordings.py": check_audio.source_hash(self.loops)}).encode())

    def add(self, name, data, **entry):
        self.write("core.audio/" + name, data)
        self.files[name] = dict(entry, sha256=hashlib.sha256(data).hexdigest())

    def problems(self):
        sources.save(self.files, self.list)
        return check_audio.problems(self.list, self.folder, self.stamp, self.synth, self.loops)

    def one(self, text):
        found = self.problems()
        self.assertEqual(len(found), 1, found)
        self.assertIn(text, found[0])

    def test_a_listed_package_passes(self):
        self.assertEqual(self.problems(), [])

    def test_a_swapped_sound_fails(self):
        self.write("core.audio/sounds/a.ogg", b"another")
        self.one("another SHA-256")

    def test_an_lfs_pointer_agrees_with_its_file(self):
        oid = self.files["sounds/a.ogg"]["sha256"]
        self.write("core.audio/sounds/a.ogg",
                   ("version https://git-lfs.github.com/spec/v1\noid sha256:%s\nsize 1\n" % oid).encode())
        self.assertEqual(self.problems(), [])

    def test_an_unlisted_mp3_fails(self):
        self.write("core.audio/sounds/song.mp3", b"m")
        self.one("sounds/song.mp3: no entry")

    def test_a_listed_file_that_is_gone_fails(self):
        os.remove(os.path.join(self.folder, "ambience", "birds.ogg"))
        self.one("the file is gone")

    def test_only_cc0_public_domain_and_cc_by_pass(self):
        entry = self.files["ambience/birds.ogg"]
        for licence in ("CC0 1.0", "Public domain", "CC BY 3.0"):
            entry["licence"] = licence
            self.assertEqual(self.problems(), [], licence)
        for licence in ("CC BY-SA 4.0", "CC BY-NC 3.0", "CC BY", "royalty free"):
            entry["licence"] = licence
            self.one("is not CC0")
        entry["licence"] = ""
        self.one("no licence")

    def test_a_file_or_author_missing_from_the_credits_fails(self):
        self.files["ambience/birds.ogg"]["author"] = "Bob"
        self.one("does not name Bob")
        self.files["ambience/birds.ogg"]["author"] = "Ann"
        self.add("music/new.ogg", b"n", origin="download", author="Ann", licence="CC0 1.0",
                 page="https://example.org/new", checked="2027-01-01")
        self.one("music/new.ogg: CREDITS.md neither names it")

    def test_a_pattern_stays_in_its_folder(self):
        self.assertTrue(check_audio.covered("sounds/a.ogg", ["sounds/*"]))
        self.assertFalse(check_audio.covered("sounds/ui/a.ogg", ["sounds/*"]))

    def test_an_outside_file_needs_its_page_and_original(self):
        del self.files["ambience/birds.ogg"]["page"]
        self.one("no page")

    def test_a_new_recording_needs_no_synthesiser_run(self):
        self.write("core.audio/CREDITS.md", b"`sounds/*` `ambience/*.ogg` OpenSquare Ann\n")
        self.add("ambience/rain.ogg", b"r", origin="recording", author="Ann", licence="CC0 1.0",
                 page="https://example.org/rain", checked="2027-01-01", original_sha256="1" * 64)
        self.assertEqual(self.problems(), [])
        self.add("sounds/c.ogg", b"c", origin="synth", author="OpenSquare", licence="CC0 1.0")
        self.write("core.audio/CREDITS.md", b"`sounds/*` `ambience/*.ogg` OpenSquare Ann\n")
        self.one("2 synthesised files")

    def test_a_changed_script_fails(self):
        self.write("synth.py", b"print(3)\n")
        self.one("synth.py changed")
        self.write("synth.py", b"print(1)\n")
        self.write("loops.py", b"print(3)\n")
        self.one("loop_recordings.py changed")

    def test_a_version_named_by_hand_fails(self):
        self.files["sounds/a.ogg"]["recipe"] = "level"
        self.one("other versions")

    def test_choosing_a_version_lists_it_and_going_back_forgets_it(self):
        sources.save(self.files, self.list)
        self.write("core.audio/sounds/a.ogg", b"louder")
        sources.choose("sounds/a.ogg", "level", self.list, self.folder)
        entry = sources.load(self.list)["sounds/a.ogg"]
        self.assertEqual(entry["recipe"], "level")
        self.assertEqual(entry["sha256"], hashlib.sha256(b"louder").hexdigest())
        self.assertEqual(sources.recipe("sounds/a.ogg", self.list), "level")
        sources.choose("sounds/a.ogg", sources.FIRST, self.list, self.folder)
        self.assertEqual(sources.recipes(sources.load(self.list)), {})

    def test_choosing_a_new_sound_lists_it_as_ours(self):
        sources.save(self.files, self.list)
        self.assertEqual(sources.recipe("sounds/new.ogg", self.list), sources.FIRST)
        self.write("core.audio/sounds/new.ogg", b"n")
        sources.choose("sounds/new.ogg", "quay", self.list, self.folder)
        self.files = sources.load(self.list)
        self.assertEqual(self.files["sounds/new.ogg"]["origin"], "synth")
        with open(self.stamp, encoding="utf-8") as f:
            stamp = json.load(f)
        self.write("synth.sha256", json.dumps(dict(stamp, sounds=2, recipes={"sounds/new.ogg": "quay"})).encode())
        self.assertEqual(self.problems(), [])

    def test_line_endings_do_not_change_the_hash(self):
        a = self.write("a.py", b"x\ny\n")
        b = self.write("b.py", b"x\r\ny\r\n")
        self.assertEqual(check_audio.source_hash(a), check_audio.source_hash(b))

    def test_a_missing_list_or_stamp_fails(self):
        self.assertEqual(len(check_audio.problems(os.path.join(self.dir.name, "none"))), 1)
        os.remove(self.stamp)
        self.one("synth.sha256 is missing")

    def test_update_refreshes_listed_hashes_only(self):
        sources.save(self.files, self.list)
        self.write("core.audio/sounds/a.ogg", b"made again")
        self.write("core.audio/sounds/x.ogg", b"x")
        self.assertEqual(sources.update(self.list, self.folder), (["sounds/a.ogg"], ["sounds/x.ogg"], []))
        files = sources.load(self.list)
        self.assertEqual(files["sounds/a.ogg"]["sha256"], hashlib.sha256(b"made again").hexdigest())
        self.assertNotIn("sounds/x.ogg", files)

    def test_another_download_is_refused(self):
        self.files["ambience/birds.ogg"]["original_sha256"] = hashlib.sha256(b"original").hexdigest()
        sources.save(self.files, self.list)
        good = self.write("downloads/birds.wav", b"original")
        self.assertIsNone(sources.original_problem("ambience/birds.ogg", good, self.list))
        self.write("downloads/birds.wav", b"other")
        self.assertIn("another SHA-256", sources.original_problem("ambience/birds.ogg", good, self.list))
        self.assertIn("no original_sha256", sources.original_problem("sounds/a.ogg", good, self.list))

    def test_the_committed_sounds_pass(self):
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


class IconTests(unittest.TestCase):
    def test_the_committed_svgs_are_what_the_script_draws(self):
        self.assertEqual(draw_icon.check(), 0)


if __name__ == "__main__":
    unittest.main()
