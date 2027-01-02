#!/usr/bin/env python3
"""Checks the precompiled libraries and the fonts against Tools/ci/third-party-binaries.json (issue #1019; docs/CI.md, "Updating third-party binaries").

    python3 Tools/ci/check_third_party.py

Fails when a listed file's SHA-256 is not the one written down, when a file
is missing, or when the LibGit2Sharp version named in the test project
(DotNet/OpenSquare.Pure.Tests) is not the DLL's. The files are Git LFS files:
a checkout without them holds a pointer, whose `oid sha256:` line is the
file's SHA-256, so no download is needed. Standard library only.
"""

import hashlib
import json
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
LIST = os.path.join(ROOT, "Tools", "ci", "third-party-binaries.json")
TEST_PROJECT = os.path.join(ROOT, "DotNet", "OpenSquare.Pure.Tests", "OpenSquare.Pure.Tests.csproj")


def sha256_of(path):
    """The file's SHA-256: from the LFS pointer when it is one, else from the bytes."""
    with open(path, "rb") as f:
        head = f.read(200)
        if head.startswith(b"version https://git-lfs.github.com/spec/v1"):
            m = re.search(rb"^oid sha256:([0-9a-f]{64})$", head, re.M)
            return m.group(1).decode() if m else None
        digest = hashlib.sha256(head)
        for chunk in iter(lambda: f.read(1 << 20), b""):
            digest.update(chunk)
    return digest.hexdigest()


def problems(binaries, root=ROOT, project_text=None):
    found = []
    for entry in binaries:
        path = os.path.join(root, *entry["path"].split("/"))
        if not os.path.isfile(path):
            found.append("%s: the file is missing" % entry["path"])
            continue
        actual = sha256_of(path)
        if actual != entry["sha256"]:
            found.append("%s: SHA-256 is %s, the list says %s (%s %s); update Tools/ci/third-party-binaries.json "
                         "and Assets/ThirdParty/CREDITS.md" % (entry["path"], actual, entry["sha256"],
                                                              entry["package"], entry["version"]))
    if project_text is not None:
        want = [e["version"] for e in binaries if e["package"] == "LibGit2Sharp"]
        m = re.search(r'<PackageReference Include="LibGit2Sharp" Version="([^"]+)"', project_text)
        if not m:
            found.append("the test project names no LibGit2Sharp")
        elif want and m.group(1) != want[0]:
            found.append("the test project uses LibGit2Sharp %s, the DLL under Assets/Plugins is %s" % (m.group(1), want[0]))
    return found


def main():
    with open(LIST, encoding="utf-8") as f:
        binaries = json.load(f)["binaries"]
    with open(TEST_PROJECT, encoding="utf-8") as f:
        found = problems(binaries, ROOT, f.read())
    for p in found:
        print(p)
    if found:
        return 1
    print("%d precompiled libraries and fonts match their listed SHA-256." % len(binaries))
    return 0


if __name__ == "__main__":
    sys.exit(main())
