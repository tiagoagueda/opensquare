#!/usr/bin/env python3
"""Tests of Tools/ci/check_third_party.py (issue #1019).

    python3 Tools/ci/test_check_third_party.py
"""

import hashlib
import os
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import check_third_party as ct  # noqa: E402

PROJECT = '<PackageReference Include="LibGit2Sharp" Version="0.32.0" />'


class CheckThirdPartyTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)

    def write(self, name, data):
        path = os.path.join(self.dir.name, name)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "wb") as f:
            f.write(data)

    def entry(self, name, sha, package="Thing", version="1.0"):
        return {"path": name, "package": package, "version": version, "sha256": sha}

    def test_real_file_and_lfs_pointer_both_match(self):
        data = b"binary bytes"
        sha = hashlib.sha256(data).hexdigest()
        self.write("a/real.dll", data)
        self.write("a/pointer.dll", ("version https://git-lfs.github.com/spec/v1\noid sha256:%s\nsize 12\n" % sha).encode())
        found = ct.problems([self.entry("a/real.dll", sha), self.entry("a/pointer.dll", sha)], self.dir.name)
        self.assertEqual(found, [])

    def test_a_replaced_file_is_found(self):
        self.write("a.dll", b"new bytes")
        found = ct.problems([self.entry("a.dll", hashlib.sha256(b"old bytes").hexdigest())], self.dir.name)
        self.assertEqual(len(found), 1)
        self.assertIn("CREDITS.md", found[0])

    def test_a_missing_file_is_found(self):
        self.assertIn("missing", ct.problems([self.entry("gone.dll", "0" * 64)], self.dir.name)[0])

    def test_libgit2sharp_versions_must_agree(self):
        sha = hashlib.sha256(b"x").hexdigest()
        self.write("l.dll", b"x")
        entry = self.entry("l.dll", sha, "LibGit2Sharp", "0.32.0")
        self.assertEqual(ct.problems([entry], self.dir.name, PROJECT), [])
        self.assertIn("0.33.0", ct.problems([entry], self.dir.name, PROJECT.replace("0.32.0", "0.33.0"))[0])

    def test_the_repository_matches_its_list(self):
        self.assertEqual(ct.main(), 0)


if __name__ == "__main__":
    unittest.main()
