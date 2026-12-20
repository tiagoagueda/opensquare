# Takes a picture of every HUD state (issue #491), at 1920x1080 and 1366x768.
#
#   Tools\hudrun\screens.ps1 -Player Build\StandaloneWindows64\OpenSquare.exe
#   Tools\hudrun\screens.ps1 -Player <exe> -Only dock,lens -Sizes 1920x1080
#   Tools\hudrun\screens.ps1 -Player <exe> -Log C:\somewhere\screens.log -Budget 35
#
# Plays every script in Tools\hudrun\screens\*.hud (a city, one picture per
# state) and every line of Tools\hudrun\screens\menus.txt (a menu page or a
# Settings tab, from a player that opens straight on it), once for each size.
# The pictures go to <Out>\pictures\<size>\; each script's report and player
# log to <Out>\<size>\<script>\, and the summary to <Out>\summary.txt. <Out> is
# Logs\screens by default.
#
# Offscreen (issue #908): the players run with -batchmode and open no window;
# each draws the city camera and the HUD into a texture and saves it. So it
# runs on any machine with a GPU driver, a CI runner in session 0 with nobody
# signed in included. -Window plays them in borderless windows instead, as
# before. First a player is started with -osgraphicsprobe, which says which
# graphics device it got and quits: with none, no picture can be drawn, and
# the script says so and stops there.
#
# Checks (M13 wave 2, lane R): every script in Tools\hudrun\checks\*.hud is played
# once, at the first size, after all the pictures, with a time of their own: each
# player is stopped after -CheckMinutes (default 15) and, with -CheckBudget, the checks
# still to start after that many minutes (counted from the first check) are skipped
# and listed, so they cannot starve the pictures. A script in screens\ whose first
# lines say "# hudrun-sizes: first" is played at the first size only (git.hud). A check asks the running game a
# question (does Esc open the pause menu, does a bus stop on a deck work, does
# a notice sit near its warning) and a step that answers wrongly FAILS the
# check: it is listed under "CHECKS FAILED" in the summary, written to
# <Out>\checks-failed.txt, and the script exits 4. -Only checks plays only them.
# A check's first lines may say which page the player opens on:
#   # hudrun-page: editor generated
#
# Pictures never fail it: a script that cannot run, or a step that finds nothing, is
# listed in the summary and the next one goes on. The exit code is 0 unless a
# check failed (4), so a screenshot problem cannot stop a build, and CI makes a
# step of its own fail on the checks (docs/CI.md). Each player is stopped after
# -Minutes (default 15); with -Budget, the runs still to start after that many
# minutes in all are skipped and listed. Each stage is written, with the time,
# to the console and to -Log when it is given. With -TimingMarks <file>, the
# moment the checks start is added to it (Tools\ci\run-timing.ps1).
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Player,
    [string]$Out,
    [string[]]$Sizes = @('1920x1080', '1366x768'),
    [string[]]$Only,
    [int]$Minutes = 15,
    [int]$Budget = 0,
    [int]$CheckMinutes = 15,
    [int]$CheckBudget = 0,
    [string]$Log,
    [string]$TimingMarks,
    [switch]$Window
)
$ErrorActionPreference = 'Continue'
$started = Get-Date

function Write-Stage([string]$text)
{
    $line = '{0:HH:mm:ss} {1}' -f (Get-Date), $text
    Write-Host $line
    if ($Log) { Add-Content -LiteralPath $Log -Value $line -Encoding utf8 -ErrorAction SilentlyContinue }
}

# The last lines of a player's log, into this log: why a run made nothing.
function Write-PlayerLog([string]$path, [int]$lines = 12)
{
    if (-not (Test-Path $path)) { Write-Stage "    no player log at $path"; return }
    Get-Content $path -Tail $lines -ErrorAction SilentlyContinue | ForEach-Object { Write-Stage "    | $_" }
}

# Start-Process joins its arguments with spaces and quotes none: a path is quoted here.
function Format-Path([string]$path) { return '"' + $path + '"' }

function Test-OutOfTime
{
    return $Budget -gt 0 -and ((Get-Date) - $started).TotalMinutes -ge $Budget
}

$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $Out) { $Out = Join-Path $root 'Logs\screens' }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$runner = Join-Path $PSScriptRoot 'run.ps1'
$screens = Join-Path $PSScriptRoot 'screens'
$problems = New-Object System.Collections.Generic.List[string]
$checkFailures = New-Object System.Collections.Generic.List[string]
$checksRun = 0
$skipped = New-Object System.Collections.Generic.List[string]
$taken = 0
$mode = if ($Window) { 'in borderless windows' } else { 'offscreen (batch mode, no window)' }
$stop = $null

try
{
    $Player = (Resolve-Path $Player -ErrorAction Stop).Path
    Write-Stage "screens.ps1: $Player, $mode, sizes $($Sizes -join ' '), at most $Minutes minutes a player$(if ($Budget -gt 0) { ", $Budget in all" })"
}
catch { $stop = "No player at ${Player}: $($_.Exception.Message)"; Write-Stage $stop }

# Which graphics device a player gets here. A player started with -nographics,
# or one whose device cannot start, has the Null device and can draw nothing.
if (-not $stop -and -not $Window)
{
    $probe = Join-Path $Out 'graphics.txt'
    $probeLog = Join-Path $Out 'graphics-probe.log'
    Remove-Item $probe, $probeLog -ErrorAction SilentlyContinue
    Write-Stage 'Starting a player to probe the graphics device (-batchmode -osgraphicsprobe)'
    try
    {
        $p = Start-Process -FilePath $Player -WorkingDirectory $Out -PassThru -ArgumentList @(
            '-batchmode', '-force-d3d11', '-logFile', (Format-Path $probeLog), '-osfreshsettings', '-osgraphicsprobe', (Format-Path $probe))
        if (-not $p.WaitForExit(180000))
        {
            $p.Kill()
            $stop = 'The probe player did not quit within 3 minutes: no pictures.'
        }
        elseif (Test-Path $probe)
        {
            $said = (Get-Content $probe -Raw).Trim()
            Write-Stage "Probe (exit $($p.ExitCode)): $said"
            if ($said.StartsWith('none')) { $stop = "No graphics device: no pictures. $said" }
        }
        else { $stop = "The probe player quit (exit $($p.ExitCode)) without saying which graphics device it got: no pictures." }
    }
    catch { $stop = "The probe player could not start: $($_.Exception.Message)" }
    if ($stop) { Write-Stage $stop; Write-PlayerLog $probeLog }
}

if (-not $stop)
{
    foreach ($size in $Sizes)
    {
        if ($size -notmatch '^(\d+)x(\d+)$') { $problems.Add("Bad size '$size' (write 1920x1080)"); continue }
        $w = [int]$Matches[1]; $h = [int]$Matches[2]
        $pictures = Join-Path $Out "pictures\$size"
        New-Item -ItemType Directory -Force -Path $pictures | Out-Null

        # The scripts: a city each.
        foreach ($file in Get-ChildItem $screens -Filter '*.hud' | Sort-Object Name)
        {
            $name = [IO.Path]::GetFileNameWithoutExtension($file.Name)
            if ($Only -and $Only -notcontains $name) { continue }
            if ($size -ne $Sizes[0] -and (Get-Content $file.FullName -TotalCount 12 | Where-Object { $_ -match '^#\s*hudrun-sizes:\s*first' })) { continue }
            if (Test-OutOfTime) { $skipped.Add("$size $name"); continue }
            $dir = Join-Path $Out "$size\$name"
            $begun = Get-Date
            Write-Stage "Start $name at $size"
            try
            {
                if ($Window) { & $runner $file.FullName $dir $Player -Minutes $Minutes -Width $w -Height $h -Borderless *> $null }
                else { & $runner $file.FullName $dir $Player -Minutes $Minutes -Width $w -Height $h -Offscreen *> $null }
                $code = $LASTEXITCODE
                $made = 0
                foreach ($png in Get-ChildItem $dir -Filter '*.png' -ErrorAction SilentlyContinue)
                {
                    Copy-Item $png.FullName (Join-Path $pictures $png.Name) -Force
                    $made++
                }
                $taken += $made
                $report = Join-Path $dir "$name.report.txt"
                $took = [math]::Round(((Get-Date) - $begun).TotalMinutes, 1)
                if (Test-Path $report)
                {
                    $last = Get-Content $report -Tail 1
                    Write-Stage "  $name at ${size}: exit $code, $made pictures, $took minutes; $last"
                    foreach ($l in (Select-String -Path $report -CaseSensitive -Pattern ' (REFUSED|FAIL|MISSING) '))
                    {
                        $problems.Add("$size $name : " + $l.Line.Trim())
                        Write-Stage "    $($l.Line.Trim())"
                    }
                }
                else
                {
                    $problems.Add("$size $name : no report (exit $code), see $dir\player.log")
                    Write-Stage "  $name at ${size}: no report (exit $code) after $took minutes; the end of its player log:"
                    Write-PlayerLog (Join-Path $dir 'player.log')
                }
            }
            catch { $problems.Add("$size $name : $($_.Exception.Message)"); Write-Stage "  $name at ${size}: $($_.Exception.Message)" }
        }

        # The menu pages and Settings tabs: no city, so no script.
        if (-not $Only -or $Only -contains 'menus')
        {
            foreach ($line in Get-Content (Join-Path $screens 'menus.txt'))
            {
                $line = $line.Trim()
                if ($line.Length -eq 0 -or $line.StartsWith('#')) { continue }
                $words = $line -split '\s+'
                $page = $words[0]
                $tab = if ($words.Count -gt 1) { $words[1] } else { $null }
                $label = if ($tab) { "menu-$page-$tab" } else { "menu-$page" }
                if (Test-OutOfTime) { $skipped.Add("$size $label"); continue }
                $png = Join-Path $pictures "$label.png"
                $playerLog = Join-Path $Out "$size\$label.log"
                Remove-Item $png -ErrorAction SilentlyContinue
                try
                {
                    # Offscreen: Direct3D 11 and the picture's size by our own switches; a screen size
                    # with no window hangs the player, and Direct3D 12 fails there (#908, main run 355).
                    $argv = @(if ($Window) { '-popupwindow', '-screen-fullscreen', '0', '-screen-width', "$w", '-screen-height', "$h" }
                        else { '-batchmode', '-force-d3d11', '-osshotwidth', "$w", '-osshotheight', "$h" })
                    $argv += @(
                        '-logFile', (Format-Path $playerLog), '-osfreshsettings', '-osuipage', $page)
                    if ($tab) { $argv += @('-osuitab', $tab) }
                    $argv += @('-osuishot', (Format-Path $png))
                    New-Item -ItemType Directory -Force -Path (Join-Path $Out $size) | Out-Null
                    $p = Start-Process -FilePath $Player -WorkingDirectory $pictures -PassThru -ArgumentList $argv
                    if (-not $p.WaitForExit([Math]::Min($Minutes, 3) * 60000)) { $p.Kill(); $problems.Add("$size $label : timed out") }
                    if (Test-Path $png) { $taken++; Write-Stage "  $label at ${size}: picture" }
                    else
                    {
                        $problems.Add("$size $label : no picture")
                        Write-Stage "  $label at ${size}: no picture; the end of its player log:"
                        Write-PlayerLog $playerLog 6
                    }
                }
                catch { $problems.Add("$size $label : $($_.Exception.Message)"); Write-Stage "  $label at ${size}: $($_.Exception.Message)" }
            }
        }
    }

    # The checks: once, at the first size, after all the pictures, on a time of their own (-CheckMinutes, -CheckBudget).
    # Anything but a clean report fails the check.
    if ($Sizes[0] -match '^(\d+)x(\d+)$')
    {
        $cw = [int]$Matches[1]; $ch = [int]$Matches[2]
        $checkPictures = Join-Path $Out "pictures\$($Sizes[0])"
        New-Item -ItemType Directory -Force -Path $checkPictures | Out-Null
        $checksStarted = Get-Date
        if ($TimingMarks) { Add-Content -LiteralPath $TimingMarks -Value "checks,$([DateTime]::UtcNow.ToString('o', [Globalization.CultureInfo]::InvariantCulture))" -Encoding ascii -ErrorAction SilentlyContinue }
        $checksDir = Join-Path $PSScriptRoot 'checks'
        if ($Sizes.Count -gt 0 -and (Test-Path $checksDir))
        {
            foreach ($file in Get-ChildItem $checksDir -Filter '*.hud' | Sort-Object Name)
            {
                $name = [IO.Path]::GetFileNameWithoutExtension($file.Name)
                if ($Only -and $Only -notcontains $name -and $Only -notcontains 'checks') { continue }
                if ($CheckBudget -gt 0 -and ((Get-Date) - $checksStarted).TotalMinutes -ge $CheckBudget) { $skipped.Add("check $name"); continue }
                $dir = Join-Path $Out "checks\$name"
                $begun = Get-Date
                $checksRun++
                $page = 'new'; $tab = 'generated'
                foreach ($head in (Get-Content $file.FullName -TotalCount 12))
                {
                    if ($head -match '^#\s*hudrun-page:\s*(\S+)(?:\s+(\S+))?') { $page = $Matches[1]; if ($Matches[2]) { $tab = $Matches[2] } }
                }
                Write-Stage "Check $name (page $page) at $($Sizes[0])"
                try
                {
                    if ($Window) { & $runner $file.FullName $dir $Player -Minutes $CheckMinutes -Width $cw -Height $ch -Page $page -Tab $tab -Borderless *> $null }
                    else { & $runner $file.FullName $dir $Player -Minutes $CheckMinutes -Width $cw -Height $ch -Page $page -Tab $tab -Offscreen *> $null }
                    $code = $LASTEXITCODE
                    foreach ($png in Get-ChildItem $dir -Filter '*.png' -ErrorAction SilentlyContinue) { Copy-Item $png.FullName (Join-Path $checkPictures $png.Name) -Force; $taken++ }
                    $report = Join-Path $dir "$name.report.txt"
                    $took = [math]::Round(((Get-Date) - $begun).TotalMinutes, 1)
                    if (-not (Test-Path $report))
                    {
                        $checkFailures.Add("$name : no report (exit $code), see $dir\player.log")
                        Write-Stage "  CHECK FAILED $name : no report (exit $code) after $took minutes; the end of its player log:"
                        Write-PlayerLog (Join-Path $dir 'player.log')
                        continue
                    }

                    foreach ($l in (Select-String -Path $report -CaseSensitive -Pattern ' SKIPPED ')) { Write-Stage "  check $name skipped: $($l.Line.Trim())" }
                    $bad = @(Select-String -Path $report -CaseSensitive -Pattern ' (REFUSED|FAIL|MISSING) ')
                    $done = @(Select-String -Path $report -Pattern '^# \d+ step\(s\) not ok')
                    if ($bad.Count -eq 0 -and $done.Count -eq 0)
                    {
                        $checkFailures.Add("$name : the player stopped before the last step (exit $code), see $dir\player.log")
                        Write-Stage "  CHECK FAILED $name : the report has no end: the player stopped early (exit $code)"
                    }
                    foreach ($l in $bad)
                    {
                        $checkFailures.Add("$name : " + $l.Line.Trim())
                        Write-Stage "  CHECK FAILED $name : $($l.Line.Trim())"
                    }
                    if ($bad.Count -eq 0 -and $done.Count -gt 0) { Write-Stage "  check $name passed in $took minutes" }
                }
                catch { $checkFailures.Add("$name : $($_.Exception.Message)"); Write-Stage "  CHECK FAILED $name : $($_.Exception.Message)" }
            }
        }
    }
}

# The summary also goes to <Out>\summary.txt, which CI keeps with the run's
# results (docs/CI.md, "HUD screenshots").
$lines = New-Object System.Collections.Generic.List[string]
if ($stop) { $lines.Add($stop) }
$lines.Add("$taken pictures in $(Join-Path $Out 'pictures'), $mode, in $([math]::Round(((Get-Date) - $started).TotalMinutes, 1)) minutes")
if ($skipped.Count) { $lines.Add("$($skipped.Count) runs skipped, out of time (pictures $Budget minutes, checks $CheckBudget): $($skipped -join ', ')") }
if ($checksRun -gt 0 -or $checkFailures.Count)
{
    $lines.Add("$checksRun checks played, $($checkFailures.Count) failed")
}
if ($checkFailures.Count)
{
    $lines.Add('CHECKS FAILED:')
    $checkFailures | ForEach-Object { $lines.Add("  $_") }
}
if ($problems.Count)
{
    $lines.Add("$($problems.Count) things went wrong (none stops the run):")
    $problems | ForEach-Object { $lines.Add("  $_") }
}
Write-Host ''
$lines | ForEach-Object { Write-Host $_ }
Set-Content -LiteralPath (Join-Path $Out 'summary.txt') -Value $lines -Encoding utf8 -ErrorAction SilentlyContinue
# CI fails a step of its own on this file (docs/CI.md, "Checks in a running game").
$failedFile = Join-Path $Out 'checks-failed.txt'
Remove-Item $failedFile -ErrorAction SilentlyContinue
if ($checkFailures.Count)
{
    Set-Content -LiteralPath $failedFile -Value (@("$($checkFailures.Count) checks failed:") + $checkFailures) -Encoding utf8 -ErrorAction SilentlyContinue
    exit 4
}
exit 0
