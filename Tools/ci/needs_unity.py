#!/usr/bin/env python3
"""Says whether a push needs the Unity job (issue #1300; docs/CI.md, "Changes that skip Unity").

    python3 Tools/ci/needs_unity.py      # prints why, and writes needed=true or false to $GITHUB_OUTPUT

A branch whose every change against main is a translation, a page of docs/, the
website or a Markdown file at the top of the repository changes nothing that the
Unity tests of a branch should hold up. Its push skips the Unity job, which then
never waits for a Unity machine. main, runs started by hand and everything else
need it. main therefore still plays every test after the merge.

The whole branch counts, from where it left main, not only the newest push: a
documentation commit after a code commit does not skip the code's tests.

    REF, SHA, EVENT    the run's
    SERVER, REPO       where to fetch from (public, so no token)

It fetches history without file contents (some 12 MB). When it cannot tell, the
answer is yes: never fewer tests by accident. Standard library only.
"""

import os
import re
import subprocess
import sys
import tempfile

# Keep this list to files that neither the game nor its Unity tests are built from.
OUTSIDE = re.compile(r"docs/.+|site/.+|\.github/README\.md|[^/]+\.md|Assets/StreamingAssets/Languages/[^/]+\.po")


def git(folder, *args):
    return subprocess.run(["git", "-C", folder, *args], check=True, capture_output=True, timeout=240).stdout


def changed(url, sha):
    """Paths that differ between the commit and where it left main; a renamed file counts under both names."""
    with tempfile.TemporaryDirectory() as folder:
        git(folder, "init", "--quiet", "--bare")
        git(folder, "fetch", "--quiet", "--no-tags", "--filter=blob:none", url, "refs/heads/main:refs/main", sha)
        out = git(folder, "diff", "--name-only", "--no-renames", "-z", "refs/main...%s" % sha)
    return [p for p in out.decode("utf-8", "surrogateescape").split("\0") if p]


def decide(ref, sha, event, url):
    """(whether the push needs Unity, why)."""
    if event != "push":
        return True, "started by hand"
    if ref == "refs/heads/main" or not ref.startswith("refs/heads/"):
        return True, ref
    try:
        paths = changed(url, sha)
    except (OSError, subprocess.SubprocessError) as e:
        detail = (getattr(e, "stderr", None) or b"").decode("utf-8", "replace").strip()
        return True, "could not list the changes: %s %s" % (type(e).__name__, detail)
    inside = [p for p in paths if not OUTSIDE.fullmatch(p)]
    if inside:
        return True, "%d of %d changed files, such as %s" % (len(inside), len(paths), ascii(inside[0]))
    if not paths:
        return True, "no changes against main"
    return False, "all %d changed files are translations, docs or the website" % len(paths)


def main():
    env = os.environ
    needed, why = decide(env["REF"], env["SHA"], env["EVENT"], "%s/%s.git" % (env["SERVER"], env["REPO"]))
    print("Unity job: %s (%s)" % ("needed" if needed else "skipped", why))
    if env.get("GITHUB_OUTPUT"):
        with open(env["GITHUB_OUTPUT"], "a", encoding="utf-8") as f:
            f.write("needed=%s\n" % ("true" if needed else "false"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
