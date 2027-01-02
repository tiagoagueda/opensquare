#!/usr/bin/env bash
# Checks a change as CI's Unity-free job does (issues #1033, #1035; docs/CI.md, "Checking a change").
#
#   Tools/ci/check.sh                    # every check, then a summary
#   Tools/ci/check.sh --list             # the checks' names
#   Tools/ci/check.sh --only ruff,format # just these
#   Tools/ci/check.sh --skip tests,tests-pt
#   Tools/ci/check.sh --jobs 4           # up to four checks at once (CI does four)
#
# The workflow .forgejo/workflows/dotnet-tests.yml runs this same script, so the
# two cannot drift. Every check runs even when an earlier one failed; those that
# need the built .NET solution share one build. The exit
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
  "build|the .NET solution builds (the tests and translation checks use it)|strict"
  "tests|.NET tests of the Unity-free code|strict"
  "tests-pt|the same tests under the pt-PT culture|strict"
  "strings|tests of the string tools, and the game's texts and template|strict"
  "strings-pt|the same tests under the pt-PT culture|strict"
  "i18n|translation problems (warnings only)|warn"
  "pure-sources|Unity-free files not covered yet|strict"
  "generated|asset generators reproduce the packages|strict"
  "generated-extras|pictures, sounds, icon and demography tables match their sources|strict"
  "mirror-readme|the GitHub mirror's README is up to date|strict"
  "workflows|no pull request can reach a host-mode runner|strict"
  "tuples|tests of the analyzer that finds tuples Unity's NUnit never takes as equal|strict"
  "ci-tools|release, health check, third-party list, package index and Weblate screenshot tools|strict"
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

# The checks that use what "build" built, and those that wait for all others
# (dotnet format loads the projects again, and must not meet a build).
NEED_BUILD=",tests,tests-pt,strings,strings-pt,i18n,"
RUN_LAST=",format,"

only=""
skip=""
strict="${CI:-}"
jobs=1
while [ $# -gt 0 ]; do
  case "$1" in
    --list) for c in "${CHECKS[@]}"; do IFS='|' read -r n w _ <<< "$c"; printf '%-14s %s\n' "$n" "$w"; done; exit 0 ;;
    --only) only=",$2,"; shift 2 ;;
    --skip) skip=",$2,"; shift 2 ;;
    --strict) strict=true; shift ;;
    --jobs) jobs="$2"; shift 2 ;;
    -h|--help) sed -n '2,17p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "Unknown option: $1 (try --help)" >&2; exit 64 ;;
  esac
done
case "$jobs" in ""|*[!0-9]*) echo "--jobs takes a number" >&2; exit 64 ;; esac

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

check_build() { need dotnet "the .NET SDK (CONTRIBUTING.md)" || return $?
  # The translation checks alone need only the string tools, not the game's tests, which take a minute to compile.
  local what=DotNet/OpenSquare.Pure.sln
  if ! selected tests && ! selected tests-pt && [[ "$only" != *",build,"* ]]; then
    what=DotNet/OpenSquare.I18n.Tests/OpenSquare.I18n.Tests.csproj
  fi
  dotnet build "$what" -p:RestoreLockedMode=true; }

# dotnet_test <project> <results name>: the built project's tests, with a .trx of their own, and a
# temporary folder of their own: both cultures run at once, and some tests look for what others left there.
dotnet_test() {
  local temp; temp="$(mktemp -d "$work/XXXX")"
  TMPDIR="$temp" TMP="$temp" TEMP="$temp" dotnet test "DotNet/$1/$1.csproj" --no-build --logger "trx;LogFileName=$2.trx" --results-directory DotNet/TestResults; }

check_tests() { need dotnet "the .NET SDK (CONTRIBUTING.md)" || return $?
  dotnet_test OpenSquare.Pure.Tests dotnet-results; }

# The container has no LANG, so the run above is culture-invariant. Players are not:
# pt-PT writes 1,5 and sorts with its own rules. TestCulture (DotNet/OpenSquare.Pure.Tests)
# sets this culture on every test thread (issue #525).
check_tests_pt() { need dotnet "the .NET SDK (CONTRIBUTING.md)" || return $?
  OPENSQUARE_TEST_CULTURE=pt-PT dotnet_test OpenSquare.Pure.Tests dotnet-results-pt-PT; }

check_strings() { need dotnet "the .NET SDK (CONTRIBUTING.md)" || return $?
  dotnet_test OpenSquare.I18n.Tests strings-results; }

check_strings_pt() { need dotnet "the .NET SDK (CONTRIBUTING.md)" || return $?
  OPENSQUARE_TEST_CULTURE=pt-PT dotnet_test OpenSquare.I18n.Tests strings-results-pt-PT; }

check_i18n() { need dotnet "the .NET SDK (CONTRIBUTING.md)" || return $?
  dotnet run --no-build --project DotNet/OpenSquare.I18n -- check; }

check_pure_sources() { bash Tools/ci/check-pure-sources.sh; }

check_generated() { need "${py:-python3}" "Python 3.11 or later" || return $?; "$py" Tools/assets/check_generated.py; }

# What check_generated.py cannot run (issue #1036): pictures need Blender, sounds numpy and ffmpeg. Each check
# compares hashes or text in plain Python; docs/CI.md, "Generated files".
check_generated_extras() { need "${py:-python3}" "Python 3.11 or later" || return $?
  "$py" Tools/ci/test_check_generated_extras.py && "$py" Tools/ci/check_pictures.py && "$py" Tools/ci/check_audio.py \
    && "$py" Tools/icon/draw_icon.py --check && "$py" Tools/people/tables.py --check \
    && "$py" Tools/signs/draw_signs.py --check; }

check_mirror_readme() { need "${py:-python3}" "Python 3.11 or later" || return $?; "$py" Tools/ci/github_readme.py --check; }

check_workflows() { need "${py:-python3}" "Python 3.11 or later" || return $?
  "$py" Tools/ci/test_check_workflows.py && "$py" Tools/ci/check_workflows.py; }

# The analyzer itself runs in "build": OpenSquare.Pure.Tests is compiled with it. This tests it on a copy.
check_tuples() { need "${py:-python3}" "Python 3.11 or later" || return $?; need dotnet "the .NET SDK (CONTRIBUTING.md)" || return $?
  "$py" Tools/ci/test_tuple_equality.py; }

check_ci_tools() { need "${py:-python3}" "Python 3.11 or later" || return $?
  "$py" Tools/ci/test_release_notes.py && "$py" Tools/ci/test_release_publish.py \
    && "$py" Tools/ci/test_health_check.py && "$py" Tools/ci/test_ci_times.py && "$py" Tools/ci/test_slow_tests.py \
    && "$py" Tools/ci/test_bench_history.py && "$py" Tools/ci/test_check_third_party.py \
    && "$py" Tools/ci/check_third_party.py && "$py" Tools/modding/test_build_index.py \
    && "$py" Tools/weblate/test_upload_screenshots.py && "$py" Tools/wiki/test_build_wiki.py \
    && "$py" Tools/foundations/test_bridge_foundations.py && "$py" Tools/foundations/bridge_foundations_tool.py check; }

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

# Side by side, the compiler and MSBuild processes that .NET leaves waiting for the next build would hold
# about 1 GB that the tests need: CI's container has 3 (issue #1302). MSBuild reads both from the environment.
if [ "$jobs" -gt 1 ]; then export MSBUILDDISABLENODEREUSE=1 UseSharedCompilation=false; fi

# The container's memory, where Linux tells (cgroup v2): how many processes were ended for
# want of memory, and the most that was in use, in MB (caches not counted).
cgroup=/sys/fs/cgroup
memory_event() {
  local key value
  [ -r "$cgroup/memory.events" ] || { echo 0; return; }
  while read -r key value; do if [ "$key" = "$1" ]; then echo "$value"; return; fi; done < "$cgroup/memory.events"
  echo 0
}
most_memory=0
note_memory() {
  local key value sum=0
  [ -r "$cgroup/memory.events" ] || return 0
  while read -r key value; do case "$key" in anon|shmem) sum=$((sum + value / 1048576)) ;; esac; done < "$cgroup/memory.stat"
  if [ "$sum" -gt "$most_memory" ]; then most_memory=$sum; fi
}
kills_before="$(memory_event oom_kill)"; full_before="$(memory_event oom)"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
trap 'kill $(jobs -p) 2> /dev/null; exit 130' INT TERM

all=(); needs_build=""
for c in "${CHECKS[@]}"; do
  IFS='|' read -r name _ _ <<< "$c"
  if selected "$name"; then
    all+=("$name")
    case "$NEED_BUILD" in *",$name,"*) needs_build=true ;; esac
  fi
done
# The build runs whenever a check that uses it does, also when --only names just that check.
if [ -n "$needs_build" ]; then case " ${all[*]} " in *" build "*) ;; *) all=(build "${all[@]}") ;; esac; fi

# run_check <name>: runs it and writes its exit status and seconds to $work/<name>.done.
run_check() {
  local start=$SECONDS code
  if [[ "$NEED_BUILD" == *",$1,"* ]] && ! built; then
    echo "Not run: the .NET solution did not build (the check \"build\")."
    code=1
  else
    "check_${1//-/_}"
    code=$?
  fi
  echo "$code $((SECONDS - start))" > "$work/$1.part" && mv "$work/$1.part" "$work/$1.done"
}

# Skipped (no .NET SDK) is not failed: the check then says itself what is missing.
built() { local code; read -r code _ < "$work/build.done" && { [ "$code" -eq 0 ] || [ "$code" -eq $SKIPPED ]; }; }

title() {
  local c name what
  for c in "${CHECKS[@]}"; do
    IFS='|' read -r name what _ <<< "$c"
    if [ "$name" = "$1" ]; then echo; echo "=== $name: $what"; fi
  done
}

# ready <name>: whether it may start now: after the build if it needs it, and the last ones after all others.
ready() {
  local other
  if [[ "$NEED_BUILD" == *",$1,"* ]] && [ ! -f "$work/build.done" ]; then return 1; fi
  if [[ "$RUN_LAST" == *",$1,"* ]]; then
    for other in "${all[@]}"; do
      [[ "$RUN_LAST" == *",$other,"* ]] || [ -f "$work/$other.done" ] || return 1
    done
  fi
  return 0
}

if [ "$jobs" -le 1 ]; then
  for name in ${all[@]+"${all[@]}"}; do title "$name"; run_check "$name"; done
else
  # Side by side. Each check writes to a file, printed in the usual order as soon as those before it are.
  # No "wait -n": macOS still has bash 3.2.
  waiting=(${all[@]+"${all[@]}"}); printed=0
  while [ "$printed" -lt "${#all[@]}" ]; do
    running=0
    for name in "${all[@]}"; do
      if [ -f "$work/$name.started" ] && [ ! -f "$work/$name.done" ]; then running=$((running + 1)); fi
    done
    later=()
    for name in ${waiting[@]+"${waiting[@]}"}; do
      if [ "$running" -lt "$jobs" ] && ready "$name"; then
        : > "$work/$name.started"
        run_check "$name" > "$work/$name.log" 2>&1 < /dev/null &
        running=$((running + 1))
      else
        later+=("$name")
      fi
    done
    waiting=(${later[@]+"${later[@]}"})
    while [ "$printed" -lt "${#all[@]}" ] && [ -f "$work/${all[$printed]}.done" ]; do
      title "${all[$printed]}"
      cat "$work/${all[$printed]}.log"
      printed=$((printed + 1))
    done
    note_memory
    sleep 0.2
  done
  wait
fi

echo
echo "=== Summary"
failed=0
for c in "${CHECKS[@]}"; do
  IFS='|' read -r name _ kind <<< "$c"
  [ -f "$work/$name.done" ] || continue
  read -r code took < "$work/$name.done"
  if [ "$code" -eq 0 ]; then result="passed"
  elif [ "$code" -eq $SKIPPED ]; then result="skipped"
  elif [ "$kind" = warn ] && [ "$code" -lt 128 ]; then result="warned"
  else result="FAILED"; failed=$((failed + 1)); fi
  printf '%-14s %-8s %4ss\n' "$name" "$result" "$took"
done
echo "All of it: ${SECONDS}s, $jobs at a time."
if [ "$most_memory" -gt 0 ]; then
  limit=max; read -r limit < "$cgroup/memory.max" || true
  if [ "$limit" = max ]; then limit="no limit"; else limit="limit $((limit / 1048576)) MB"; fi
  echo "Memory: at most $most_memory MB ($limit)."
fi
# A process that was ended for memory may be one whose check only warns, or one nobody waits for.
kills=$(($(memory_event oom_kill) - kills_before))
if [ "$kills" -gt 0 ]; then
  # "oom" counts only the container's own limit; a machine without memory ends processes without raising it (#1778).
  if [ "$(memory_event oom)" -gt "$full_before" ]; then why="The container reached its memory limit"; advice="Try fewer --jobs."
  else why="The machine this runs on ran out of memory, not this container"; advice="Run it again; nothing here needs fixing."; fi
  echo "$why, and $kills process(es) were killed: these results can't be trusted. $advice"
  failed=$((failed + 1))
fi
if [ "$failed" -gt 0 ]; then
  echo "$failed check(s) failed."
  exit 1
fi
echo "No check failed."
