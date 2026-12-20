#!/usr/bin/env python3
"""Tests of Tools/ci/check_workflows.py (issue #1042). No network.

    python3 Tools/ci/test_check_workflows.py
"""

import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import check_workflows as cw  # noqa: E402

GUARD = "github.repository == 'tiagoagueda/opensquare' && (github.event_name == 'push' || github.event_name == 'workflow_dispatch')"


def read(name):
    with open(os.path.join(cw.REPO_ROOT, ".forgejo", "workflows", name), encoding="utf-8") as f:
        return f.read()


class RepositoryTests(unittest.TestCase):
    def test_the_repository_passes(self):
        files = cw.workflow_files()
        self.assertGreaterEqual(len(files), 3)
        for path in files:
            with open(path, encoding="utf-8") as f:
                self.assertEqual(cw.check_text(f.read(), path), [], path)

    def test_the_unity_jobs_are_host_jobs_with_the_guard(self):
        flow = cw.parse_workflow(read("unity.yml"))
        self.assertEqual(sorted(flow["events"]), ["push", "workflow_dispatch"])
        self.assertEqual(flow["jobs"]["editmode"]["runs-on"], ["unity"])
        self.assertIsNone(cw.guard_problem(flow["jobs"]["editmode"]["if"]))
        release = cw.parse_workflow(read("release.yml"))
        self.assertIsNone(cw.guard_problem(release["jobs"]["build"]["if"]))
        self.assertTrue(release["jobs"]["plan"]["container"])

    def test_the_pull_request_workflow_runs_only_in_containers(self):
        flow = cw.parse_workflow(read("dotnet-tests.yml"))
        self.assertIn("pull_request", flow["events"])
        for name, job in flow["jobs"].items():
            self.assertTrue(cw.is_container_job(job) and job["container"], name)


    def test_the_full_run_of_a_pull_request_is_asked_for_from_a_container(self):
        # unity-pr.yml holds a token that may write: a container job, for this repository's
        # branches only, running the base branch's script, never the pull request's (issue #1303).
        text = read("unity-pr.yml")
        flow = cw.parse_workflow(text)
        self.assertEqual(flow["events"], ["pull_request"])
        self.assertTrue(cw.is_container_job(flow["jobs"]["full"]) and flow["jobs"]["full"]["container"])
        self.assertIn("github.event.pull_request.head.repo.full_name == github.repository", text)
        self.assertIn("ref: ${{ github.event.pull_request.base.sha }}", text)
        self.assertTrue(cw.check_text(text.replace("runs-on: ubuntu-latest", "runs-on: unity"), "unity-pr.yml"))


class ExploitTests(unittest.TestCase):
    """The scan's scenario: a pull request edits a workflow of its own head commit."""

    def test_pull_request_workflow_sent_to_the_unity_runner(self):
        # One line changed in dotnet-tests.yml: runs-on: unity, plus a pwsh step.
        text = read("dotnet-tests.yml").replace("runs-on: ubuntu-latest", "runs-on: unity", 1)
        problems = cw.check_text(text, "dotnet-tests.yml")
        self.assertTrue(any("host runner (unity)" in p and "pull_request" in p for p in problems), problems)

    def test_new_workflow_on_pull_request_with_a_copied_guard(self):
        text = ("name: Lint\non:\n  pull_request:\njobs:\n  lint:\n"
                "    if: " + GUARD + "\n    runs-on: [unity, windows]\n    steps:\n"
                "      - shell: pwsh\n        run: whoami\n")
        problems = cw.check_text(text, "lint.yml")
        self.assertTrue(any("started by pull_request" in p for p in problems), problems)

    def test_pull_request_target_and_inline_triggers(self):
        for on in ("on: [push, pull_request_target]", "on: pull_request", "'on':\n  - push\n  - pull_request"):
            text = "%s\njobs:\n  a:\n    if: %s\n    runs-on: unity\n" % (on, GUARD)
            self.assertTrue(cw.check_text(text, "x.yml"), on)

    def test_pull_request_trigger_added_to_unity_yml(self):
        text = read("unity.yml").replace("  workflow_dispatch:\n", "  workflow_dispatch:\n  pull_request:\n", 1)
        self.assertTrue(cw.check_text(text, "unity.yml"))

    def test_guard_removed_or_widened(self):
        base = "on:\n  push:\njobs:\n  a:\n%s    runs-on: unity\n"
        self.assertEqual(cw.check_text(base % ("    if: " + GUARD + "\n"), "x.yml"), [])
        for bad in ("", "    if: always()\n",
                    "    if: github.event_name == 'push'\n",
                    "    if: github.repository == 'tiagoagueda/opensquare' || github.event_name == 'push'\n",
                    "    if: github.repository == 'tiagoagueda/opensquare' && github.event_name == 'pull_request'\n",
                    "    if: " + GUARD + " || true\n",
                    "    if: " + GUARD + " && !cancelled() || always()\n",
                    "    if: github.repository == 'someone/fork' && github.event_name == 'push'\n"):
            self.assertTrue(cw.check_text(base % bad, "x.yml"), bad)
        # More && narrows it, and ${{ }} around it is the same test.
        narrow = "    if: ${{ " + GUARD + " && (github.ref == 'refs/heads/main' || github.event_name == 'workflow_dispatch') }}\n"
        self.assertEqual(cw.check_text(base % narrow, "x.yml"), [])

    def test_container_label_without_a_container(self):
        text = "on:\n  pull_request:\njobs:\n  a:\n    runs-on: ubuntu-latest\n    steps: []\n"
        problems = cw.check_text(text, "x.yml")
        self.assertTrue(any("no container" in p for p in problems), problems)

    def test_expression_label_is_a_host_job(self):
        text = "on:\n  pull_request:\njobs:\n  a:\n    runs-on: ${{ matrix.runner }}\n"
        self.assertTrue(cw.check_text(text, "x.yml"))

    def test_block_scalars_and_comments_are_not_read_as_keys(self):
        text = ("on:\n  push:  # not on pull_request\njobs:\n  a:\n    if: " + GUARD + "\n"
                "    runs-on: unity\n    steps:\n      - run: |\n          on:\n            pull_request:\n"
                "          runs-on: ubuntu-latest\n")
        flow = cw.parse_workflow(text)
        self.assertEqual(flow["events"], ["push"])
        self.assertEqual(cw.check_text(text, "x.yml"), [])


if __name__ == "__main__":
    unittest.main()
