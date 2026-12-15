# Removes the oldest run folders from a runner's results folder (issue #1021).
#
#   runner-prune.ps1 [-Folder results] [-Keep 50] [-Current <name>]
#
# -Folder is under %USERPROFILE%\forgejo-ci. The -Keep newest folders stay,
# and so does the one named -Current (this run's). Always exits 0: tidying up
# must never fail a run.
param([string]$Folder = 'results', [int]$Keep = 50, [string]$Current = '')
$root = Join-Path $env:USERPROFILE (Join-Path 'forgejo-ci' $Folder)
if (-not (Test-Path $root)) { exit 0 }
$old = @(Get-ChildItem $root -Directory -ErrorAction SilentlyContinue |
  Where-Object { $_.Name -ne $Current } |
  Sort-Object LastWriteTime -Descending | Select-Object -Skip $Keep)
foreach ($d in $old) { Remove-Item $d.FullName -Recurse -Force -ErrorAction SilentlyContinue }
if ($old.Count) { "Removed $($old.Count) older folders from $root (the newest $Keep stay)." }
exit 0
