#!/usr/bin/env python3
"""Tests of Tools/ci/slow_tests.py and rerun_for_pull_request.py (issue #1303). No network.

    python3 Tools/ci/test_slow_tests.py
"""

import io
import json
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
    def run_with(self, status, tier="fast", job=None, others=(), event="push", error=None):
        """What it asked the server to do, and its exit status, for one run in this state."""
        calls = []

        def row(number, event, status):
            return {"id": number, "index_in_repo": number, "commit_sha": "abc", "workflow_id": "unity.yml",
                    "trigger_event": event, "status": status}

        rows = [row(70, event, status)] + [row(80 + i, *other) for i, other in enumerate(others)]

        def fetch(path, method="GET"):
            if method == "POST":
                calls.append(path)
                if error:
                    raise error
                return ""
            if path.endswith("/logs"):
                return "2027-01-02T00:00:00Z Test tier: %s (why)" % tier if tier else "checking out"
            if path.endswith("/jobs"):
                return json.dumps([{"id": 1, "name": "Does this change need Unity?", "status": "success"},
                                   {"id": 2, "name": rerun.JOB, "status": job or status}])
            return json.dumps({"workflow_runs": rows if status else None} if "?" in path else row(70, event, "cancelled"))

        with mock.patch.object(rerun, "fetch", fetch), mock.patch.dict(os.environ, HEAD_SHA="abc"), \
                redirect_stdout(io.StringIO()):
            return calls, rerun.main(pause=0)

    RERUN = ["actions/runs/70/rerun"]

    def test_a_fast_run_starts_again(self):
        self.assertEqual(self.run_with("success"), (self.RERUN, 0))
        self.assertEqual(self.run_with("failure"), (self.RERUN, 0))
        self.assertEqual(self.run_with("running"), (["actions/runs/70/cancel"] + self.RERUN, 0))

    def test_a_run_that_waits_or_has_not_chosen_is_left_alone(self):
        self.assertEqual(self.run_with("waiting"), ([], 0))
        self.assertEqual(self.run_with("running", job="blocked"), ([], 0))
        self.assertEqual(self.run_with("running", tier=None), ([], 0))

    def test_a_new_description_does_not_restart_a_full_run(self):
        for status in ("running", "success", "failure"):
            self.assertEqual(self.run_with(status, tier="full"), ([], 0), status)

    def test_a_cancelled_run_starts_again_unless_one_by_hand_took_its_place(self):
        for tier in ("full", "fast", None):
            self.assertEqual(self.run_with("cancelled", tier=tier), (self.RERUN, 0), tier)
        self.assertEqual(self.run_with("cancelled", others=[("workflow_dispatch", "waiting")]), ([], 0))
        self.assertEqual(self.run_with("success", others=[("workflow_dispatch", "success")]), ([], 0))
        self.assertEqual(self.run_with("success", others=[("workflow_dispatch", "cancelled")]), (self.RERUN, 0))

    def test_nothing_to_restart(self):
        self.assertEqual(self.run_with(None), ([], 0))
        self.assertEqual(self.run_with("success", event="workflow_dispatch"), ([], 0))
        self.assertEqual(self.run_with("success", job="skipped"), ([], 0))

    def test_the_job_has_the_workflows_name(self):
        path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", ".forgejo", "workflows", "unity.yml")
        with open(path, encoding="utf-8") as f:
            self.assertIn("    name: %s\n" % rerun.JOB, f.read())

    def test_a_refusal_fails_loudly(self):
        refused = urllib.error.HTTPError("u", 403, "Forbidden", {}, None)
        self.addCleanup(refused.close)
        self.assertEqual(self.run_with("success", error=refused), (self.RERUN, 1))


if __name__ == "__main__":
    unittest.main()
