# Runs the traffic state-hash trace in a built Windows player (issue #981).
# Used by release.yml; the Linux player runs the same trace in package-linux,
# and Tools/ci/state_hash_compare.py compares the two files.
#
#   player-state-hash.ps1 -Out <file> [-Clone opensquare] [-Ticks 3000] [-Minutes 30]
#
# The player builds the test grids with no window, writes the trace and quits
# (docs/PERFORMANCE.md, "The two-machine state-hash check"). Its exit code 2
# (a grid differed from the managed step on this machine) is not a failure
# here: the file is still the one to compare. Exits 0 when the file was
# written, 1 when it was not.
param([Parameter(Mandatory = $true)][string]$Out, [string]$Clone = 'opensquare', [int]$Ticks = 3000, [int]$Minutes = 30)
$dir = Join-Path $env:USERPROFILE (Join-Path 'forgejo-ci' $Clone)
$exe = Join-Path $dir 'Build\StandaloneWindows64\OpenSquare.exe'
if (-not (Test-Path $exe)) { "The build made no player at $exe."; exit 1 }
$Out = [System.IO.Path]::GetFullPath($Out)
New-Item -ItemType Directory -Force -Path (Split-Path $Out) | Out-Null
Remove-Item $Out -ErrorAction SilentlyContinue
$log = Join-Path $dir 'Logs\ci-state-hash.log'
Remove-Item $log -ErrorAction SilentlyContinue
# Start-Process joins the arguments with spaces: quote the paths (issue #524).
$p = Start-Process $exe -ArgumentList '-batchmode', '-nographics', '-osfreshsettings', '-osstatehashtrace', $Ticks, ('"' + $Out + '"'), '-logFile', ('"' + $log + '"') -PassThru
if (-not $p.WaitForExit($Minutes * 60 * 1000)) {
  Stop-Process -Id $p.Id -Force
  "The state-hash trace did not finish in $Minutes minutes."
  Get-Content $log -Tail 40 -ErrorAction SilentlyContinue
  exit 1
}
$code = $p.ExitCode
Select-String -Path $log -Pattern 'OpenSquare: state-hash trace: ' -SimpleMatch -ErrorAction SilentlyContinue | ForEach-Object { $_.Line }
if (($code -ne 0 -and $code -ne 2) -or -not (Test-Path $Out)) {
  "The state-hash trace failed (exit code $code). Last lines of its log:"
  Get-Content $log -Tail 60 -ErrorAction SilentlyContinue
  exit 1
}
Get-Content $Out -Tail 1
"State-hash trace: $((Get-Item $Out).Length) bytes, exit code $code, on $env:COMPUTERNAME."
exit 0
