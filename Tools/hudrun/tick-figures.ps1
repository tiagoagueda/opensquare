# The tick time and frame rate of a player on this machine (issues #1031, #1013, #816).
#
#   Tools\hudrun\tick-figures.ps1 -Player <player folder>\OpenSquare.exe [-Out folder] [-Offscreen] [-Save <city.ossave>] [-MachinePreset]
#
# Starts the player on a demo town with -osticklog (docs/COMMANDS.md) and plays tick-figures.txt, which holds
# each speed and each simulation detail for 40 s, then prints the "OpenSquare tick log:" lines of the player log
# (one per 10 s: median, 95th percentile and worst tick, ticks over 33 ms, frames, the speed reached). The
# lines go to docs/PERFORMANCE.md. The run always uses default settings (-osfreshsettings),
# so the first-launch preset is the machine's own choice (#1013).
# On a CI runner's machine run it only when no CI job runs. It stops only the player it started.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Player,
    [string]$Out,
    [int]$Minutes = 10,
    [int]$Width = 1920,
    [int]$Height = 1080,
    [switch]$Offscreen,
    [string]$Save,
    [switch]$MachinePreset
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $Out) { $Out = Join-Path $root 'Logs\tick-figures' }
if (-not (Test-Path $Player)) { Write-Host "No player at $Player"; exit 2 }
$Player = (Resolve-Path $Player).Path
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$name = 'tick-figures.txt'
Copy-Item (Join-Path $PSScriptRoot $name) (Join-Path $Out $name) -Force
$log = Join-Path $Out 'player.log'
$report = Join-Path $Out 'tick-figures.report.txt'
Remove-Item $log, $report -ErrorAction SilentlyContinue
# -Offscreen: no window (-batchmode, Direct3D 11, the picture's size as -osshotwidth/-osshotheight, as run.ps1 does, #908): for a machine reached over ssh.
$windowArgs = @(if ($Offscreen) { '-batchmode', '-force-d3d11', '-osshotwidth', "$Width", '-osshotheight', "$Height" }
    else { '-screen-fullscreen', '0', '-screen-width', "$Width", '-screen-height', "$Height" })
# The town: the demo town, or with -Save a saved city (a shipped scenario town, say) opened from the menu by the console's
# load command (-osuiconsole), single player, never written back (-osnoautosave).
$town = @(if ($Save) { '-osuipage', 'new', '-osuitab', 'generated', '-osuiconsole', ('"load ' + (Resolve-Path $Save).Path + '"') }
    else { '-osdemo', '-oszoningdemo', '-ostransportdemo' })
$extra = @(if ($MachinePreset) { '-osmachinepreset' })
$all = $windowArgs + @('-logFile', ('"' + $log + '"'), '-osfreshsettings', '-osnoautosave', '-osticklog') + $extra + $town +
    @('-osuiscript', ('"' + (Join-Path $Out $name) + '"'), '-osuireport', ('"' + $report + '"'))
$p = Start-Process -FilePath $Player -WorkingDirectory $Out -PassThru -ArgumentList $all
if (-not $p.WaitForExit($Minutes * 60000)) { $p.Kill(); Write-Host "Timed out after $Minutes minutes." }
if (Test-Path $report) { Get-Content $report }
Write-Host "--- tick log"
if (Test-Path $log) { Select-String -Path $log -Pattern 'OpenSquare tick log:' | ForEach-Object { $_.Line } }
Write-Host "--- graphics"
if (Test-Path $log) { Select-String -Path $log -Pattern 'first launch on|offscreen: graphics' | Select-Object -First 8 | ForEach-Object { $_.Line } }
exit $p.ExitCode
