# Starts a built Windows player and checks it stays up (issue #1021).
# Shared by unity.yml and release.yml.
#
#   player-smoke.ps1 [-Clone opensquare] [-Seconds 40]
#
# The player must start and stay up for 40 s. A type the player's Mono cannot
# load crashes it before any scene, which the edit-mode tests (run in the
# editor) do not see. Exits 0 when the player starts, 1 when it does not.
param([string]$Clone = 'opensquare', [int]$Seconds = 40)
$dir = Join-Path $env:USERPROFILE (Join-Path 'forgejo-ci' $Clone)
$exe = Join-Path $dir 'Build\StandaloneWindows64\OpenSquare.exe'
if (-not (Test-Path $exe)) { "The build made no player at $exe."; exit 1 }
$smoke = Join-Path $dir 'Logs\ci-player-smoke.log'
Remove-Item $smoke -ErrorAction SilentlyContinue
# Start-Process joins the arguments with spaces: quote the log's path,
# which has a space when the user profile's folder does (issue #524).
$p = Start-Process $exe -ArgumentList '-batchmode', '-nographics', '-osfreshsettings', '-logFile', ('"' + $smoke + '"') -PassThru
Start-Sleep -Seconds $Seconds
$alive = -not $p.HasExited
if ($alive) { Stop-Process -Id $p.Id -Force }
if (-not (Test-Path $smoke)) {
  "The player wrote no log at $smoke (it $(if ($alive) { 'was running' } else { "exited with $($p.ExitCode)" }))."
  exit 1
}
if (-not $alive -or (Select-String -Path $smoke -Pattern 'Crash!!!' -SimpleMatch -Quiet)) {
  'The built player crashed at start-up. Last lines of its log:'
  Get-Content $smoke -Tail 60 -ErrorAction SilentlyContinue
  exit 1
}
'The built player starts.'
exit 0
