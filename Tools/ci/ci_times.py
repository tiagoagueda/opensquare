#!/usr/bin/env python3
"""How long CI takes: medians per workflow, kind of ref and runner (issue #1301; docs/CI.md, "How long CI takes").

    python3 Tools/ci/ci_times.py                          # the last 7 days
    python3 Tools/ci/ci_times.py --since 2026-12-09 --until 2026-12-19
    python3 Tools/ci/ci_times.py --no-logs                # only the runs' own times, in seconds

Reads the Forgejo API (runs: when made, started and stopped) and, unless
--no-logs, each finished run's job log: which machine ran it, the checks'
summary (Tools/ci/check.sh) and the timing line (Tools/ci/run-timing.ps1).
Everything it reads is public, so it needs no token and takes none.

Cancelled runs are counted but not timed. Days are UTC, both ends included.
"run" is started to stopped, "wait" is made to started; a log's first line says when
a machine took the job, which for Unity is later than the run's own start (issue #1300).
Standard library only.
"""

import argparse
import collections
import concurrent.futures
import datetime
import json
import os
import re
import statistics
import sys
import urllib.request

SERVER = os.environ.get("FORGEJO_URL", "https://source.tiagoagueda.com").rstrip("/")
REPOSITORY = os.environ.get("FORGEJO_REPO", "tiagoagueda/opensquare")
PAGE = 50
UTC = datetime.timezone.utc

# The Windows runners say so in their log; the container runner has one machine (docs/CI.md, "The runners").
KEPT_ON = re.compile(r"Results and log kept on (\w+) in ")
TIER = re.compile(r"Test tier: (\w+)")
TIMING = re.compile(r"Timing: (.+)$", re.M)
PART = re.compile(r"([\w-]+) (\d+) s\b")
FIRST = re.compile(r"\A\ufeff?(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d)")
CHECK = re.compile(r"^(?:\S+Z )?([a-z][a-z0-9-]*) +(passed|warned|FAILED|skipped) +(\d+)s\s*$", re.M)


def fetch(url):
    request = urllib.request.Request(url, headers={"User-Agent": "opensquare-ci-times"})
    with urllib.request.urlopen(request, timeout=60) as response:
        return response.read().decode("utf-8", "replace")


def parse_time(text):
    """A datetime, or None for an empty or zero time (a run that never started)."""
    if not text or text.startswith(("0001", "1970")):
        return None
    return datetime.datetime.fromisoformat(text.replace("Z", "+00:00"))


def kind(run):
    """main, weblate, branch, pull request or tag; a run started by hand says so."""
    ref = run.get("prettyref") or ""
    if run.get("trigger_event", "").startswith("pull_request") or ref.startswith("#"):
        return "pull request"
    name = ref if ref in ("main", "weblate") else "tag" if re.match(r"v\d", ref) else "branch"
    return name + " (manual)" if run.get("trigger_event") == "workflow_dispatch" else name


def parse_log(text):
    """{"runner": name or None, "parts": {part: seconds}} of one job log."""
    kept = KEPT_ON.search(text)
    parts = {name: int(took) for name, _, took in CHECK.findall(text)}
    timing = TIMING.findall(text)
    if timing:
        parts.update((name, int(took)) for name, took in PART.findall(timing[-1]))
    tier = TIER.search(text)
    return {"runner": kept.group(1).lower() if kept else None, "tier": tier.group(1) if tier else None, "parts": parts}


def runs_between(since, until, get=fetch):
    """The runs made in the period, newest first. The API lists newest first, so it stops at the first older page."""
    found, page = [], 1
    while True:
        # A few pages at a time: each is about a megabyte.
        with concurrent.futures.ThreadPoolExecutor(4) as pool:
            urls = ["%s/api/v1/repos/%s/actions/runs?limit=%d&page=%d" % (SERVER, REPOSITORY, PAGE, p)
                    for p in range(page, page + 4)]
            pages = [json.loads(body).get("workflow_runs") or [] for body in pool.map(get, urls)]
        for rows in pages:
            found += [r for r in rows if since <= parse_time(r["created"]).date() <= until]
            if len(rows) < PAGE or parse_time(rows[-1]["created"]).date() < since:
                return list({r["id"]: r for r in found}.values())
        page += 4


def measure(run, log=None):
    """One run as the table needs it: workflow, kind, runner, run and wait in seconds, parts."""
    started, stopped = parse_time(run.get("started")), parse_time(run.get("stopped"))
    taken = FIRST.match(log or "")
    if taken and started and stopped and started < parse_time(taken.group(1) + "Z") < stopped:
        started = parse_time(taken.group(1) + "Z")
    said = parse_log(log) if log else {"runner": None, "tier": None, "parts": {}}
    return {"workflow": run["workflow_id"], "kind": kind(run) + (", " + said["tier"] if said["tier"] else ""), "status": run["status"],
            "runner": said["runner"] or "-", "parts": said["parts"],
            "run": (stopped - started).total_seconds() if started and stopped else None,
            "wait": (started - parse_time(run["created"])).total_seconds() if started else None}


def percentile(values, share):
    """The nearest-rank percentile: a value that was measured, never one in between."""
    ordered = sorted(values)
    return ordered[max(0, -(-len(ordered) * share // 100) - 1)]


def minutes(seconds):
    return "%.1f" % (seconds / 60)


def table(rows):
    """The report, as lines: one per workflow, kind and runner, then the median of each part."""
    groups = collections.defaultdict(list)
    for row in rows:
        groups[(row["workflow"], row["kind"], row["runner"])].append(row)
    lines = ["| Workflow | Ref | Runner | Runs | Run, median | p90 | Wait, median | p90 | Hours |",
             "| --- | --- | --- | --- | --- | --- | --- | --- | --- |"]
    parts = []
    for key, group in sorted(groups.items()):
        timed = [r for r in group if r["status"] in ("success", "failure") and r["run"] is not None]
        if not timed:
            continue
        run, wait = [r["run"] for r in timed], [r["wait"] for r in timed]
        lines.append("| %s | %s | %s | %d | %s | %s | %s | %s | %.1f |" % (
            key + (len(timed), minutes(statistics.median(run)), minutes(percentile(run, 90)),
                   minutes(statistics.median(wait)), minutes(percentile(wait, 90)), sum(run) / 3600)))
        seen = collections.defaultdict(list)
        for row in timed:
            for name, took in row["parts"].items():
                seen[name].append(took)
        # Only what takes time: a check of a few seconds says nothing.
        slow = [(statistics.median(v), n) for n, v in seen.items() if n != "total" and statistics.median(v) >= 5]
        if slow:
            parts.append("%s, %s, %s: %s" % (key + (", ".join("%s %d s" % (n, t) for t, n in sorted(slow, reverse=True)),)))
    cancelled = sum(r["status"] == "cancelled" for r in rows)
    return lines + ["", "Minutes, except Hours (runner-hours). %d runs, %d of them cancelled (not timed)." % (
        len(rows), cancelled)] + (["", "Parts, median:"] + parts if parts else [])


def main(argv=None, get=fetch):
    today = datetime.datetime.now(UTC).date()
    day = datetime.date.fromisoformat
    parser = argparse.ArgumentParser(description="How long CI takes.")
    parser.add_argument("--since", type=day, default=today - datetime.timedelta(days=7), metavar="YYYY-MM-DD")
    parser.add_argument("--until", type=day, default=today, metavar="YYYY-MM-DD")
    parser.add_argument("--no-logs", action="store_true", help="skip the job logs: no runner names, no parts")
    args = parser.parse_args(argv)
    runs = runs_between(args.since, args.until, get)

    def one(run):
        log = None
        if not args.no_logs and run["status"] in ("success", "failure"):
            try:
                # The job's own page names its latest attempt: a pull request's full run is a second one (issue #1303).
                jobs = json.loads(get("%s/api/v1/repos/%s/actions/runs/%d/jobs" % (SERVER, REPOSITORY, run["id"])))
                log = get(jobs[0]["html_url"] + "/logs") if jobs else None
            except (OSError, ValueError):
                pass  # An old log is gone: the run still counts, with no runner.
        return measure(run, log)

    with concurrent.futures.ThreadPoolExecutor(8) as pool:
        rows = list(pool.map(one, runs))
    print("CI runs made %s to %s" % (args.since, args.until))
    print("\n".join(table(rows)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
