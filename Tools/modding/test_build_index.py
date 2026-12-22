#!/usr/bin/env python3
"""Tests of Tools/modding/build_index.py against hostile packages (issue #1072). No network.

    python3 Tools/modding/test_build_index.py
"""

import contextlib
import io
import json
import os
import pathlib
import sys
import tempfile
import unittest
import zipfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_index as bi  # noqa: E402


def osmod(folder, name, manifest, extra=None, compression=zipfile.ZIP_DEFLATED):
    path = pathlib.Path(folder) / name
    with zipfile.ZipFile(path, "w", compression) as z:
        z.writestr("manifest.toml", manifest)
        for entry, data in (extra or {}).items():
            z.writestr(entry, data)
    return path


GOOD = 'id = "someone.good"\nversion = "1.0.0"\nname = "Good"\ngame = ">=0.1.0"\n'


class BuildIndexTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.folder = pathlib.Path(self.dir.name)
        osmod(self.folder, "someone.good-1.0.0.osmod", GOOD)

    def tearDown(self):
        self.dir.cleanup()

    def build(self):
        err = io.StringIO()
        with contextlib.redirect_stderr(err), contextlib.redirect_stdout(io.StringIO()):
            code = bi.main([str(self.folder)])
        index_path = self.folder / "index.json"
        index = json.loads(index_path.read_text(encoding="utf-8")) if index_path.exists() else None
        return code, index, err.getvalue()

    def ids(self, index):
        return [p["id"] for p in index["packages"]]

    def test_a_good_package_is_indexed(self):
        code, index, _ = self.build()
        self.assertEqual(code, 0)
        self.assertEqual(self.ids(index), ["someone.good"])
        self.assertEqual(index["packages"][0]["versions"][0]["game"], ">=0.1.0")

    def test_huge_description_is_clipped(self):
        # F98: a 17 MB description, a few kilobytes once compressed.
        osmod(self.folder, "someone.big-1.0.0.osmod",
              'id = "someone.big"\nversion = "1.0.0"\nname = "%s"\nauthor = "%s"\ndescription = """%s"""\n'
              % ("n" * 1000, "a" * 1000, "x" * 900_000))
        code, index, _ = self.build()
        self.assertEqual(code, 0)
        big = next(p for p in index["packages"] if p["id"] == "someone.big")
        self.assertEqual((len(big["name"]), len(big["author"]), len(big["description"])), (200, 200, 4000))

    def test_too_many_dependencies_skip_the_file(self):
        deps = "".join('"dep.p%d" = "*"\n' % i for i in range(bi.MAX_RELATIONS + 1))
        osmod(self.folder, "someone.deps-1.0.0.osmod",
              'id = "someone.deps"\nversion = "1.0.0"\n[dependencies]\n' + deps)
        code, index, err = self.build()
        self.assertEqual(self.ids(index), ["someone.good"])
        self.assertIn("skipped someone.deps-1.0.0.osmod", err)

    def test_manifest_bomb_is_skipped_without_reading_it_all(self):
        # F99: a manifest that inflates far past the bound (header honest here).
        osmod(self.folder, "someone.bomb-1.0.0.osmod", 'id = "someone.bomb"\nversion = "1.0.0"\n#' + " " * (3 << 20))
        code, index, err = self.build()
        self.assertEqual(code, 0)
        self.assertEqual(self.ids(index), ["someone.good"])
        self.assertIn("larger than 1 MB", err)

    def test_lying_header_is_still_bounded(self):
        # The entry's size in the archive says 10 bytes; the stream holds 3 MB.
        path = osmod(self.folder, "someone.liar-1.0.0.osmod", 'id = "someone.liar"\n#' + " " * (3 << 20))
        with zipfile.ZipFile(path) as z:
            info = z.getinfo("manifest.toml")
            info.file_size = 10
            with self.assertRaises(Exception):
                bi.read_bounded(z, "manifest.toml", bi.MAX_TOML_BYTES)

    def test_hostile_types_and_encodings_are_skipped(self):
        cases = {
            "someone.kind-1.0.0.osmod": 'id = "someone.kind"\nversion = "1.0.0"\nkind = 5\n',
            "someone.name-1.0.0.osmod": ('id = "someone.name"\nversion = "1.0.0"\nname = ["a"]\n',
                                         {"languages/pt.po": 'msgid "a"\nmsgstr "b"\n'}),
            "someone.id-1.0.0.osmod": 'id = 7\nversion = "1.0.0"\n',
            "someone.deptype-1.0.0.osmod": 'id = "someone.deptype"\nversion = "1.0.0"\ndependencies = 3\n',
            "someone.game-1.0.0.osmod": 'id = "someone.game"\nversion = "1.0.0"\ngame = 1\n',
        }
        for name, content in cases.items():
            manifest, extra = content if isinstance(content, tuple) else (content, None)
            osmod(self.folder, name, manifest, extra)
        # Not UTF-8.
        osmod(self.folder, "someone.latin-1.0.0.osmod", 'id = "someone.latin"\nversion = "1.0.0"\nname = "\xe9"\n'
              .encode("latin-1"))
        # Not a zip at all, and a zip with no manifest.
        (self.folder / "someone.junk-1.0.0.osmod").write_bytes(b"not a zip")
        with zipfile.ZipFile(self.folder / "someone.empty-1.0.0.osmod", "w") as z:
            z.writestr("readme.txt", "hi")
        code, index, err = self.build()
        self.assertEqual(code, 0, err)
        self.assertEqual(self.ids(index), ["someone.good"])
        for name in list(cases) + ["someone.latin-1.0.0.osmod", "someone.junk-1.0.0.osmod",
                                   "someone.empty-1.0.0.osmod"]:
            self.assertIn("skipped " + name, err)

    def test_unexpected_error_skips_only_that_file(self):
        real = bi.read_package

        def flaky(path):
            if "boom" in path.name:
                raise MemoryError("out of memory")
            return real(path)

        osmod(self.folder, "someone.boom-1.0.0.osmod", 'id = "someone.boom"\nversion = "1.0.0"\n')
        bi.read_package = flaky
        try:
            code, index, err = self.build()
        finally:
            bi.read_package = real
        self.assertEqual(code, 0)
        self.assertEqual(self.ids(index), ["someone.good"])
        self.assertIn("MemoryError", err)

    def test_index_over_the_game_limit_is_not_written(self):
        old = bi.MAX_INDEX_BYTES
        bi.MAX_INDEX_BYTES = 200
        try:
            code, index, err = self.build()
        finally:
            bi.MAX_INDEX_BYTES = old
        self.assertEqual(code, 1)
        self.assertIsNone(index)
        self.assertIn("not written", err)

    def test_a_version_with_a_line_break_is_not_a_version(self):
        # #1067 F63: a line break in a version makes the signed verification text ambiguous.
        self.assertIsNone(bi.version_key("1.0.0-a\nid x"))
        self.assertIsNone(bi.version_key("1.0.0-a b"))
        self.assertIsNotNone(bi.version_key("1.0.0-beta.1"))

    def test_a_verified_object_with_a_line_break_is_refused(self):
        good = {"game": "0.5.0", "passed": True, "checked": "2026-11-28T10:30:00Z", "failures": ["one"],
                "signer": "Signer", "key": "rsa:AQAB:xx", "signature": "AAAA"}
        self.assertIsNotNone(bi.check_verified(dict(good)))
        self.assertIsNone(bi.check_verified({**good, "signer": "Sig\nner"}))
        self.assertIsNone(bi.check_verified({**good, "failures": ["a\nfailure x"]}))
        self.assertIsNone(bi.check_verified({**good, "game": "0.5.0-a\nb"}))


if __name__ == "__main__":
    unittest.main()
