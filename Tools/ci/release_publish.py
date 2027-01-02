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
3. Before the release is published, waits for the maintainer's signature of
   each archive (issue #2050): <archive>.sig, uploaded to the draft by
   Tools/ci/release_sign.py from the machine that holds the key. Each is
   checked against the public keys in the game. With none after
   --sign-minutes it stops with the draft in place; once they are there, run
   this by hand on the draft's own archives (docs/CI.md, "Releases"). A release that is public already is never given other
   archives: with this run's own, only what is left is done; with others the
   run stops and changes nothing.
4. Makes or updates the Forgejo release with the same notes, which link to
   the zip on GitHub. Nothing is uploaded to Forgejo.

--server is where Forgejo's API is called; notes that link to it by any other
address than --public-server are refused before any call (issue #2107).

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
import base64
import binascii
import hashlib
import http.client
import json
import os
import re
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
# The game's own list of keys and the rules of the signed text (issue #2050).
SIGNING_SOURCE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..",
                              "Assets", "OpenSquare", "Core", "Updates", "ReleaseSigning.cs")
SIGNATURE_LIMIT = 8 * 1024
# DigestInfo of a SHA-256 in a PKCS#1 v1.5 signature (RFC 8017, section 9.2).
SHA256_PREFIX = bytes.fromhex("3031300d060960864801650304020105000420")


class ApiError(Exception):
    def __init__(self, status, message):
        super().__init__("HTTP %s: %s" % (status, message))
        self.status = status


def request(method, url, token, auth_scheme, body=None, data=None, headers=None, timeout=120, raw_limit=None):
    """JSON in and out; data (a file) is sent as it is. Retries server errors three times.

    raw_limit: the answer's bytes as they are, at most that many and one more, in place of JSON.
    """
    all_headers = {"Accept": "application/json", "User-Agent": "opensquare-release"}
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
        if token:
            # Not sent on to where a redirect leads: GitHub serves a release's files from another host.
            req.add_unredirected_header("Authorization", "%s %s" % (auth_scheme, token))
        try:
            with urllib.request.urlopen(req, timeout=timeout) as r:
                if raw_limit is not None:
                    return r.read(raw_limit + 1)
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


def signature_name(archive):
    """The signature beside an archive (issue #2050), as ReleaseSigning.SignatureName."""
    return archive + ".sig"


def platform_of(archive):
    return "windows-x64" if archive.endswith("-windows-x64.zip") else "linux-x64"


def game_keys(source):
    """The public keys in ReleaseSigning.cs: {fingerprint: (exponent, modulus, bytes in the modulus)}."""
    keys = {}
    for text in re.findall(r'"(rsa:[A-Za-z0-9+/=]+:[A-Za-z0-9+/=]+)"', source):
        _, e, n = text.split(":")
        modulus = base64.b64decode(n, validate=True)
        if len(modulus) * 8 < 2048:
            raise ValueError("A release key has at least 2048 bits, not %d." % (len(modulus) * 8))
        keys[hashlib.sha256(text.encode("ascii")).hexdigest()] = (
            int.from_bytes(base64.b64decode(e, validate=True), "big"), int.from_bytes(modulus, "big"), len(modulus))
    if not keys:
        raise ValueError("ReleaseSigning.cs holds no key.")
    return keys


def signed_text(version, platform, digest):
    """What a signature covers, as ReleaseSigning.SignedText."""
    return "OpenSquare release 1\nversion=%s\nplatform=%s\nsha256=%s\n" % (version, platform, digest)


def signature_problem(text, version, platform, digest, keys):
    """Why the game would refuse this signature file, or None when it is good.

    The rules of ReleaseSigning.Verify, and one more: every key of the game must have signed.
    """
    if not text or len(text) > SIGNATURE_LIMIT:
        return "it is empty or too large"
    signed = set()
    for line in text.replace("\r\n", "\n").split("\n"):
        if not line:
            continue
        match = re.fullmatch(r"([0-9a-f]{64}) ([A-Za-z0-9+/]{1,2048}={0,2})", line)
        try:
            signature = base64.b64decode(match.group(2), validate=True) if match else None
        except binascii.Error:
            signature = None
        if signature is None:
            return "a line of it cannot be read"
        if match.group(1) not in keys:
            continue
        exponent, modulus, size = keys[match.group(1)]
        value = int.from_bytes(signature, "big")
        tail = SHA256_PREFIX + hashlib.sha256(signed_text(version, platform, digest).encode("utf-8")).digest()
        want = b"\x00\x01" + b"\xff" * (size - len(tail) - 3) + b"\x00" + tail
        if len(signature) != size or value >= modulus or pow(value, exponent, modulus).to_bytes(size, "big") != want:
            return "it does not fit this version, system and file"
        signed.add(match.group(1))
    if not signed:
        return "it is not made with a key the game holds"
    # While a key is being replaced the game lists two: older copies know only the one, so both must sign.
    missing = sorted(set(keys) - signed)
    return "it has no line of the key %s" % missing[0][:16] if missing else None


def unsigned(repo, release_id, version, digests, token, keys):
    """The archives whose signature is not on the draft yet or does not fit: [(archive, why)]."""
    release = request("GET", "%s/releases/%s" % (repo, release_id), token, "Bearer")
    assets = {a.get("name"): a.get("id") for a in release.get("assets") or []}
    left = []
    for name, digest in digests:
        asset = assets.get(signature_name(name))
        if asset is None:
            left.append((name, "it is not there yet"))
            continue
        raw = request("GET", "%s/releases/assets/%s" % (repo, asset), token, "Bearer",
                      headers={"Accept": "application/octet-stream"}, raw_limit=SIGNATURE_LIMIT)
        why = signature_problem(raw.decode("ascii", "replace"), version, platform_of(name), digest, keys)
        if why:
            left.append((name, why))
    return left


def wait_for_signatures(repo, release_id, args, token):
    """Returns once every archive has a good signature; stops the run, the draft left as it is, when time is up."""
    print("The archives are on the draft. Sign them on the machine that holds the key:")
    print("  python3 Tools/ci/release_sign.py --tag %s %s"
          % (args.tag, " ".join("--sha256 %s=%s" % (platform_of(n), d) for n, d in args.digests)))
    print("(docs/UPDATES.md, \"Signatures\"). Waiting up to %d minutes." % args.sign_minutes, flush=True)
    deadline = time.time() + args.sign_minutes * 60
    said = None
    while True:
        try:
            left = unsigned(repo, release_id, args.version, args.digests, token, args.keys)
        except (ApiError, OSError, http.client.HTTPException) as e:
            # One dropped connection, or a signature replaced between two calls, does not end the wait.
            left = [(name, "GitHub did not answer (%s)" % e) for name, _ in args.digests]
        if not left:
            print("Every archive is signed with a key the game holds.")
            return
        if left != said:
            for name, why in left:
                print("%s: %s." % (signature_name(name), why), flush=True)
            said = left
        if time.time() >= deadline:
            raise SystemExit("Not signed in time. Nothing is published: the GitHub release is still a draft. "
                             "Sign its archives, then publish them by hand (docs/CI.md, \"Releases\"); a retried job "
                             "has no files to publish, and a run of all jobs builds other archives.")
        time.sleep(20)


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

    if release.get("draft"):
        # The checksum file last: a release whose upload stopped half-way has no
        # file to check against, so the game refuses its archives (issue #869).
        for path in [args.zip] + list(args.asset) + [args.sums]:
            upload_asset(repo, release, path, token, args.github_repo)
        wait_for_signatures(repo, release["id"], args, token)
    elif unsigned(repo, release["id"], args.version, args.digests, token, args.keys):
        raise SystemExit("The release %s is public already, with other archives than this run built (each build differs). "
                         "Nothing was changed. To finish it, publish its own archives by hand "
                         "(docs/CI.md, \"Releases\")." % args.tag)
    else:
        print("GitHub: public already, with this run's archives and their signatures; they stay as they are.")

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
    parser.add_argument("--sign-minutes", type=int, default=45,
                        help="how long to wait for the maintainer's signatures on the draft (issue #2050)")
    parser.add_argument("--github-repo", default=release_notes.GITHUB_REPO)
    parser.add_argument("--server", default=release_notes.FORGEJO_SERVER, help="where Forgejo's API is called")
    parser.add_argument("--public-server", default=release_notes.FORGEJO_SERVER, help="the address the notes' links use")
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
    foreign = release_notes.foreign_addresses(notes, args.server, args.public_server)
    if foreign:
        print("Nothing is published: the notes link to addresses readers cannot use (links to Forgejo start %s): %s"
              % (args.public_server, ", ".join(foreign)), file=sys.stderr)
        return 1
    with open(SIGNING_SOURCE, encoding="utf-8") as f:
        args.keys = game_keys(f.read())
    args.digests = digests = [(os.path.basename(path), sha256(path)) for path in [args.zip] + list(args.asset)]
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
