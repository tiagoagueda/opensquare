#!/usr/bin/env python3
"""Tests of Tools/ci/ci_times.py (issue #1301). No network.

    python3 Tools/ci/test_ci_times.py
"""

import datetime
import io
import json
import os
import sys
import unittest
from contextlib import redirect_stdout

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ci_times as ct  # noqa: E402

UNITY_LOG = """2026-12-20T07:01:51.1252438Z Results and log kept on FRIGG in C:\\Users\\x\\forgejo-ci\\results\\7
2026-12-20T07:30:00.0000000Z Timing: checkout 45 s, tests 2080 s, build 1140 s, total 3265 s
"""
DOTNET_LOG = """2026-12-20T10:43:16.0579189Z === Summary
2026-12-20T10:43:16.0579355Z tests          passed    607s
2026-12-20T10:43:16.0579513Z i18n           warned     59s
2026-12-20T10:43:16.0579583Z pure-sources   FAILED     70s
"""


def run(number, created, workflow="unity.yml", ref="main", event="push", status="success", wait=2, took=10):
    made = datetime.datetime.fromisoformat(created + "+00:00")
    started = made + datetime.timedelta(minutes=wait)

    def text(t):
        return t.isoformat().replace("+00:00", "Z")
    return {"id": number, "index_in_repo": number, "workflow_id": workflow, "prettyref": ref, "trigger_event": event,
            "status": status, "created": text(made), "started": text(started),
            "stopped": text(started + datetime.timedelta(minutes=took))}


class CiTimesTests(unittest.TestCase):
    def test_kind(self):
        self.assertEqual(ct.kind(run(1, "2026-12-10T10:00:00")), "main")
        self.assertEqual(ct.kind(run(1, "2026-12-10T10:00:00", ref="weblate")), "weblate")
        self.assertEqual(ct.kind(run(1, "2026-12-10T10:00:00", ref="ci/x")), "branch")
        self.assertEqual(ct.kind(run(1, "2026-12-10T10:00:00", ref="ci/x", event="workflow_dispatch")), "branch (manual)")
        self.assertEqual(ct.kind(run(1, "2026-12-10T10:00:00", ref="#12", event="pull_request")), "pull request")
        self.assertEqual(ct.kind(run(1, "2026-12-10T10:00:00", ref="v0.1.0-alpha")), "tag")

    def test_logs(self):
        self.assertEqual(ct.parse_log(UNITY_LOG), {"runner": "frigg", "tier": None, "parts": {
            "checkout": 45, "tests": 2080, "build": 1140, "total": 3265}})
        self.assertEqual(ct.parse_log(DOTNET_LOG), {"runner": None, "tier": None, "parts": {
            "tests": 607, "i18n": 59, "pure-sources": 70}})

    def test_the_tier_is_part_of_the_kind(self):
        row = ct.measure(run(1, "2026-12-10T10:00:00", ref="ci/x"), "Test tier: fast (no open pull request)\n" + UNITY_LOG)
        self.assertEqual((row["kind"], row["runner"]), ("branch, fast", "frigg"))

    def test_a_run_that_never_started_has_no_times(self):
        row = run(1, "2026-12-10T10:00:00", status="cancelled")
        row.update(started="1970-01-01T00:00:00Z", stopped=None)
        self.assertIsNone(ct.measure(row)["run"])
        self.assertIsNone(ct.measure(row)["wait"])

    def test_the_log_says_when_a_machine_took_the_job(self):
        row = ct.measure(run(1, "2026-12-10T10:00:00", ref="ci/x", wait=1, took=90),
                         "2026-12-10T11:01:00.5Z Runner received task\n" + UNITY_LOG)
        self.assertEqual((row["wait"], row["run"]), (61 * 60, 30 * 60))

    def test_percentile_is_a_measured_value(self):
        self.assertEqual(ct.percentile([5], 90), 5)
        self.assertEqual(ct.percentile(list(range(1, 11)), 90), 9)

    def test_report_over_two_pages(self):
        # 50 runs on the first page, newest first; one on the second, the day before the period's end.
        pages = {1: [run(100 - i, "2026-12-12T10:00:00", took=10) for i in range(50)],
                 2: [run(3, "2026-12-11T10:00:00", took=20), run(2, "2026-12-11T09:00:00", status="cancelled"),
                     run(1, "2026-12-01T10:00:00", took=500)]}

        def get(url):
            if url.endswith("/jobs"):
                return json.dumps([{"html_url": "https://x/runs/%s/jobs/0/attempt/2" % url.split("/")[-2]}])
            if "/api/" in url:
                return json.dumps({"workflow_runs": pages.get(int(url.rsplit("=", 1)[1]), [])})
            if "/runs/3/" in url:
                raise OSError("gone")
            return UNITY_LOG

        out = io.StringIO()
        with redirect_stdout(out):
            ct.main(["--since", "2026-12-11", "--until", "2026-12-12"], get)
        text = out.getvalue()
        self.assertIn("| unity.yml | main | frigg | 50 | 10.0 | 10.0 | 2.0 | 2.0 | 8.3 |", text)
        self.assertIn("| unity.yml | main | - | 1 | 20.0 |", text)
        self.assertIn("52 runs, 1 of them cancelled", text)
        self.assertIn("unity.yml, main, frigg: tests 2080 s, build 1140 s, checkout 45 s", text)


if __name__ == "__main__":
    unittest.main()
