#!/usr/bin/env python3
"""Fails when a NuGet package a solution uses has a known vulnerability (issue #1019; docs/CI.md, "Dependency updates").

    python3 Tools/ci/vulnerable_packages.py [SOLUTION ...]

Runs `dotnet list <solution> package --vulnerable --include-transitive` on
each solution (default: the Unity-free solution and the report relay's) and
fails on any package it names, or when the command itself fails (a feed it
could not reach must not read as "no vulnerabilities"). Run daily by
.forgejo/workflows/vulnerable-packages.yml. Standard library only.
"""

import subprocess
import sys

SOLUTIONS = ["DotNet/OpenSquare.Pure.sln", "Tools/report-relay/ReportRelay.slnx"]
FOUND = "has the following vulnerable packages"
NONE = "has no vulnerable packages"


def verdict(output):
    """(ok, why): ok only when the output says every project has none."""
    if FOUND in output:
        return False, "a vulnerable package is in use"
    if NONE not in output:
        return False, "the output does not say that no package is vulnerable (a feed that did not answer?)"
    return True, "no vulnerable package"


def main(argv=None):
    solutions = (sys.argv[1:] if argv is None else argv) or SOLUTIONS
    failed = 0
    for solution in solutions:
        # `dotnet list package` reads the restore's result.
        restore = subprocess.run(["dotnet", "restore", solution, "--verbosity", "quiet"], check=False)
        if restore.returncode != 0:
            print("%s: FAILED, dotnet restore exited with %d" % (solution, restore.returncode))
            failed += 1
            continue
        result = subprocess.run(["dotnet", "list", solution, "package", "--vulnerable", "--include-transitive"],
                                stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, check=False)
        print(result.stdout)
        ok, why = verdict(result.stdout)
        if result.returncode != 0:
            ok, why = False, "dotnet list exited with %d" % result.returncode
        print("%s: %s" % (solution, "ok, " + why if ok else "FAILED, " + why))
        failed += 0 if ok else 1
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
