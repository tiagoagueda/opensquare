#!/usr/bin/env python3
"""Tests of Tools/ci/needs_unity.py on small repositories made here (issue #1300). No network.

    python3 Tools/ci/test_needs_unity.py
"""

import os
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import needs_unity  # noqa: E402

PO = "Assets/StreamingAssets/Languages/pt-PT.po"
CODE = "Assets/OpenSquare/Core/Money.cs"


class NeedsUnityTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        self.addCleanup(folder.cleanup)
        self.repo = folder.name
        self.git("init", "--quiet", "--initial-branch=main")
        for key, value in (("user.name", "t"), ("user.email", "t@example.invalid"), ("commit.gpgsign", "false"),
                           ("core.autocrlf", "false"), ("uploadpack.allowFilter", "true"),
                           ("uploadpack.allowAnySHA1InWant", "true")):
            self.git("config", key, value)
        self.commit(CODE, "docs/ROADS.md", PO)
        self.git("checkout", "--quiet", "-b", "work")

    def git(self, *args):
        return subprocess.run(["git", "-C", self.repo, *args], check=True, capture_output=True, text=True).stdout.strip()

    def commit(self, *paths):
        for path in paths:
            full = os.path.join(self.repo, path)
            os.makedirs(os.path.dirname(full), exist_ok=True)
            with open(full, "a", encoding="utf-8") as f:
                f.write("a line of %s\n" % path)
        self.git("add", "-A")
        self.git("commit", "--quiet", "-m", "c")

    def needed(self, ref="refs/heads/work", event="push", url=None):
        url = url or "file:///" + self.repo.replace(os.sep, "/").lstrip("/")
        return needs_unity.decide(ref, self.git("rev-parse", "HEAD"), event, url)[0]

    def test_translations_docs_and_the_website_skip_it(self):
        self.commit(PO, "docs/design/NEW.md", "docs/images/a.png", "site/build.py", "README.md", ".github/README.md")
        self.assertFalse(self.needed())

    def test_main_and_runs_by_hand_never_skip_it(self):
        self.commit("docs/ROADS.md")
        self.assertTrue(self.needed(ref="refs/heads/main"))
        self.assertTrue(self.needed(event="workflow_dispatch"))

    def test_docs_after_code_still_need_it(self):
        self.commit(CODE)
        self.commit("docs/ROADS.md")
        self.assertTrue(self.needed())

    def test_what_main_got_meanwhile_does_not_count(self):
        self.commit("docs/ROADS.md")
        self.git("checkout", "--quiet", "main")
        self.commit("Assets/OpenSquare/Core/Other.cs")
        self.git("checkout", "--quiet", "work")
        self.assertFalse(self.needed())
        self.git("merge", "--quiet", "--no-edit", "main")
        self.assertFalse(self.needed())

    def test_code_moved_into_docs_needs_it(self):
        self.git("mv", CODE, "docs/Money.cs")
        self.git("commit", "--quiet", "-m", "c")
        self.assertTrue(self.needed())

    def test_files_that_only_look_alike_need_it(self):
        for path in ("Assets/StreamingAssets/Languages/opensquare.pot", PO + ".meta", "Tools/docs/a.md",
                     "Assets/docs/a.md", ".forgejo/workflows/unity.yml", "Tools/ci/check.sh"):
            self.assertIsNone(needs_unity.OUTSIDE.fullmatch(path), path)

    def test_no_change_or_no_answer_needs_it(self):
        self.assertTrue(self.needed())
        self.commit("docs/ROADS.md")
        self.assertTrue(self.needed(url="file:///no/such/repository"))


if __name__ == "__main__":
    unittest.main()
