#!/usr/bin/env python3
"""The version and the notes of a tagged release (issue #846; docs/CI.md, "Releases").

    python3 Tools/ci/release_notes.py version --ref refs/tags/v0.1.0-alpha [--event push]
        [--input-version 0.1.0-alpha] [--dry-run true|false]
    python3 Tools/ci/release_notes.py notes --tag v0.1.0-alpha --version 0.1.0-alpha --out notes.md
        [--previous v0.0.9] [--server http://...] [--public-server https://...] [--repo owner/name]
    python3 Tools/ci/release_notes.py check --commit <sha> --version 0.1.0-alpha --publish true|false

"version" prints key=value lines for $GITHUB_OUTPUT: the version (the tag
without its "v"), the tag, whether it is a pre-release (a release candidate,
-rc.1, always; anything else only when a manual run asks for it: a suffix such
as -alpha is still a normal release, so GitHub's releases/latest finds it), whether this run publishes, and the zip's name. A run publishes
only when started by a tag push, or by hand on a tag with dry run off.

"notes" lists the issues closed since the previous v* tag (for the first
release, only how many of each kind), read from the Forgejo API with $FORGEJO_TOKEN (read only),
grouped by their type/ label, with the download, a thank-you line and the
Support links from .forgejo/FUNDING.yml. Issue links are absolute on Forgejo,
since GitHub would resolve "#123" to the mirror, whose issues are off.
--server is where the API is read from (in a workflow, the runner's own address
for Forgejo); every link uses --public-server, and notes that hold any other
address of the server are refused (issue #2107).

"check" (issue #1004) refuses a publishing run, and only warns on a dry run,
when the tag's major.minor.patch differs from GameVersion.Current, when the
commit is not on main, or when the Unity and .NET tests runs on the commit
are not all green (the commit's statuses on Forgejo).

The formatting and the checks' logic have no network and no git: Tools/ci/test_release_notes.py
tests it. Standard library only.
"""

import argparse
import datetime
import ipaddress
import json
import os
import re
import subprocess
import sys
import urllib.parse
import urllib.request

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))

FORGEJO_SERVER = "https://source.tiagoagueda.com"
FORGEJO_REPO = "tiagoagueda/opensquare"
GITHUB_REPO = "tiagoagueda/opensquare"
WEBLATE_URL = "https://translate.tiagoagueda.com/projects/opensquare/"

# Semantic versioning (semver.org) without build metadata: 1.2.3 or 1.2.3-alpha.2.
VERSION_RE = re.compile(
    r"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)"
    r"(?:-((?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*))*))?$"
)

DRY_RUN_VERSION = "0.0.0-dry-run"

# Groups in the order they are shown, each with the type/ labels it takes.
# An issue with none of these labels goes under "Other changes".
GROUPS = [
    ("New", ("type/feature", "type/enhancement")),
    ("Fixed", ("type/bug",)),
    ("Documentation", ("type/docs",)),
]
OTHER_GROUP = "Other changes"
# Closed issues that changed nothing in the game.
SKIPPED_LABELS = ("type/question", "tracking")

MAX_PER_GROUP = 50


def parse_version(version):
    """(major, minor, patch, prerelease or None) of a version, or None if it is not one."""
    m = VERSION_RE.match(version or "")
    if not m:
        return None
    return int(m.group(1)), int(m.group(2)), int(m.group(3)), m.group(4)


def zip_name(version):
    return "OpenSquare-%s-windows-x64.zip" % version


def download_url(tag, version, github_repo=GITHUB_REPO):
    return "https://github.com/%s/releases/download/%s/%s" % (github_repo, tag, zip_name(version))


def linux_name(version):
    """The Linux player's archive (issue #847)."""
    return "OpenSquare-%s-linux-x64.tar.gz" % version


def linux_download_url(tag, version, github_repo=GITHUB_REPO):
    return "https://github.com/%s/releases/download/%s/%s" % (github_repo, tag, linux_name(version))


def release_plan(event, ref, input_version="", dry_run="", prerelease=""):
    """What this run builds and whether it publishes. Raises ValueError on a bad tag or version."""
    input_version = (input_version or "").strip()
    asked_dry = (dry_run or "").strip().lower() not in ("false", "0", "no")
    # Opt-in only (a manual run's input): GitHub's releases/latest skips pre-releases.
    asked_pre = event == "workflow_dispatch" and (prerelease or "").strip().lower() in ("true", "1", "yes")

    def pre(version):
        """A release candidate (0.1.0-rc.1) is always a pre-release, also when its tag is pushed."""
        return asked_pre or re.match(r"rc(\.|[0-9]|$)", parse_version(version)[3] or "") is not None

    if ref.startswith("refs/tags/"):
        tag = ref[len("refs/tags/"):]
        if not tag.startswith("v") or parse_version(tag[1:]) is None:
            raise ValueError("The tag %r is not v followed by a version such as v0.1.0-alpha." % tag)
        version = tag[1:]
        if input_version and input_version != version:
            raise ValueError("The version given (%s) is not the tag's (%s)." % (input_version, version))
        publish = event == "push" or (event == "workflow_dispatch" and not asked_dry)
    else:
        version = input_version or DRY_RUN_VERSION
        if parse_version(version) is None:
            raise ValueError("%r is not a version such as 0.1.0-alpha." % version)
        tag = "v" + version
        if event == "workflow_dispatch" and not asked_dry:
            raise ValueError("Only a tag is published: start the run on a tag, or leave dry run on.")
        publish = False
    return {
        "version": version,
        "tag": tag,
        "prerelease": "true" if pre(version) else "false",
        "publish": "true" if publish else "false",
        "zip": zip_name(version),
    }


GAME_VERSION_RE = re.compile(r"Current\s*=\s*new\s+SemVersion\((\d+),\s*(\d+),\s*(\d+)\)")
MOD_PACKAGE = os.path.join("Assets", "OpenSquare", "Core", "Modding", "ModPackage.cs")


def game_version_warning(version, source):
    """A warning when the tag's x.y.z differs from GameVersion.Current in ModPackage.cs, else None."""
    m = GAME_VERSION_RE.search(source)
    parsed = parse_version(version)
    if not m or not parsed:
        return None
    game = tuple(int(x) for x in m.groups())
    if game == parsed[:3]:
        return None
    return ("Warning: the tag says %d.%d.%d but GameVersion.Current (the version packages check) is %d.%d.%d."
            % (parsed[:3] + game))


# ---- checks before publishing (issue #1004) ----

# The workflows whose runs on the commit must be green: Forgejo names each
# commit status "<workflow name> / <job name> (<event>)".
REQUIRED_WORKFLOWS = ("Unity", ".NET tests")


def version_problem(version, source):
    """Why the tag's version cannot be published with this GameVersion.Current, or None.

    Unlike game_version_warning, a GameVersion.Current that cannot be found is
    a problem too: the check must not pass because the file changed shape."""
    parsed = parse_version(version)
    if parsed is None:
        return "%r is not a version." % version
    m = GAME_VERSION_RE.search(source)
    if not m:
        return ("GameVersion.Current = new SemVersion(x, y, z) was not found in %s; the version "
                "cannot be checked." % MOD_PACKAGE.replace(os.sep, "/"))
    game = tuple(int(x) for x in m.groups())
    if game != parsed[:3]:
        return ("The tag says %d.%d.%d but GameVersion.Current (the version packages check) is %d.%d.%d: "
                "change it in a commit on main, then tag that commit." % (parsed[:3] + game))
    return None


def status_problems(combined, required=REQUIRED_WORKFLOWS):
    """Why the commit's CI is not green, from the API's combined status: a list, empty when it is.

    Every status of each required workflow must be "success", and each must
    have at least one; for a context reported more than once, the newest counts."""
    newest = {}
    for status in (combined or {}).get("statuses") or []:
        context = status.get("context") or ""
        key = (status.get("updated_at") or status.get("created_at") or "", status.get("id") or 0)
        if context not in newest or key >= newest[context][0]:
            newest[context] = (key, status)
    problems = []
    for workflow in required:
        mine = sorted((c, s) for c, (_, s) in newest.items() if c.startswith(workflow + " / "))
        if not mine:
            problems.append("No %s run on this commit: tag a commit of main whose %s run is green."
                            % (workflow, workflow))
        for context, status in mine:
            state = status.get("status") or status.get("state") or "unknown"
            if state != "success":
                problems.append("%s: %s, not success." % (context, state))
    return problems


def ancestor_problem(on_main, main_ref="origin/main"):
    if on_main:
        return None
    return "The commit is not on main (not an ancestor of %s): tag a commit of main." % main_ref


def release_checks(version, source, combined, on_main, main_ref="origin/main"):
    """Every reason not to publish this commit as this version; empty when there is none."""
    problems = []
    for p in (version_problem(version, source), ancestor_problem(on_main, main_ref)):
        if p:
            problems.append(p)
    return problems + status_problems(combined)


def parse_time(text):
    """A datetime from the API's ISO 8601 times ("2026-12-09T19:48:13Z" or with an offset)."""
    if not text:
        return None
    return datetime.datetime.fromisoformat(text.replace("Z", "+00:00"))


def label_names(issue):
    return [label.get("name", "") for label in issue.get("labels") or []]


def closed_since(issues, since):
    """Issues (not pull requests) closed after since (a datetime, or None for all)."""
    out = []
    for issue in issues:
        if issue.get("pull_request"):
            continue
        closed = parse_time(issue.get("closed_at"))
        if closed is None or (since is not None and closed <= since):
            continue
        out.append(issue)
    return out


def group_issues(issues):
    """[(heading, [issue, ...]), ...] in GROUPS order, then Other changes; empty groups left out."""
    buckets = {name: [] for name, _ in GROUPS}
    buckets[OTHER_GROUP] = []
    seen = set()
    for issue in issues:
        number = issue.get("number")
        if number in seen:
            continue
        seen.add(number)
        labels = label_names(issue)
        if any(label in SKIPPED_LABELS for label in labels):
            continue
        for name, wanted in GROUPS:
            if any(label in wanted for label in labels):
                buckets[name].append(issue)
                break
        else:
            buckets[OTHER_GROUP].append(issue)
    order = [name for name, _ in GROUPS] + [OTHER_GROUP]
    return [(name, sorted(buckets[name], key=lambda i: i.get("number", 0))) for name in order if buckets[name]]


ZWSP = "​"
MAX_TITLE = 200


def clean_title(title):
    """An issue title as plain text in Markdown (issue #1072).

    Anyone who files an issue chooses its title, and can change it after it is
    closed, so it must not become a link, a picture, emphasis, a mention or
    HTML on the release pages: one line, at most MAX_TITLE characters, every
    ASCII punctuation mark backslash-escaped (CommonMark shows the mark
    itself), < and > as entities, and an invisible zero-width space after
    each @ and inside :// and www., which GitHub and Forgejo would otherwise
    turn into mentions and links by themselves."""
    title = " ".join((title or "").split())
    if len(title) > MAX_TITLE:
        title = title[:MAX_TITLE - 1].rstrip() + "…"
    title = title.replace("@", "@" + ZWSP).replace("://", ":" + ZWSP + "//")
    title = re.sub(r"(?i)\b(www)\.", lambda m: m.group(1) + ZWSP + ".", title)
    out = []
    for c in title:
        if c == "<":
            out.append("&lt;")
        elif c == ">":
            out.append("&gt;")
        elif c in "!\"#$%&'()*+,-./:;=?@[\\]^_`{|}~":
            out.append("\\" + c)
        else:
            out.append(c)
    return "".join(out)


def read_funding(path):
    """Support links from a FUNDING.yml: [(text, url), ...]. Only the two keys the project uses."""
    links = []
    if not os.path.exists(path):
        return links
    with open(path, encoding="utf-8") as f:
        for line in f:
            line = line.strip()
            if line.startswith("buy_me_a_coffee:"):
                name = line.split(":", 1)[1].split("#", 1)[0].strip()
                if name:
                    links.append(("Buy Me a Coffee", "https://buymeacoffee.com/" + name))
            elif line.startswith("custom:"):
                for url in re.findall(r"https?://[^\s\"',\]]+", line):
                    links.append(("Bitcoin", url))
    return links


MONTHS = ("January", "February", "March", "April", "May", "June", "July",
          "August", "September", "October", "November", "December")


def format_date(when):
    """9 December 2026, whatever the machine's locale."""
    return "%d %s %d" % (when.day, MONTHS[when.month - 1], when.year)


def count_issues(n):
    return "1 issue" if n == 1 else "%d issues" % n


def format_notes(version, tag, groups, previous=None, previous_date=None, support=(),
                 server=FORGEJO_SERVER, repo=FORGEJO_REPO, github_repo=GITHUB_REPO,
                 max_per_group=MAX_PER_GROUP, known_problems=""):
    """The release notes, in Markdown, the same on GitHub and Forgejo."""
    parsed = parse_version(version)
    repo_url = "%s/%s" % (server.rstrip("/"), repo)
    lines = ["OpenSquare %s for Windows and Linux (64-bit)." % version, ""]
    if parsed and (parsed[0] == 0 or parsed[3]):
        lines += [
            "> **Early version.** OpenSquare is unfinished: expect bugs and missing pieces, and saves "
            "from this version may not load in later ones.",
            "",
        ]
    lines += [
        "## Download",
        "",
        "[%s](%s): unzip it into a folder and run `OpenSquare.exe`. The program is not signed, so "
        "Windows may warn before it starts; choose **More info**, then **Run anyway**."
        % (zip_name(version), download_url(tag, version, github_repo)),
        "",
        "Linux: [%s](%s): unpack it with `tar -xzf`, then run `./OpenSquare.x86_64` from the folder. "
        "It was started on one distribution only (Debian); tell us what you find on yours."
        % (linux_name(version), linux_download_url(tag, version, github_repo)),
        "",
    ]

    if known_problems.strip():
        lines += ["## Known problems", "", known_problems.strip(), "",
                  "More of them: [open issues on Forgejo](%s/issues)." % repo_url, ""]

    total = sum(len(items) for _, items in groups)
    if previous:
        lines += ["## Changes since %s" % previous, ""]
        when = " (%s)" % format_date(previous_date) if previous_date else ""
        intro = "%s closed since %s%s." % (count_issues(total), previous, when)
    else:
        lines += ["## What is in it", ""]
        intro = "The first release: %s closed so far." % count_issues(total)
    if total == 0:
        intro = "No issues closed since %s." % previous if previous else "The first release."
    lines += [intro, ""]

    if not previous:
        # Hundreds of issues: counts, not a list.
        for heading, items in groups:
            lines.append("- %s: %s" % (heading, count_issues(len(items))))
        if groups:
            lines += ["", "All of them: [closed issues on Forgejo](%s/issues?state=closed)." % repo_url, ""]
        groups = []

    for heading, items in groups:
        lines += ["### %s" % heading, ""]
        for issue in items[:max_per_group]:
            number = issue.get("number")
            # Not the API's html_url: asked at an internal address, it may name that one.
            url = "%s/issues/%s" % (repo_url, number)
            lines.append("- %s ([#%s](%s))" % (clean_title(issue.get("title")), number, url))
        if len(items) > max_per_group:
            lines.append("- and %d more ([all closed issues](%s/issues?state=closed))"
                         % (len(items) - max_per_group, repo_url))
        lines.append("")

    lines += [
        "## Thank you",
        "",
        "Thank you to everyone who reported a problem, tested a build, "
        "[translated the game](%s) or gave to the project." % WEBLATE_URL,
        "",
        "## Support",
        "",
        "OpenSquare is free and open source (MIT licence). If you want to help it go on:",
        "",
    ]
    for text, url in support:
        lines.append("- [%s](%s)" % (text, url))
    lines += [
        "- [Help that costs nothing](%s/src/branch/main/CONTRIBUTING.md#other-ways-to-help)" % repo_url,
        "",
        "Report problems and ideas on [Forgejo](%s/issues)." % repo_url,
        "",
        "OpenSquare is an independent project. It is not affiliated with, endorsed by or sponsored by "
        "Colossal Order, Paradox Interactive or the Cities: Skylines series. "
        "See [TRADEMARKS.md](%s/src/branch/main/TRADEMARKS.md)." % repo_url,
        "",
    ]
    return "\n".join(lines)


def foreign_addresses(text, server, public_server=FORGEJO_SERVER):
    """The links in text that no reader can be given (issue #2107), in order.

    A link to the Forgejo server that does not start with its public address
    (public_server), by either name it is known by here, and a link to a host
    only a private network knows: a name without a dot, or a bare IP address."""
    public = public_server.rstrip("/")
    names = {urllib.parse.urlsplit(u).hostname for u in (public, server)}
    found = []
    for url in re.findall(r"(?i)\bhttps?://[^\s<>()\"'`]+", text):
        url = url.rstrip(".,;:!?*_")
        if url == public or url.startswith((public + "/", public + "?", public + "#")):
            continue
        try:
            host = urllib.parse.urlsplit(url).hostname or ""
        except ValueError:
            found.append(url)
            continue
        try:
            ipaddress.ip_address(host)
            bare_ip = True
        except ValueError:
            bare_ip = False
        if host in names or "." not in host or bare_ip:
            found.append(url)
    return found


# ---- git and network (not unit-tested) ----

def known_problems(version, folder=None):
    """What docs/releases/<version>.md says players will run into, in Markdown; "" without such a file."""
    folder = folder or os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "docs", "releases")
    path = os.path.join(folder, version + ".md")
    if parse_version(version) is None or not os.path.isfile(path):
        return ""
    with open(path, encoding="utf-8") as f:
        return f.read()


def git(*args):
    return subprocess.run(["git"] + list(args), cwd=REPO_ROOT, check=True,
                          capture_output=True, text=True).stdout.strip()


def previous_tag(tag):
    """The newest v* tag reachable from HEAD other than tag itself, or None."""
    try:
        return git("describe", "--tags", "--abbrev=0", "--match", "v*", "--exclude", tag, "HEAD") or None
    except subprocess.CalledProcessError:
        return None


def tag_date(tag):
    """When the tag was made (annotated) or its commit was (lightweight), as a datetime."""
    return parse_time(git("for-each-ref", "--format=%(creatordate:iso-strict)", "refs/tags/" + tag))


def is_on_main(commit, main_ref="origin/main"):
    """Whether commit is main_ref or an ancestor of it."""
    result = subprocess.run(["git", "merge-base", "--is-ancestor", commit, main_ref], cwd=REPO_ROOT,
                            capture_output=True, text=True)
    if result.returncode not in (0, 1):
        raise RuntimeError("git merge-base failed: %s" % result.stderr.strip())
    return result.returncode == 0


def fetch_combined_status(server, repo, token, commit):
    """The API's combined status of a commit (the newest status of each context)."""
    url = "%s/api/v1/repos/%s/commits/%s/status?limit=50" % (server.rstrip("/"), repo, urllib.parse.quote(commit))
    headers = {"Accept": "application/json", "User-Agent": "opensquare-release"}
    if token:
        headers["Authorization"] = "token " + token
    with urllib.request.urlopen(urllib.request.Request(url, headers=headers), timeout=60) as r:
        return json.load(r)


def fetch_closed_issues(server, repo, token, since):
    """Every closed issue updated after since (the API's filter), page by page."""
    issues, page = [], 1
    while True:
        query = {"state": "closed", "type": "issues", "limit": "50", "page": str(page)}
        if since is not None:
            query["since"] = since.astimezone(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
        url = "%s/api/v1/repos/%s/issues?%s" % (server.rstrip("/"), repo, urllib.parse.urlencode(query))
        headers = {"Accept": "application/json", "User-Agent": "opensquare-release"}
        if token:
            headers["Authorization"] = "token " + token
        with urllib.request.urlopen(urllib.request.Request(url, headers=headers), timeout=60) as r:
            batch = json.load(r)
        if not batch:
            return issues
        issues.extend(batch)
        if len(batch) < 50 or page >= 200:
            return issues
        page += 1


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = parser.add_subparsers(dest="command", required=True)
    v = sub.add_parser("version")
    v.add_argument("--ref", required=True)
    v.add_argument("--event", default="push")
    v.add_argument("--input-version", default="")
    v.add_argument("--dry-run", default="")
    v.add_argument("--prerelease", default="")
    n = sub.add_parser("notes")
    n.add_argument("--tag", required=True)
    n.add_argument("--version", required=True)
    n.add_argument("--out", required=True)
    n.add_argument("--previous", help="the previous tag; default: the newest v* tag before this one")
    n.add_argument("--server", default=FORGEJO_SERVER, help="where the API is read from")
    n.add_argument("--public-server", default=FORGEJO_SERVER, help="the address the links use")
    n.add_argument("--repo", default=FORGEJO_REPO)
    n.add_argument("--github-repo", default=GITHUB_REPO)
    c = sub.add_parser("check")
    c.add_argument("--commit", required=True)
    c.add_argument("--version", required=True)
    c.add_argument("--publish", required=True, choices=("true", "false"))
    c.add_argument("--server", default=FORGEJO_SERVER)
    c.add_argument("--repo", default=FORGEJO_REPO)
    c.add_argument("--main", default="origin/main")
    args = parser.parse_args(argv)

    if args.command == "check":
        if not re.match(r"^[0-9a-f]{40}$", args.commit):
            print("Not a commit id: %r" % args.commit, file=sys.stderr)
            return 1
        with open(os.path.join(REPO_ROOT, MOD_PACKAGE), encoding="utf-8") as f:
            source = f.read()
        unread = []
        try:
            combined = fetch_combined_status(args.server, args.repo, os.environ.get("FORGEJO_TOKEN", ""),
                                             args.commit)
        except Exception as e:  # noqa: BLE001 - any failure to read is a refusal, reported
            combined = None
            unread = ["Could not read the commit's statuses: %s" % e]
        problems = unread + release_checks(args.version, source, combined,
                                           is_on_main(args.commit, args.main), args.main)
        if args.version == DRY_RUN_VERSION:
            problems = [p for p in problems if not p.startswith("The tag says")]
        publishing = args.publish == "true"
        for p in problems:
            print(("Refused: " if publishing else "Warning (dry run): ") + p, file=sys.stderr)
        if problems and publishing:
            print("Nothing is published (docs/CI.md, \"Cutting a release\").", file=sys.stderr)
            return 1
        print("Release checks of %s at %s: %s" % (args.version, args.commit[:12],
                                                  "%d warning(s)" % len(problems) if problems else "all passed"))
        return 0

    if args.command == "version":
        try:
            plan = release_plan(args.event, args.ref, args.input_version, args.dry_run, args.prerelease)
        except ValueError as e:
            print(e, file=sys.stderr)
            return 1
        with open(os.path.join(REPO_ROOT, "Assets", "OpenSquare", "Core", "Modding", "ModPackage.cs"),
                  encoding="utf-8") as f:
            warning = None if plan["version"] == DRY_RUN_VERSION else game_version_warning(plan["version"], f.read())
        if warning:
            print(warning, file=sys.stderr)
        for key, value in plan.items():
            print("%s=%s" % (key, value))
        return 0

    previous = args.previous or previous_tag(args.tag)
    since = tag_date(previous) if previous else None
    token = os.environ.get("FORGEJO_TOKEN", "")
    issues = closed_since(fetch_closed_issues(args.server, args.repo, token, since), since)
    support = read_funding(os.path.join(REPO_ROOT, ".forgejo", "FUNDING.yml"))
    notes = format_notes(args.version, args.tag, group_issues(issues), previous, since, support,
                         args.public_server, args.repo, args.github_repo,
                         known_problems=known_problems(args.version))
    foreign = foreign_addresses(notes, args.server, args.public_server)
    if foreign:
        print("The notes link to addresses readers cannot use (links to Forgejo start %s): %s"
              % (args.public_server, ", ".join(foreign)), file=sys.stderr)
        return 1
    with open(args.out, "w", encoding="utf-8", newline="\n") as f:
        f.write(notes)
    print("Notes for %s: %d issues closed since %s, written to %s"
          % (args.tag, len(issues), previous or "the start", args.out))
    return 0


if __name__ == "__main__":
    sys.exit(main())
