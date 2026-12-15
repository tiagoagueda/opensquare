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

# msbuild prints backslashes on Windows (also JSON-escaped as \\): use forward slashes.
linked="$(cd DotNet && dotnet msbuild OpenSquare.Pure/OpenSquare.Pure.csproj -getItem:Compile 2>/dev/null; \
          dotnet msbuild OpenSquare.Pure.Tests/OpenSquare.Pure.Tests.csproj -getItem:Compile 2>/dev/null)" \
  || { echo "check-pure-sources: dotnet msbuild failed" >&2; exit 1; }
linked="$(sed 's#\\\\#/#g; s#\\#/#g' <<<"$linked")"

grep -rLE '\b(UnityEngine|UnityEditor|Unity\.[A-Z])' --include='*.cs' Assets/OpenSquare | sort | while read -r f; do
  if ! grep -q "\"FullPath\": \"[^\"]*/${f}\"" <<<"$linked"; then
    echo "not linked: $f"
  fi
done
