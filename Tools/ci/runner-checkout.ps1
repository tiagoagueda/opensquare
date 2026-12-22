# Checks the pushed commit out into a clone that stays on the runner (issue #1021).
# Shared by unity.yml and release.yml.
#
#   runner-checkout.ps1 [-Clone opensquare] [-SeedLibrary]
#
# Values from the event reach this script only through the environment, never
# pasted into it (a branch name may hold $(...) or quotes, issue #523):
#   REPO_URL  the repository's clone URL
#   REF       the ref to fetch
#   SHA       the commit to check out (40 hex digits)
#
# The clone is %USERPROFILE%\forgejo-ci\<Clone>, so Unity's Library survives
# between runs and only the first run imports the whole project. -SeedLibrary
# starts a new clone from the Library of pegasus's own Unity clone, if there
# is one.
param([string]$Clone = 'opensquare', [switch]$SeedLibrary)
$ErrorActionPreference = 'Stop'
$ci = Join-Path $env:USERPROFILE 'forgejo-ci'
$dir = Join-Path $ci $Clone
$env:GIT_LFS_SKIP_SMUDGE = '1'
if ($env:SHA -notmatch '^[0-9a-f]{40}$') { "Not a commit id: $env:SHA"; exit 1 }
# No hooks and no fsmonitor command from the clone's own .git, whatever
# an earlier run left there (issue #521). An empty folder outside the clone.
$hooks = Join-Path $ci 'no-hooks'
New-Item -ItemType Directory -Force -Path $hooks | Out-Null
$safe = @('-c', "core.hooksPath=$hooks", '-c', 'core.fsmonitor=false')
if (-not (Test-Path (Join-Path $dir '.git'))) {
  git @safe clone --no-checkout $env:REPO_URL $dir
  if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
git @safe -C $dir config core.hooksPath $hooks
# A cancelled run can be killed while git holds the index, leaving index.lock behind;
# every later run on this runner then fails in seconds. A runner takes one job at a
# time, so an index.lock older than half a minute belongs to no live git.
$lock = Join-Path $dir '.git\index.lock'
if ((Test-Path $lock) -and ((Get-Item $lock).LastWriteTime -lt (Get-Date).AddSeconds(-30))) {
  "Removing a stale $lock from $((Get-Item $lock).LastWriteTime)"
  Remove-Item -Force $lock
}
$refspec = '+' + $env:REF + ':refs/remotes/ci/head'
git @safe -C $dir fetch --force --prune origin $refspec
if ($LASTEXITCODE) { exit $LASTEXITCODE }
git @safe -C $dir checkout --force --detach $env:SHA
if ($LASTEXITCODE) { exit $LASTEXITCODE }
# -x: ignored files go too (baked EntityScenes, Assets/AssetStoreTools*,
# Build, Temp, generated project files), so nothing an earlier branch
# left is compiled or shipped. Only Unity's import cache and the logs stay.
git @safe -C $dir clean -ffdx -e /Library/ -e /Logs/
if ($LASTEXITCODE) { exit $LASTEXITCODE }
git @safe -C $dir lfs pull
if ($LASTEXITCODE) { exit $LASTEXITCODE }
if ($SeedLibrary) {
  # First run: start from the Library of pegasus's own Unity clone, if there is one,
  # instead of importing every asset from nothing.
  $library = Join-Path $dir 'Library'
  $seed = Join-Path $env:USERPROFILE 'unity-ci\opensquare\Library'
  if (-not (Test-Path $library) -and (Test-Path $seed)) {
    robocopy $seed $library /E /MT:8 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { Write-Host "Copying the Library failed ($LASTEXITCODE); Unity will import from nothing." }
  }
}
"Checked out $env:SHA in $dir"
# robocopy exits 1-7 on SUCCESS (1 = files copied). Its code would otherwise be the
# step's exit status, so the first run with a seed Library failed after checking out.
exit 0
