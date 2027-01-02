#!/usr/bin/env python3
"""Runs a branch's Unity tests again, in full, when its pull request is ready (issues #1303, #1300; docs/CI.md, "Test tiers").

    python3 Tools/ci/rerun_for_pull_request.py

A push to a branch with no open pull request, or with one marked WIP, runs only
the fast tier. When a pull request opens without the mark, or loses it, this
restarts that push's own run: it now finds the pull request ready and plays every
test, and its result stays in the commit's one "(push)" status. (A run started
through the dispatch API would leave the commit no status at all.)

    FORGEJO_URL, FORGEJO_REPO   the server, and owner/name
    FORGEJO_TOKEN               a token that may restart runs: the workflow's own
    HEAD_SHA                    the pull request's head commit

Forgejo sends the same event for a new title and a new description, and does not
say which, so this asks what the run did and leaves it alone when it
  - skipped the Unity job (needs_unity.py),
  - waits for a runner, or has not chosen its tests yet: it will find the pull request itself,
  - plays or played every test, or a run started by hand does.
A fast run in progress is cancelled first. Standard library only.
"""

import json
import os
import re
import sys
import time
import urllib.error
import urllib.request

WORKFLOW = "unity.yml"
JOB = "Edit-mode tests and the Windows player"
TIER = re.compile(r"Test tier: (\w+)")
WAITING = ("waiting", "blocked")
ENDED = ("success", "failure", "cancelled", "skipped")


def fetch(path, method="GET"):
    url = "%s/api/v1/repos/%s/%s" % (os.environ["FORGEJO_URL"].rstrip("/"), os.environ["FORGEJO_REPO"], path)
    request = urllib.request.Request(url, method=method, headers={
        "User-Agent": "opensquare-ci", "Authorization": "token " + os.environ["FORGEJO_TOKEN"]})
    with urllib.request.urlopen(request, timeout=30) as response:
        return response.read().decode("utf-8", "replace")


def call(path, method="GET"):
    body = fetch(path, method)
    return json.loads(body) if body.strip() else None


def unity_runs(sha):
    """The Unity workflow's runs of this commit, the newest first."""
    runs = call("actions/runs?workflow_id=%s&head_sha=%s&limit=50" % (WORKFLOW, sha))["workflow_runs"] or []
    return sorted((r for r in runs if r["commit_sha"] == sha and r["workflow_id"] == WORKFLOW),
                  key=lambda r: r["id"], reverse=True)


def unity_job(run):
    """The run's Unity job, or None."""
    return next((j for j in call("actions/runs/%d/jobs" % run["id"]) or [] if j["name"] == JOB), None)


def tier(job):
    """The tests the job chose (full or fast), or None when its log does not say."""
    found = TIER.search(fetch("actions/jobs/%d/logs" % job["id"]))
    return found.group(1) if found else None


def why_not(run, job, by_hand, pause):
    """Why the run needs no restart, or None when it does."""
    if job is None:
        return None
    if job["status"] == "skipped":
        return "has nothing for Unity to test"
    if job["status"] in WAITING:
        return "has not started: it will find the pull request and play every test"
    if any(r["status"] != "cancelled" for r in by_hand):
        return "is not needed: a run started by hand plays every test"
    chosen = tier(job)
    if chosen is None and job["status"] not in ENDED:
        time.sleep(pause)  # it may have chosen a moment ago, with the line still on its way
        chosen = tier(job)
        if chosen is None:
            return "has not chosen its tests: it will find the pull request and play every test"
    return "plays every test already" if chosen == "full" and run["status"] != "cancelled" else None


def main(pause=5):
    try:
        runs = unity_runs(os.environ["HEAD_SHA"])
        run = next((r for r in runs if r["trigger_event"] == "push"), None)
        if run is None:
            print("No Unity run for a push of %s: nothing to run again." % os.environ["HEAD_SHA"])
            return 0
        name = "Unity run %d" % run["index_in_repo"]
        reason = why_not(run, unity_job(run), [r for r in runs if r["trigger_event"] == "workflow_dispatch"], pause)
        if reason:
            print("%s %s." % (name, reason))
            return 0
        if run["status"] not in ENDED:
            call("actions/runs/%d/cancel" % run["id"], "POST")
            print("%s was playing the fast tier: cancelled." % name)
            for _ in range(24):
                if call("actions/runs/%d" % run["id"])["status"] in ENDED:
                    break
                time.sleep(pause)
        call("actions/runs/%d/rerun" % run["id"], "POST")
        print("%s starts again, with every test." % name)
        return 0
    except (urllib.error.URLError, OSError) as e:
        print("Could not run the Unity tests again: %s" % e)
        print("Restart the commit's Unity run by hand (Actions tab, \"Re-run all jobs\").")
        return 1


if __name__ == "__main__":
    sys.exit(main())
