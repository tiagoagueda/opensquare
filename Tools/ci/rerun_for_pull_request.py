#!/usr/bin/env python3
"""Runs a branch's Unity tests again, in full, when its pull request opens (issue #1303; docs/CI.md, "Test tiers").

    python3 Tools/ci/rerun_for_pull_request.py

A push to a branch with no open pull request runs only the fast tier. This
restarts that push's own run: it now finds the pull request open and plays every
test, and its result stays in the commit's one "(push)" status. (A run started
through the dispatch API would leave the commit no status at all.)

    FORGEJO_URL, FORGEJO_REPO   the server, and owner/name
    FORGEJO_TOKEN               a token that may restart runs: the workflow's own
    HEAD_SHA                    the pull request's head commit

A run still waiting for a runner is left alone, since it will find the pull
request itself. One in progress is cancelled first. Standard library only.
"""

import json
import os
import sys
import time
import urllib.error
import urllib.request

WORKFLOW = "unity.yml"
WAITING = ("waiting", "blocked")
ENDED = ("success", "failure", "cancelled", "skipped")


def call(path, method="GET"):
    url = "%s/api/v1/repos/%s/%s" % (os.environ["FORGEJO_URL"].rstrip("/"), os.environ["FORGEJO_REPO"], path)
    request = urllib.request.Request(url, method=method, headers={
        "User-Agent": "opensquare-ci", "Accept": "application/json",
        "Authorization": "token " + os.environ["FORGEJO_TOKEN"]})
    with urllib.request.urlopen(request, timeout=30) as response:
        body = response.read()
    return json.loads(body) if body.strip() else None


def push_run(sha):
    """The newest run of the Unity workflow for a push of this commit, or None."""
    runs = call("actions/runs?workflow_id=%s&head_sha=%s&limit=50" % (WORKFLOW, sha))["workflow_runs"] or []
    runs = [r for r in runs if r["commit_sha"] == sha and r["workflow_id"] == WORKFLOW and r["trigger_event"] == "push"]
    return max(runs, key=lambda r: r["id"]) if runs else None


def main(pause=5):
    sha = os.environ["HEAD_SHA"]
    try:
        run = push_run(sha)
        if run is None:
            print("No Unity run for a push of %s: nothing to run again." % sha)
            return 0
        name = "Unity run %d" % run["index_in_repo"]
        if run["status"] in WAITING:
            print("%s has not started: it will find the pull request and play every test." % name)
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
