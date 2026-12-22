# The alpha bar's third item (issue #975, #848): a new player draws a road to the outside,
# zones homes, shops and industry, and sees the town grow in the first fifteen minutes.
#
#   Tools\hudrun\alpha-bar.ps1 -Player <release player folder>\OpenSquare.exe
#   Tools\hudrun\alpha-bar.ps1 -Player <exe> -MinPeople 10 -MinBuildings 4 -Window
#
# Plays Tools\hudrun\alpha-bar.txt with run.ps1 (a fresh profile: -osfreshsettings, and -osnoautosave, so no save is written and the Continue button stays as it was) and
# judges it. It passes only when:
#   - every step of the script is ok (none REFUSED, FAIL or MISSING) and the script ran to its end;
#   - the city has at least -MinPeople residents (default 2) after fifteen minutes at normal speed;
#   - at least -MinBuildings plots (default 2) on the zoned land hold a building;
#   - the player log has no error: no exception, no Debug.LogError or failed assertion, no crash.
#     -AllowLog takes regular expressions for errors known to be harmless here (an offline
#     machine's failed download, say); an error matching one is listed but does not fail the run.
#
# Run it against a release build (OPENSQUARE_RELEASE=1, issue #846) before a tag:
# docs/CI.md, "Alpha bar run". The player draws offscreen (-batchmode, as screens.ps1 does, #908),
# so it runs on a CI runner with no desktop; -Window plays it in a window to watch.
# The script, its report, the pictures, the player log and alpha-bar-summary.txt go to -Out
# (default Logs\alpha-bar). Exit code: 0 passed, 1 failed, 2 could not run.
[CmdletBinding()]
param(
    [string]$Player,
    [string]$Out,
    [int]$MinPeople = 2,
    [int]$MinBuildings = 2,
    [int]$Minutes = 30,
    [string[]]$AllowLog = @(),
    [switch]$Window
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $Out) { $Out = Join-Path $root 'Logs\alpha-bar' }
if (-not $Player) { $Player = Join-Path $root 'Build\StandaloneWindows64\OpenSquare.exe' }
if (-not (Test-Path $Player)) { Write-Host "No player at $Player"; exit 2 }
$Player = (Resolve-Path $Player).Path
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$script = Join-Path $PSScriptRoot 'alpha-bar.txt'
$runner = Join-Path $PSScriptRoot 'run.ps1'
$report = Join-Path $Out 'alpha-bar.report.txt'
$playerLog = Join-Path $Out 'player.log'
# An earlier run's report or log must not pass for this one's.
Remove-Item $report, $playerLog -ErrorAction SilentlyContinue

$started = Get-Date
Write-Host "Alpha bar run (issue #975): $Player, at least $MinPeople residents and $MinBuildings buildings, at most $Minutes minutes"
$code = $null
try
{
    if ($Window) { & $runner $script $Out $Player -Minutes $Minutes -NoSave *> $null }
    else { & $runner $script $Out $Player -Minutes $Minutes -Width 1920 -Height 1080 -Offscreen -NoSave *> $null }
    $code = $LASTEXITCODE
}
catch { Write-Host "The player could not be played: $($_.Exception.Message)" }
$took = [math]::Round(((Get-Date) - $started).TotalMinutes, 1)

$failures = New-Object System.Collections.Generic.List[string]
$lines = New-Object System.Collections.Generic.List[string]
$residents = $null
$buildings = $null
$byZone = ''

if (-not (Test-Path $report)) { $failures.Add("no report (player exit $code): see $playerLog") }
else
{
    $text = @(Get-Content $report)
    if (-not ($text | Where-Object { $_ -match '^# \d+ step\(s\) not ok' }))
    {
        $failures.Add("the player stopped before the script's end (exit $code): see $playerLog")
    }

    # A step's line: its number, its outcome, the step, then " | " and what it found.
    foreach ($l in $text)
    {
        if ($l -cmatch '^\s*\d+ (REFUSED|FAIL|MISSING) ') { $failures.Add('step not ok: ' + $l.Trim()) }
    }

    $people = $text | Where-Object { $_ -match '^\s*\d+ \S+\s+wait-people ' } | Select-Object -Last 1
    if ($people -and $people -match '\|\s*(\d+) residents') { $residents = [int]$Matches[1] }

    # "residential_low 3 built 20 free, commercial 0 built 8 free; free: ..." (HudScript.Plots)
    $plots = $text | Where-Object { $_ -match '^\s*\d+ \S+\s+plots ' } | Select-Object -Last 1
    if ($plots -and $plots -match '\|\s*(.*)$')
    {
        $byZone = ($Matches[1] -split '; free:')[0].Trim()
        $buildings = 0
        foreach ($m in [regex]::Matches($byZone, '(\d+) built')) { $buildings += [int]$m.Groups[1].Value }
    }
}

if ($null -eq $residents) { $failures.Add('the report gives no residents (the wait-people step did not run)') }
elseif ($residents -lt $MinPeople) { $failures.Add("$residents residents after fifteen minutes, expected at least $MinPeople") }
if ($null -eq $buildings) { $failures.Add('the report gives no plots (the plots step did not run)') }
elseif ($buildings -lt $MinBuildings) { $failures.Add("$buildings buildings on the zoned land after fifteen minutes, expected at least $MinBuildings ($byZone)") }

# Errors in the player log. Unity writes an error's message, then (with a stack trace) a line
# naming Debug.LogError, LogException or LogAssertion; an uncaught exception starts with its type.
$errors = New-Object System.Collections.Generic.List[string]
$allowed = New-Object System.Collections.Generic.List[string]
if (-not (Test-Path $playerLog)) { $failures.Add("no player log at $playerLog") }
else
{
    $log = @(Get-Content $playerLog)
    $seen = @{}
    $counted = @{}
    for ($i = 0; $i -lt $log.Count; $i++)
    {
        $l = $log[$i]
        $at = $i
        if ($l -match 'Crash!!!') { }
        elseif ($l -match '^([\w.`]+\.)?\w*Exception(: |$)') { }
        elseif ($l -match '^UnityEngine\.Debug:(LogError|LogException|LogAssertion)')
        {
            # The message is the first line of this entry (entries end with an empty line).
            $at = $i
            while ($at -gt 0 -and $log[$at - 1].Trim().Length -gt 0) { $at-- }
        }
        else { continue }

        # An exception logged with LogException is one error, not two.
        if ($counted.ContainsKey($at)) { continue }
        $counted[$at] = $true
        $what = $log[$at].Trim()
        if ($l -match 'Crash!!!') { $what = 'crash: ' + $what }
        if ($what.Length -gt 300) { $what = $what.Substring(0, 300) }
        if ($seen.ContainsKey($what)) { continue }
        $seen[$what] = $true
        if ($AllowLog | Where-Object { $what -match $_ }) { $allowed.Add("line $($at + 1): $what") }
        else { $errors.Add("line $($at + 1): $what") }
    }

    foreach ($e in $errors) { $failures.Add('error in the log, ' + $e) }
}

$passed = $failures.Count -eq 0
$lines.Add("Alpha bar run (issue #975): $(if ($passed) { 'PASSED' } else { 'FAILED' }) in $took minutes")
$lines.Add("  player: $Player")
$lines.Add("  residents: $(if ($null -eq $residents) { 'unknown' } else { $residents }) (at least $MinPeople)")
$lines.Add("  buildings: $(if ($null -eq $buildings) { 'unknown' } else { $buildings }) (at least $MinBuildings)$(if ($byZone) { ": $byZone" })")
$lines.Add("  errors in the player log: $($errors.Count)$(if ($allowed.Count) { ", and $($allowed.Count) allowed by -AllowLog" })")
if ($failures.Count)
{
    $lines.Add('FAILED:')
    $failures | ForEach-Object { $lines.Add("  $_") }
}
if ($allowed.Count)
{
    $lines.Add('Allowed errors:')
    $allowed | ForEach-Object { $lines.Add("  $_") }
}
$lines.Add("  report, pictures and player log: $Out")
$lines | ForEach-Object { Write-Host $_ }
Set-Content -LiteralPath (Join-Path $Out 'alpha-bar-summary.txt') -Value $lines -Encoding utf8 -ErrorAction SilentlyContinue
if (-not (Test-Path $report)) { exit 2 }
exit $(if ($passed) { 0 } else { 1 })
