#!/usr/bin/env python3
"""Signs the archives of a draft release (issue #2050; docs/UPDATES.md, "Signatures").

    <print the private key> | python3 Tools/ci/release_sign.py --tag v0.1.0-rc.1 \\
        --sha256 windows-x64=<hex> --sha256 linux-x64=<hex>

Run by the maintainer, on the machine that can read the private key, while the
Release workflow's last job waits. The job prints this command with the
SHA-256 values it took of the players it built: copy them from its log on
Forgejo, which is another server than the one that holds the draft.

1. The release on GitHub must be a draft, and its checksum file must give the
   same values.
2. Each archive is signed by `ossign release-sign`, which refuses a signature
   the game would refuse. The key is read from standard input and passed on
   the same way; it is never an argument, a file or a line of output.
3. The signatures go up beside the archives. The waiting job checks them
   again, then publishes.

While the game lists two keys (one is being replaced), print both private keys
one after the other: each signs, and both lines go into the same file.

Needs the GitHub command line (`gh`), signed in as someone who may write to
the mirror, and the .NET SDK. --dry-run signs and checks, and uploads nothing.
"""

import argparse
import json
import os
import re
import subprocess
import sys
import tempfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import release_notes  # noqa: E402
import release_publish  # noqa: E402

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
ARCHIVES = {"windows-x64": release_notes.zip_name, "linux-x64": release_notes.linux_name}


def run(command, **options):
    """The command's output; stops with its error, which holds no key (ossign never prints one)."""
    done = subprocess.run(command, stdout=subprocess.PIPE, stderr=subprocess.PIPE, **options)
    if done.returncode != 0:
        raise SystemExit("%s failed: %s" % (" ".join(command[:3]), done.stderr.decode("utf-8", "replace").strip()[-1000:]))
    return done.stdout


def split_keys(text):
    """The key files on standard input, one after another; each starts with ossign's first line."""
    marker = b"# OpenSquare package signing key"
    return [marker + part for part in text.split(marker)[1:]] or [text]


def wanted_digests(values):
    """{platform: sha-256} from the --sha256 options: both platforms, once each."""
    digests = {}
    for value in values:
        platform, _, digest = value.partition("=")
        if platform not in ARCHIVES or platform in digests or not re.fullmatch(r"[0-9a-f]{64}", digest):
            raise SystemExit("--sha256 takes windows-x64=<64 hex digits> and linux-x64=<64 hex digits>, not %r." % value)
        digests[platform] = digest
    if set(digests) != set(ARCHIVES):
        raise SystemExit("Give --sha256 for both windows-x64 and linux-x64.")
    return digests


def check_draft(release, sums, version, digests):
    """Stops unless the release is a draft with both archives and the checksum file gives the same values."""
    if not release.get("isDraft"):
        raise SystemExit("The release is not a draft: it was published already.")
    names = {a.get("name") for a in release.get("assets") or []}
    want = release_publish.sums_text([(name(version), digests[p]) for p, name in ARCHIVES.items()])
    for name in ARCHIVES.values():
        if name(version) not in names:
            raise SystemExit("The draft has no %s yet." % name(version))
    if sorted(sums.splitlines()) != sorted(want.splitlines()):
        raise SystemExit("The draft's checksum file gives other values than --sha256. Do not sign: find out why first.")


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--tag", required=True)
    parser.add_argument("--sha256", action="append", default=[], help="PLATFORM=HEX from the run's log; both platforms")
    parser.add_argument("--github-repo", default=release_notes.GITHUB_REPO)
    parser.add_argument("--dry-run", action="store_true", help="sign and check, upload nothing")
    args = parser.parse_args(argv)
    version = args.tag[1:]
    if not args.tag.startswith("v") or release_notes.parse_version(version) is None:
        raise SystemExit("The tag %r is not v followed by a version." % args.tag)
    digests = wanted_digests(args.sha256)
    key = sys.stdin.buffer.read()
    if not key.strip():
        raise SystemExit("No key on standard input.")
    with open(release_publish.SIGNING_SOURCE, encoding="utf-8") as f:
        keys = release_publish.game_keys(f.read())

    gh = ["--repo", args.github_repo]
    release = json.loads(run(["gh", "release", "view", args.tag, "--json", "isDraft,assets"] + gh))
    sums = run(["gh", "release", "download", args.tag, "--pattern", release_publish.sums_name(version), "--output", "-"] + gh)
    check_draft(release, sums.decode("ascii", "replace"), version, digests)

    # Built first and apart, so nothing the compiler says ends up in a signature.
    project = os.path.join(ROOT, "DotNet", "OpenSquare.Sign")
    run(["dotnet", "build", project, "-c", "Release", "-nologo"])
    with tempfile.TemporaryDirectory() as folder:
        files = []
        for platform, name in ARCHIVES.items():
            text = "".join(run(["dotnet", "run", "--no-build", "-c", "Release", "--project", project, "--",
                                "release-sign", version, platform, digests[platform]], input=one).decode("ascii")
                           for one in split_keys(key))
            why = release_publish.signature_problem(text, version, platform, digests[platform], keys)
            if why:
                raise SystemExit("The signature for %s is not good: %s." % (platform, why))
            path = os.path.join(folder, release_publish.signature_name(name(version)))
            with open(path, "w", encoding="ascii", newline="\n") as f:
                f.write(text)
            files.append(path)
            print("Signed %s." % name(version))
        if args.dry_run:
            print("Dry run: nothing was uploaded.")
            return 0
        run(["gh", "release", "upload", args.tag] + files + ["--clobber"] + gh)
    print("Uploaded %d signatures. The waiting Release job checks them, then publishes; if it has stopped, publish "
          "by hand (docs/CI.md, \"Releases\")." % len(files))
    return 0


if __name__ == "__main__":
    sys.exit(main())
