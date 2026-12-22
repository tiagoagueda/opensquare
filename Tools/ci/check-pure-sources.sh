#!/usr/bin/env bash
# Lists .cs files under Assets/OpenSquare that mention no Unity namespace
# but are not linked into DotNet/OpenSquare.Pure or OpenSquare.Pure.Tests.
# They are candidates for the plain .NET build; some stay out because they
# depend on a Unity-bound file (the build tells you). Informational only,
# but it exits 1 when dotnet is missing or cannot list the projects' files,
# since every file would then look unlinked.
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$root"

if ! command -v dotnet >/dev/null 2>&1; then
  echo "check-pure-sources: dotnet is not installed" >&2
  exit 1
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# Both projects at once: an evaluation takes seconds, and they don't depend on each other.
list() { (cd DotNet && dotnet msbuild "$1/$1.csproj" -getItem:Compile) > "$work/$1.json" 2> /dev/null; }
list OpenSquare.Pure & pure=$!
list OpenSquare.Pure.Tests & tests=$!
code=0
wait "$pure" || code=1
wait "$tests" || code=1
if [ $code -ne 0 ]; then echo "check-pure-sources: dotnet msbuild failed" >&2; exit 1; fi

# msbuild prints backslashes on Windows (also JSON-escaped as \\): use forward slashes.
sed -n 's#\\\\#/#g; s#\\#/#g; s#.*"FullPath": ".*/\(Assets/OpenSquare/[^"]*\)".*#\1#p' "$work"/*.json | sort -u > "$work/linked"
if [ ! -s "$work/linked" ]; then echo "check-pure-sources: msbuild listed no files" >&2; exit 1; fi
grep -rLE '\b(UnityEngine|UnityEditor|Unity\.[A-Z])' --include='*.cs' Assets/OpenSquare | sort > "$work/candidates"
# One pass over both lists, not a search of the project's files for each candidate (issue #1302).
awk 'NR == FNR { linked[$0] = 1; next } !($0 in linked) { print "not linked: " $0 }' "$work/linked" "$work/candidates"
