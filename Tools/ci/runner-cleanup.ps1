# Stops what a cancelled run left running from a runner clone (issue #522, #1021).
# Shared by unity.yml and release.yml: a fix made here reaches both.
#
#   runner-cleanup.ps1 [-Clone opensquare]
#
# Cancelling a run kills the step's shell, not Unity.exe or the smoke test's
# player, which keep the project locked; the next job would then check out
# under a live editor. The runner takes one job at a time, so whatever still
# runs from this clone is left over. -Clone is the folder's name under
# %USERPROFILE%\forgejo-ci. Always exits 0.
param([string]$Clone = 'opensquare')
$dir = Join-Path $env:USERPROFILE (Join-Path 'forgejo-ci' $Clone)
$names = @($dir, $dir.Replace('\', '/'))
$left = @(Get-CimInstance Win32_Process | Where-Object {
  $p = $_
  $fromClone = $p.ExecutablePath -and $p.ExecutablePath.StartsWith($dir + '\', [StringComparison]::OrdinalIgnoreCase)
  $namesClone = ($p.Name -like 'Unity*' -or $p.Name -like 'bee_backend*') -and $p.CommandLine -and
    @($names | Where-Object { $p.CommandLine.IndexOf($_, [StringComparison]::OrdinalIgnoreCase) -ge 0 }).Count -gt 0
  $p.ProcessId -ne $PID -and ($fromClone -or $namesClone)
})
foreach ($p in $left) {
  "Stopping $($p.Name) ($($p.ProcessId)), left by an earlier run: $($p.CommandLine)"
  # /T: Unity's own helpers (shader compiler, ILPP runner) go with it.
  taskkill /PID $p.ProcessId /T /F | Out-Host
}
if ($left.Count) {
  Wait-Process -Id $left.ProcessId -Timeout 60 -ErrorAction SilentlyContinue
}
exit 0
