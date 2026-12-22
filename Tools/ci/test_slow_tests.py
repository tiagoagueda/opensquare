#!/usr/bin/env python3
"""Tests of Tools/ci/slow_tests.py and rerun_for_pull_request.py (issue #1303). No network.

    python3 Tools/ci/test_slow_tests.py
"""

import io
import os
import sys
import unittest
import urllib.error
import xml.etree.ElementTree as ET
from contextlib import redirect_stdout
from unittest import mock

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import rerun_for_pull_request as rerun  # noqa: E402
import slow_tests  # noqa: E402

MARK = '<properties><property name="Category" value="Slow" /></properties>'


def case(name, took, inside=""):
    return '<test-case classname="T.%s" methodname="%s" duration="%s">%s</test-case>' % (
        name.split(".")[0], name.split(".")[1], took, inside)


class SlowTestsTests(unittest.TestCase):
    def report(self, *inside):
        return "\n".join(slow_tests.report(ET.fromstring("<test-run>%s</test-run>" % "".join(inside))))

    def test_a_slow_test_without_the_mark_and_a_quick_one_with_it(self):
        text = self.report(case("A.Long", "7,25"), case("A.Known", "9.5", MARK), case("A.Quick", "0.2", MARK),
                           case("A.Middling", "4.9"))
        self.assertIn("7.2 s  T.A.Long", text)
        self.assertIn("0.2 s  T.A.Quick", text)
        self.assertNotIn("Known", text)
        self.assertNotIn("Middling", text)

    def test_a_marked_fixture_keeps_its_quick_tests(self):
        text = self.report('<test-suite type="TestFixture">', MARK, case("B.Quick", "0.1"), case("B.Long", "60"),
                           "</test-suite>")
        self.assertEqual(text, "The tests marked Slow are the slow ones.")

    def test_a_marked_method_with_cases_counts_its_slowest(self):
        text = self.report('<test-suite type="ParameterizedMethod">', MARK, case("C.Cases", "0.1"),
                           case("C.Cases", "8"), "</test-suite>")
        self.assertEqual(text, "The tests marked Slow are the slow ones.")

    def test_a_missing_file_never_fails_the_run(self):
        with redirect_stdout(io.StringIO()):
            self.assertEqual(slow_tests.main(["no-such-file.xml"]), 0)
            self.assertEqual(slow_tests.main([]), 0)


class RerunTests(unittest.TestCase):
    def run_with(self, status, after="cancelled", event="push", error=None):
        """What it asked the server to do, and its exit status, for one run in this state."""
        calls = []
        row = {"id": 70, "index_in_repo": 7, "commit_sha": "abc", "workflow_id": "unity.yml",
               "trigger_event": event, "status": status}

        def call(path, method="GET"):
            if method == "POST":
                calls.append(path)
                if error:
                    raise error
                return None
            return {"workflow_runs": [row] if status else None} if "?" in path else dict(row, status=after)

        with mock.patch.object(rerun, "call", call), mock.patch.dict(os.environ, HEAD_SHA="abc"), \
                redirect_stdout(io.StringIO()):
            return calls, rerun.main(pause=0)

    def test_each_state(self):
        self.assertEqual(self.run_with("success"), (["actions/runs/70/rerun"], 0))
        self.assertEqual(self.run_with("failure"), (["actions/runs/70/rerun"], 0))
        self.assertEqual(self.run_with("waiting"), ([], 0))
        self.assertEqual(self.run_with("running"), (["actions/runs/70/cancel", "actions/runs/70/rerun"], 0))
        self.assertEqual(self.run_with(None), ([], 0))
        self.assertEqual(self.run_with("success", event="workflow_dispatch"), ([], 0))

    def test_a_refusal_fails_loudly(self):
        refused = urllib.error.HTTPError("u", 403, "Forbidden", {}, None)
        self.addCleanup(refused.close)
        self.assertEqual(self.run_with("success", error=refused), (["actions/runs/70/rerun"], 1))


if __name__ == "__main__":
    unittest.main()
