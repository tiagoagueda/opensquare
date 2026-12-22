#!/usr/bin/env bash
# Installs the static checks' tools for Tools/ci/check.sh on Linux (issue #1035).
#
#   Tools/ci/install-linters.sh [directory]      # default /opt/os-lint
#
# ruff and shellcheck come from Python wheels pinned with hashes
# (requirements-lint.txt); actionlint and gitleaks are programs, downloaded by
# version and checked against the SHA-256 written here. In a workflow the
# directory is added to the path for the steps after this one ($GITHUB_PATH);
# elsewhere add <directory>/bin yourself. Needs python3 with venv, curl and tar.
#
# To update a program: take its new version's linux x64 checksum from the
# release's checksums file, and change the two lines below (docs/CI.md,
# "Updating the static checks").
set -euo pipefail

ACTIONLINT_VERSION=1.7.12
ACTIONLINT_SHA256=8aca8db96f1b94770f1b0d72b6dddcb1ebb8123cb3712530b08cc387b349a3d8
GITLEAKS_VERSION=8.30.1
GITLEAKS_SHA256=551f6fc83ea457d62a0d98237cbad105af8d557003051f41f3e7ca7b3f2470eb

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
dir="${1:-/opt/os-lint}"
mkdir -p "$dir/bin" "$dir/download"

python3 -m venv "$dir/venv"
"$dir/venv/bin/pip" install --quiet --require-hashes -r "$here/requirements-lint.txt"
for tool in ruff shellcheck; do ln -sf "$dir/venv/bin/$tool" "$dir/bin/$tool"; done

fetch() { # name url sha256 binary-in-archive
  local archive="$dir/download/$1.tar.gz"
  curl -fsSL --retry 3 -o "$archive" "$2"
  echo "$3  $archive" | sha256sum -c --quiet -
  tar -xzf "$archive" -C "$dir/download" "$4"
  install -m 0755 "$dir/download/$4" "$dir/bin/$1"
}
fetch actionlint "https://github.com/rhysd/actionlint/releases/download/v${ACTIONLINT_VERSION}/actionlint_${ACTIONLINT_VERSION}_linux_amd64.tar.gz" "$ACTIONLINT_SHA256" actionlint
fetch gitleaks "https://github.com/gitleaks/gitleaks/releases/download/v${GITLEAKS_VERSION}/gitleaks_${GITLEAKS_VERSION}_linux_x64.tar.gz" "$GITLEAKS_SHA256" gitleaks

if [ -n "${GITHUB_PATH:-}" ]; then echo "$dir/bin" >> "$GITHUB_PATH"; fi
echo "Installed ruff, shellcheck, actionlint and gitleaks in $dir/bin"
