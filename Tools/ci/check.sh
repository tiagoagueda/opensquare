#!/usr/bin/env bash
# Checks a change as CI's Unity-free job does (issues #1033, #1035; docs/CI.md, "Checking a change").
#
#   Tools/ci/check.sh                    # every check, then a summary
#   Tools/ci/check.sh --list             # the checks' names
#   Tools/ci/check.sh --only ruff,format # just these
#   Tools/ci/check.sh --skip tests,tests-pt
#
# The workflow .forgejo/workflows/dotnet-tests.yml runs this same script, so the
# two cannot drift. Every check runs even when an earlier one failed. The exit
# status is 0 when none failed. A check that needs a tool this machine lacks is
# skipped with a hint (what to install: CONTRIBUTING.md, "What to install"); in CI
# (CI=true) or with --strict a missing tool fails the check instead.
#
# Bash on Linux and macOS; on Windows, Git Bash, or Tools\ci\check.ps1, which calls it.
set -uo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$root" || exit 1

# name | what | kind (strict: a failure fails the run; warn: only reported)
CHECKS=(
  "tests|.NET tests of the Unity-free code|strict"
  "tests-pt|the same tests under the pt-PT culture|strict"
  "i18n|translation problems (warnings only)|warn"
  "pure-sources|Unity-free files not covered yet|strict"
  "generated|asset generators reproduce the packages|strict"
  "generated-extras|pictures, sounds, icon and demography tables match their sources|strict"
  "mirror-readme|the GitHub mirror's README is up to date|strict"
  "workflows|no pull request can reach a host-mode runner|strict"
  "ci-tools|release, health check, third-party list and package index tools|strict"
  "bitcoin-qr|the Bitcoin QR code's SVGs match the code|strict"
  "website|the website builds|strict"
  "relay|the report relay's tests, and a publish as its Dockerfile does it|strict"
  "ruff|Python: syntax errors, undefined and unused names (ruff)|strict"
  "format|C#: dotnet format of the tool projects|strict"
  "actionlint|workflows (actionlint)|strict"
  "shellcheck|shell scripts (shellcheck)|strict"
  "powershell|PowerShell scripts (PSScriptAnalyzer)|strict"
  "secrets|no secret in the latest commits (gitleaks)|strict"
)

only=""
skip=""
strict="${CI:-}"
while [ $# -gt 0 ]; do
  case "$1" in
    --list) for c in "${CHECKS[@]}"; do IFS='|' read -r n w _ <<< "$c"; printf '%-14s %s\n' "$n" "$w"; done; exit 0 ;;
    --only) only=",$2,"; shift 2 ;;
    --skip) skip=",$2,"; shift 2 ;;
    --strict) strict=true; shift ;;
    -h|--help) sed -n '2,15p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "Unknown option: $1 (try --help)" >&2; exit 64 ;;
  esac
done

# ---- tools

if python3 -c '' 2>/dev/null; then py=python3; elif python -c '' 2>/dev/null; then py=python; else py=""; fi

SKIPPED=77 # a check's way of saying "this machine lacks a tool"

# need <command> <what to install>: ends the check as skipped (or failed in CI).
need() {
  command -v "$1" > /dev/null 2>&1 && return 0
  echo "$1 is not installed: $2"
  if [ -n "$strict" ]; then return 1; fi
  return $SKIPPED
}

# lint <tool> <args>: a pinned linter from PATH (CI: Tools/ci/install-linters.sh), else through uv.
lint() {
  local tool="$1"; shift
  if command -v "$tool" > /dev/null 2>&1; then "$tool" "$@"; return; fi
  if command -v uv > /dev/null 2>&1 && [ "$tool" != actionlint ]; then
    uv run -q --no-project --python 3.11 --with-requirements Tools/ci/requirements-lint.txt "$tool" "$@"; return
  fi
  if command -v uv > /dev/null 2>&1; then
    uv run -q --no-project --python 3.11 --with actionlint-py==1.7.12.25 actionlint "$@"; return
  fi
  echo "$tool is not installed: Tools/ci/install-linters.sh on Linux, or install uv (CONTRIBUTING.md, \"What to install\")"
  if [ -n "$strict" ]; then return 1; fi
  return $SKIPPED
}

# ---- the checks

check_tests() { need dotnet "the .NET SDK (CONTRIBUTING.md)" || return $?
  dotnet test DotNet/OpenSquare.Pure.sln -p:RestoreLockedMode=true --logger "trx;LogFileName=dotnet-results.trx" --results-directory DotNet/TestResults; }

# The container has no LANG, so the run above is culture-invariant. Players are not:
# pt-PT writes 1,5 and sorts with its own rules. TestCulture (DotNet/OpenSquare.Pure.Tests)
# sets this culture on every test thread (issue #525).
check_tests_pt() { need dotnet "the .NET SDK (CONTRIBUTING.md)" || return $?
  OPENSQUARE_TEST_CULTURE=pt-PT dotnet test DotNet/OpenSquare.Pure.sln -p:RestoreLockedMode=true \
    --logger "trx;LogFileName=dotnet-results-pt-PT.trx" --results-directory DotNet/TestResults; }

check_i18n() { need dotnet "the .NET SDK (CONTRIBUTING.md)" || return $?
  dotnet run --project DotNet/OpenSquare.I18n -- check; }

check_pure_sources() { bash Tools/ci/check-pure-sources.sh; }

check_generated() { need "${py:-python3}" "Python 3.11 or later" || return $?; "$py" Tools/assets/check_generated.py; }

# What check_generated.py cannot run (issue #1036): pictures need Blender, sounds numpy and ffmpeg. Each check
# compares hashes or text in plain Python; docs/CI.md, "Generated files".
check_generated_extras() { need "${py:-python3}" "Python 3.11 or later" || return $?
  "$py" Tools/ci/test_check_generated_extras.py && "$py" Tools/ci/check_pictures.py && "$py" Tools/ci/check_audio.py \
    && "$py" Tools/icon/draw_icon.py --check && "$py" Tools/people/tables.py --check; }

check_mirror_readme() { need "${py:-python3}" "Python 3.11 or later" || return $?; "$py" Tools/ci/github_readme.py --check; }

check_workflows() { need "${py:-python3}" "Python 3.11 or later" || return $?
  "$py" Tools/ci/test_check_workflows.py && "$py" Tools/ci/check_workflows.py; }

check_ci_tools() { need "${py:-python3}" "Python 3.11 or later" || return $?
  "$py" Tools/ci/test_release_notes.py && "$py" Tools/ci/test_release_publish.py \
    && "$py" Tools/ci/test_health_check.py && "$py" Tools/ci/test_ci_times.py && "$py" Tools/ci/test_bench_history.py && "$py" Tools/ci/test_check_third_party.py \
    && "$py" Tools/ci/check_third_party.py && "$py" Tools/modding/test_build_index.py; }

check_bitcoin_qr() { need "${py:-python3}" "Python 3.11 or later" || return $?; "$py" Tools/ci/bitcoin_qr.py --check; }

check_website() { need "${py:-python3}" "Python 3.11 or later" || return $?
  local out; out="$(mktemp -d)"
  "$py" site/test_build.py && "$py" site/build.py --out "$out/site"; local code=$?
  rm -rf "$out"; return $code; }

# The relay (issues #834, #1005): its tests, which read the game's report form, then a
# publish as its Dockerfile does it. The image itself is not built here: the CI container
# has no Docker.
check_relay() { need dotnet "the .NET SDK (CONTRIBUTING.md)" || return $?
  local out; out="$(mktemp -d)"
  dotnet test Tools/report-relay/ReportRelay.slnx -p:RestoreLockedMode=true --logger "trx;LogFileName=relay-results.trx" \
    --results-directory Tools/report-relay/TestResults \
    && dotnet publish Tools/report-relay/src/ReportRelay/ReportRelay.csproj -p:RestoreLockedMode=true -c Release -o "$out/relay"
  local code=$?
  rm -rf "$out"; return $code; }

check_ruff() { lint ruff check .; }

# The two tool projects; the game's own code under Assets/ is not held to this yet.
check_format() { need dotnet "the .NET SDK (CONTRIBUTING.md)" || return $?
  dotnet format DotNet/OpenSquare.Pure.sln --verify-no-changes --severity warn \
    --include DotNet/OpenSquare.I18n/ DotNet/OpenSquare.Sign/ DotNet/OpenSquare.I18n.Tests/ || return $?
  # The report relay (issue #1035), a solution of its own on .NET 10.
  dotnet format Tools/report-relay/ReportRelay.slnx --verify-no-changes --severity warn; }

check_actionlint() { lint actionlint -config-file .github/actionlint.yaml .forgejo/workflows/*.yml .github/workflows/*.yml; }

check_shellcheck() { local files; files="$(git ls-files 'Tools/*.sh' 'Tools/**/*.sh' | sort -u)"
  # shellcheck disable=SC2086 # one file name per line, none with a space
  lint shellcheck $files; }

check_powershell() {
  need pwsh "PowerShell 7 and its PSScriptAnalyzer module (Install-Module PSScriptAnalyzer -Scope CurrentUser)" || return $?
  # shellcheck disable=SC2016 # PowerShell's $ variables, not bash's
  pwsh -NoProfile -Command '
    if (-not (Get-Module -ListAvailable PSScriptAnalyzer)) { Write-Host "PSScriptAnalyzer is not installed: Install-Module PSScriptAnalyzer -Scope CurrentUser"; exit 77 }
    Import-Module PSScriptAnalyzer
    $found = @(Get-ChildItem Tools -Recurse -Filter *.ps1 | ForEach-Object {
      Invoke-ScriptAnalyzer -Path $_.FullName -Settings Tools/ci/PSScriptAnalyzerSettings.psd1 })
    $found | ForEach-Object { "$($_.ScriptName):$($_.Line): $($_.RuleName): $($_.Message)" }
    exit $(if ($found.Count) { 1 } else { 0 })'
  local code=$?
  if [ $code -eq $SKIPPED ] && [ -n "$strict" ]; then return 1; fi
  return $code; }

# The latest commits: GITLEAKS_COMMITS of them (default 50). CI's checkout is that deep.
check_secrets() { need gitleaks "gitleaks (Tools/ci/install-linters.sh on Linux; https://github.com/gitleaks/gitleaks)" || return $?
  gitleaks git --no-banner --redact --config .gitleaks.toml --log-opts "-n ${GITLEAKS_COMMITS:-50}" .; }

# ---- running

selected() { # name
  [ -z "$only" ] || [[ "$only" == *",$1,"* ]] || return 1
  [[ "$skip" != *",$1,"* ]]
}

# What the machine has: the times in the summary mean little without it (issue #1301).
echo "Processors: $(nproc 2> /dev/null || sysctl -n hw.ncpu 2> /dev/null || echo unknown)"

names=(); results=(); times=()
failed=0
for c in "${CHECKS[@]}"; do
  IFS='|' read -r name what kind <<< "$c"
  selected "$name" || continue
  echo
  echo "=== $name: $what"
  start=$SECONDS
  "check_${name//-/_}"
  code=$?
  took=$((SECONDS - start))
  if [ $code -eq 0 ]; then result="passed"
  elif [ $code -eq $SKIPPED ]; then result="skipped"
  elif [ "$kind" = warn ]; then result="warned"
  else result="FAILED"; failed=$((failed + 1)); fi
  names+=("$name"); results+=("$result"); times+=("$took")
done

echo
echo "=== Summary"
for i in "${!names[@]}"; do printf '%-14s %-8s %4ss\n' "${names[$i]}" "${results[$i]}" "${times[$i]}"; done
if [ "$failed" -gt 0 ]; then
  echo "$failed check(s) failed."
  exit 1
fi
echo "No check failed."
