#!/usr/bin/env python3
"""Tests of Tools/ci/vulnerable_packages.py's reading of dotnet's output (issue #1019).

    python3 Tools/ci/test_vulnerable_packages.py
"""

import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import vulnerable_packages as vp  # noqa: E402

CLEAN = "The given project `A` has no vulnerable packages given the current sources.\n" \
        "The given project `B` has no vulnerable packages given the current sources.\n"
DIRTY = CLEAN + "Project `C` has the following vulnerable packages\n   [net8.0]:\n   > Foo   1.0.0   High   https://example.org\n"


class VulnerablePackagesTests(unittest.TestCase):
    def test_clean_output_passes(self):
        self.assertTrue(vp.verdict(CLEAN)[0])

    def test_a_named_package_fails(self):
        self.assertFalse(vp.verdict(DIRTY)[0])

    def test_silence_does_not_pass(self):
        self.assertFalse(vp.verdict("error: unable to load the service index for source\n")[0])
        self.assertFalse(vp.verdict("")[0])


if __name__ == "__main__":
    unittest.main()
