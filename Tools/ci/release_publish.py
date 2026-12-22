#!/usr/bin/env python3
"""Publishes a tagged release: GitHub first, then Forgejo (issue #846; docs/CI.md, "Releases").

    python3 Tools/ci/release_publish.py --tag v0.1.0-alpha --version 0.1.0-alpha \\
        --zip OpenSquare-0.1.0-alpha-windows-x64.zip --notes notes.md --sha <commit> --prerelease true

1. Waits until the tag is on the GitHub mirror (Forgejo's push mirror brings
   it, maybe late). If it has not come after --wait-minutes but the commit
   has, the release is made with target_commitish, which makes the tag on
   GitHub at the same commit.
2. Makes the GitHub Release as a draft, uploads the zip (and the Linux archive, --asset), then publishes it,
   so the release never shows without its download. A release that already
   exists for the tag (a run started again) gets the new notes and zip.
3. Makes or updates the Forgejo release with the same notes, which link to
   the zip on GitHub. Nothing is uploaded to Forgejo.

Beside the archives, the GitHub Release carries OpenSquare-<version>-SHA256SUMS.txt,
one "<sha-256>  <file name>" line per archive (sha256sum's format). The game's
self-upgrade (issue #869) checks a download against it and against the same
values in the Forgejo release's notes, which come from another server.

--rehearse makes only reading calls and publishes nothing (issue #1021): it
checks that both tokens work, that the repositories answer, whether the tag
and commit are on GitHub, and what a real run would make or update. It needs
only --tag, --version, --sha and --prerelease (no zip, no notes).

Tokens come from the environment, never from arguments: GH_RELEASE_TOKEN (a
fine-grained token with Contents: read and write on the mirror only) and
FORGEJO_TOKEN (the workflow's own token). Neither is ever printed.
Standard library only.
"""

import argparse
import hashlib
import json
import os
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import release_notes  # noqa: E402

GITHUB_API = "https://api.github.com"
GITHUB_UPLOADS = "https://uploads.github.com"
# GitHub refuses a release body over 125,000 characters.
BODY_LIMIT = 120000


class ApiError(Exception):
    def __init__(self, status, message):
        super().__init__("HTTP %s: %s" % (status, message))
        self.status = status


def request(method, url, token, auth_scheme, body=None, data=None, headers=None, timeout=120):
    """JSON in and out; data (a file) is sent as it is. Retries server errors three times."""
    all_headers = {"Accept": "application/json", "User-Agent": "opensquare-release"}
    if token:
        all_headers["Authorization"] = "%s %s" % (auth_scheme, token)
    if "api.github.com" in url or "uploads.github.com" in url:
        all_headers["Accept"] = "application/vnd.github+json"
        all_headers["X-GitHub-Api-Version"] = "2022-11-28"
    if body is not None:
        data = json.dumps(body).encode("utf-8")
        all_headers["Content-Type"] = "application/json"
    all_headers.update(headers or {})
    for attempt in range(3):
        if hasattr(data, "seek"):
            data.seek(0)
        req = urllib.request.Request(url, data=data, method=method, headers=all_headers)
        try:
            with urllib.request.urlopen(req, timeout=timeout) as r:
                raw = r.read()
                return json.loads(raw) if raw else None
        except urllib.error.HTTPError as e:
            message = e.read().decode("utf-8", "replace")[:500]
            if e.code >= 500 and attempt < 2:
                print("%s %s: HTTP %s, trying again" % (method, url.split("?")[0], e.code))
                time.sleep(10 * (attempt + 1))
                continue
            raise ApiError(e.code, message)
        except urllib.error.URLError as e:
            if attempt < 2:
                print("%s %s: %s, trying again" % (method, url.split("?")[0], e.reason))
                time.sleep(10 * (attempt + 1))
                continue
            raise


def get_or_none(url, token, scheme):
    try:
        return request("GET", url, token, scheme)
    except ApiError as e:
        if e.status in (404, 422):
            return None
        raise


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest()


def release_body(notes, zip_name, digest, extra=()):
    """The notes with each file's SHA-256 after the download line, cut to GitHub's limit.

    extra: more (name, digest) pairs, such as the Linux archive (issue #847).
    """
    marker = "\n## Changes since" if "\n## Changes since" in notes else "\n## What is in it"
    checksum = "SHA-256 of %s: `%s`\n" % (zip_name, digest)
    for name, other in extra:
        checksum += "SHA-256 of %s: `%s`\n" % (name, other)
    if marker in notes:
        head, tail = notes.split(marker, 1)
        body = head.rstrip("\n") + "\n\n" + checksum + marker + tail
    else:
        body = notes.rstrip("\n") + "\n\n" + checksum
    if len(body) > BODY_LIMIT:
        body = body[:BODY_LIMIT].rsplit("\n", 1)[0] + "\n\n(The list is cut here; see the closed issues on Forgejo.)\n"
    return body


def sums_name(version):
    """The checksum file of a release (issue #869): one line per archive."""
    return "OpenSquare-%s-SHA256SUMS.txt" % version


def sums_text(files):
    """sha256sum's format: "<sha-256>  <name>" per (name, digest), in the order given, LF line ends."""
    return "".join("%s  %s\n" % (digest, name) for name, digest in files)


def content_type(path):
    if path.endswith(".tar.gz"):
        return "application/gzip"
    if path.endswith(".txt"):
        return "text/plain"
    return "application/zip"


def upload_asset(repo, release, path, token, github_repo):
    """Uploads one file to the release, replacing an earlier one of the same name."""
    asset_name = os.path.basename(path)
    for asset in release.get("assets") or []:
        if asset.get("name") == asset_name:
            request("DELETE", "%s/releases/assets/%s" % (repo, asset["id"]), token, "Bearer")
            print("GitHub: removed the earlier %s." % asset_name)
    size = os.path.getsize(path)
    print("GitHub: uploading %s (%d MB)." % (asset_name, size // (1024 * 1024)))
    with open(path, "rb") as f:
        request("POST", "%s/repos/%s/releases/%s/assets?name=%s"
                % (GITHUB_UPLOADS, github_repo, release["id"], urllib.parse.quote(asset_name)),
                token, "Bearer", data=f, timeout=3600,
                headers={"Content-Type": content_type(path), "Content-Length": str(size)})


def publish_github(args, body, token):
    repo = "%s/repos/%s" % (GITHUB_API, args.github_repo)
    deadline = time.time() + args.wait_minutes * 60
    while get_or_none("%s/git/ref/tags/%s" % (repo, urllib.parse.quote(args.tag)), token, "Bearer") is None:
        if time.time() >= deadline:
            break
        print("The tag %s is not on GitHub yet (the push mirror may lag); waiting a minute." % args.tag)
        time.sleep(60)
    tag_on_github = get_or_none("%s/git/ref/tags/%s" % (repo, urllib.parse.quote(args.tag)), token, "Bearer") is not None
    if not tag_on_github and get_or_none("%s/commits/%s" % (repo, args.sha), token, "Bearer") is None:
        raise SystemExit(
            "Neither the tag %s nor its commit %s reached GitHub in %d minutes. Sync the push mirror in "
            "Forgejo (Settings > Repository > Mirror settings > Synchronise now), then run the Release "
            "workflow again on the tag with dry run off." % (args.tag, args.sha, args.wait_minutes))

    name = "OpenSquare %s" % args.version
    # Not /releases/tags/<tag>, which skips drafts: an earlier run may have left one.
    releases = request("GET", repo + "/releases?per_page=100", token, "Bearer") or []
    release = next((r for r in releases if r.get("tag_name") == args.tag), None)
    if release is None:
        fields = {"tag_name": args.tag, "name": name, "body": body, "draft": True,
                  "prerelease": args.prerelease}
        if not tag_on_github:
            print("The tag is not on GitHub yet; making it there at %s." % args.sha)
            fields["target_commitish"] = args.sha
        release = request("POST", repo + "/releases", token, "Bearer", body=fields)
        print("GitHub: draft release %s made." % release["id"])
    else:
        print("GitHub: the release for %s exists (%s); updating it." % (args.tag, release["id"]))

    # The checksum file last: a release whose upload stopped half-way has no
    # file to check against, so the game refuses its archives (issue #869).
    for path in [args.zip] + list(args.asset) + [args.sums]:
        upload_asset(repo, release, path, token, args.github_repo)

    fields = {"name": name, "body": body, "draft": False, "prerelease": args.prerelease,
              "make_latest": "false" if args.prerelease else "true"}
    release = request("PATCH", "%s/releases/%s" % (repo, release["id"]), token, "Bearer", body=fields)
    print("GitHub: published %s" % release.get("html_url"))
    return release.get("html_url")


def publish_forgejo(args, body, token):
    repo = "%s/api/v1/repos/%s" % (args.server.rstrip("/"), args.repo)
    name = "OpenSquare %s" % args.version
    fields = {"name": name, "body": body, "draft": False, "prerelease": args.prerelease}
    release = get_or_none("%s/releases/tags/%s" % (repo, urllib.parse.quote(args.tag)), token, "token")
    if release is None:
        fields["tag_name"] = args.tag
        release = request("POST", repo + "/releases", token, "token", body=fields)
        print("Forgejo: release made: %s" % release.get("html_url"))
    else:
        release = request("PATCH", "%s/releases/%s" % (repo, release["id"]), token, "token", body=fields)
        print("Forgejo: release updated: %s" % release.get("html_url"))


def rehearse(args, gh_token, fj_token):
    """Reading calls only: what a real run would do, and whether its tokens work. Returns 0, or 1 on a problem."""
    problems = []
    repo = "%s/repos/%s" % (GITHUB_API, args.github_repo)
    info = get_or_none(repo, gh_token, "Bearer")
    if info is None:
        problems.append("GitHub: the repository %s is not reachable with GH_RELEASE_TOKEN." % args.github_repo)
    elif (info.get("permissions") or {}).get("push") is False:
        problems.append("GitHub: GH_RELEASE_TOKEN cannot write to %s (it needs Contents: read and write)." % args.github_repo)
    else:
        print("GitHub: %s answers and the token may write." % args.github_repo)
        tag_ref = get_or_none("%s/git/ref/tags/%s" % (repo, urllib.parse.quote(args.tag)), gh_token, "Bearer")
        if tag_ref is not None:
            print("GitHub: the tag %s is there." % args.tag)
        elif get_or_none("%s/commits/%s" % (repo, args.sha), gh_token, "Bearer") is not None:
            print("GitHub: the tag %s is not there yet, but its commit is; a real run makes the tag." % args.tag)
        else:
            problems.append("GitHub: neither the tag %s nor its commit %s is there: sync the push mirror." % (args.tag, args.sha))
        releases = request("GET", repo + "/releases?per_page=100", gh_token, "Bearer") or []
        release = next((r for r in releases if r.get("tag_name") == args.tag), None)
        if release is None:
            print("GitHub: a real run would make a draft release for %s, upload the files, then publish it%s."
                  % (args.tag, " as a pre-release" if args.prerelease else ""))
        else:
            print("GitHub: a release for %s exists (%s, %s); a real run would update it."
                  % (args.tag, release.get("id"), "draft" if release.get("draft") else "published"))
    forgejo = "%s/api/v1/repos/%s" % (args.server.rstrip("/"), args.repo)
    if not fj_token:
        problems.append("Forgejo: FORGEJO_TOKEN is empty.")
    elif get_or_none(forgejo, fj_token, "token") is None:
        problems.append("Forgejo: the repository %s is not reachable with FORGEJO_TOKEN." % args.repo)
    else:
        existing = get_or_none("%s/releases/tags/%s" % (forgejo, urllib.parse.quote(args.tag)), fj_token, "token")
        print("Forgejo: %s answers; a real run would %s the release for %s."
              % (args.repo, "update" if existing else "make", args.tag))
    for problem in problems:
        print(problem, file=sys.stderr)
    print("Rehearsal %s; nothing was published." % ("found %d problem(s)" % len(problems) if problems else "is clean"))
    return 1 if problems else 0


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--tag", required=True)
    parser.add_argument("--version", required=True)
    parser.add_argument("--zip")
    parser.add_argument("--asset", action="append", default=[],
                        help="another file for the release, such as the Linux archive (issue #847); repeat for more")
    parser.add_argument("--notes")
    parser.add_argument("--sha", required=True)
    parser.add_argument("--prerelease", choices=("true", "false"), required=True)
    parser.add_argument("--rehearse", action="store_true",
                        help="only read from both servers and say what a real run would do; publishes nothing")
    parser.add_argument("--wait-minutes", type=int, default=30)
    parser.add_argument("--github-repo", default=release_notes.GITHUB_REPO)
    parser.add_argument("--server", default=release_notes.FORGEJO_SERVER)
    parser.add_argument("--repo", default=release_notes.FORGEJO_REPO)
    args = parser.parse_args(argv)
    args.prerelease = args.prerelease == "true"

    if release_notes.parse_version(args.version) is None or args.tag != "v" + args.version:
        print("The tag %r and version %r do not match." % (args.tag, args.version), file=sys.stderr)
        return 1
    if args.rehearse:
        gh_token = os.environ.get("GH_RELEASE_TOKEN", "")
        if not gh_token:
            print("GH_RELEASE_TOKEN is empty: add the secret (docs/CI.md, \"Releases\").", file=sys.stderr)
            return 1
        return rehearse(args, gh_token, os.environ.get("FORGEJO_TOKEN", ""))
    if not args.zip or not args.notes:
        print("--zip and --notes are needed, except with --rehearse.", file=sys.stderr)
        return 1
    if os.path.basename(args.zip) != release_notes.zip_name(args.version):
        print("The zip is %s, not %s." % (os.path.basename(args.zip), release_notes.zip_name(args.version)),
              file=sys.stderr)
        return 1
    for path in args.asset:
        if os.path.basename(path) != release_notes.linux_name(args.version):
            print("The file %s is not one this release carries (%s)." % (os.path.basename(path), release_notes.linux_name(args.version)),
                  file=sys.stderr)
            return 1
    gh_token = os.environ.get("GH_RELEASE_TOKEN", "")
    if not gh_token:
        print("GH_RELEASE_TOKEN is empty: add the secret (docs/CI.md, \"Releases\").", file=sys.stderr)
        return 1

    with open(args.notes, encoding="utf-8") as f:
        notes = f.read()
    digests = [(os.path.basename(path), sha256(path)) for path in [args.zip] + list(args.asset)]
    body = release_body(notes, digests[0][0], digests[0][1], digests[1:])
    # Written beside the notes, so it is uploaded under its own name.
    args.sums = os.path.join(os.path.dirname(os.path.abspath(args.notes)), sums_name(args.version))
    with open(args.sums, "w", encoding="utf-8", newline="\n") as f:
        f.write(sums_text(digests))
    publish_github(args, body, gh_token)
    publish_forgejo(args, body, os.environ.get("FORGEJO_TOKEN", ""))
    return 0


if __name__ == "__main__":
    sys.exit(main())
