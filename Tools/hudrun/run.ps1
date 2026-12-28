# Plays a HUD script (issue #619) in the built player and prints its report.
#
#   Tools\hudrun\run.ps1 <script.txt> [output folder] [player.exe] [-Width 1920 -Height 1080 -Borderless] [-Page editor -Tab generated]
#
# The player opens on the new-game page (generated map; -Page and -Tab open another menu page, such as the Scenario editor's, with -osuipage and -osuitab) in a 1600 x 900
# window (-Width and -Height change that; -Borderless makes it a borderless
# window of exactly that size; -Offscreen opens no window at all: the player
# runs in batch mode and draws its pictures into a texture of that size, which
# is what screenshots use, on any machine, issue #908); the script, its report, screenshots and the player log go to the
# output folder (default Logs\hudrun). Exit code: the player's (0 when every
# step was ok, 1 when some were not, 2 when the script could not be read).
# A player still running after -Minutes (default 120: a normal game's half
# year of waiting takes over an hour) is stopped. -Saves <folder> keeps the
# run's saved games in that folder instead of the player's own (-NoSave
# writes none).
param(
    [Parameter(Mandatory = $true, Position = 0)][string]$Script,
    [Parameter(Position = 1)][string]$Out,
    [Parameter(Position = 2)][string]$Player,
    [int]$Minutes = 120,
    [int]$Width = 1600,
    [int]$Height = 900,
    [switch]$Borderless,
    [switch]$Offscreen,
    [switch]$NoSave,
    [switch]$TickLog,
    [string]$Saves,
    [string]$Page = 'new',
    [string]$Tab = 'generated'
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $Out) { $Out = Join-Path $root 'Logs\hudrun' }
if (-not $Player) { $Player = Join-Path $root 'Build\StandaloneWindows64\OpenSquare.exe' }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$name = [IO.Path]::GetFileName($Script)
Copy-Item (Resolve-Path $Script).Path (Join-Path $Out $name) -Force
$report = Join-Path $Out ([IO.Path]::ChangeExtension($name, '.report.txt'))
Remove-Item $report -ErrorAction SilentlyContinue

# Relative files in the script (shot, dump) land in the output folder.
# Not $borderless: PowerShell names ignore case, so that is the [switch] above,
# which cannot hold a string (every screenshot run failed on it). @(...) keeps
# it an array, so + joins two arrays rather than gluing strings. Start-Process
# quotes no argument, so the paths are quoted here (a folder may have spaces).
# -Offscreen: -batchmode, never -nographics, which would leave nothing to draw with;
# Direct3D 11, as Direct3D 12 fails with no desktop (887a0022, main run 355); and the
# picture's size as -osshotwidth/-osshotheight, since asking for a screen size with no
# window hangs the player (#908).
$windowArgs = @(if ($Offscreen) { '-batchmode', '-force-d3d11', '-osshotwidth', "$Width", '-osshotheight', "$Height" }
    else { @(if ($Borderless) { '-popupwindow' }) + @('-screen-fullscreen', '0', '-screen-width', "$Width", '-screen-height', "$Height") })
$p = Start-Process -FilePath $Player -WorkingDirectory $Out -PassThru -ArgumentList ($windowArgs + @(
    '-logFile', ('"' + (Join-Path $Out 'player.log') + '"'),
    '-osfreshsettings') + @(if ($NoSave) { '-osnoautosave' }) + @(if ($TickLog) { '-osticklog' }) + @(if ($Saves) { '-ossavesfolder', ('"' + $Saves + '"') }) + @('-osuipage', $Page, '-osuitab', $Tab,
    '-osuiscript', ('"' + (Join-Path $Out $name) + '"')))
if (-not $p.WaitForExit($Minutes * 60000)) { $p.Kill(); Write-Host "Timed out after $Minutes minutes." }
if (Test-Path $report) { Get-Content $report } else { Write-Host "No report: see $(Join-Path $Out 'player.log')" }
exit $p.ExitCode
