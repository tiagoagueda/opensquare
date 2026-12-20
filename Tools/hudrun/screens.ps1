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
# -Parallel N plays N players at once (default 1), each with its own output folder;
# -osfreshsettings keeps each one's settings to itself. The pictures all come before the
# first check, and the log and the summary keep the order of one player at a time. CI
# plays two on a machine with four cores or more (issue #1304).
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
    [int]$Parallel = 1,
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

# run.ps1's arguments for one script, as a command line of a pwsh of its own.
function Get-ScriptArguments([string]$file, [string]$dir, [int]$minutes, [int]$width, [int]$height)
{
    return @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Format-Path $runner), (Format-Path $file), (Format-Path $dir), (Format-Path $Player),
        '-Minutes', "$minutes", '-Width', "$width", '-Height', "$height", $(if ($Window) { '-Borderless' } else { '-Offscreen' }))
}

# Plays the jobs, at most -Parallel at once, and calls $finish (job, exit code or null when it was stopped, minutes) for
# each in the order of the list. A job still to start after $limit minutes since $since is skipped and listed.
function Invoke-Job($list, [datetime]$since, [int]$limit, [scriptblock]$finish)
{
    $next = 0; $told = 0
    while ($told -lt $list.Count)
    {
        $running = @($list | Where-Object { $_.Process -and -not $_.Done })
        foreach ($job in $running)
        {
            $took = ((Get-Date) - $job.Begun).TotalMinutes
            if ($job.Process.HasExited) { $job.Code = $job.Process.ExitCode }
            # run.ps1 stops its own player after its minutes: this is for a run.ps1 that hangs, or a menu's player.
            elseif ($took -gt $job.Minutes + $(if ($job.Kind -eq 'menu') { 0 } else { 2 })) { $job.Process.Kill($true); $job.Code = $null }
            else { continue }
            $job.Took = [math]::Round($took, 1)
            $job.Done = $true
        }
        while ($next -lt $list.Count -and @($list | Where-Object { $_.Process -and -not $_.Done }).Count -lt [Math]::Max(1, $Parallel))
        {
            $job = $list[$next++]
            if ($limit -gt 0 -and ((Get-Date) - $since).TotalMinutes -ge $limit) { $skipped.Add($job.Label); $job.Done = $true; $job.Skipped = $true; continue }
            $job.Begun = Get-Date
            if ($job.Kind -ne 'menu') { Write-Stage "Start $($job.Label)" }
            try
            {
                if ($job.Kind -eq 'menu') { $job.Process = Start-Process -FilePath $Player -WorkingDirectory $job.Pictures -PassThru -ArgumentList $job.Args }
                else
                {
                    New-Item -ItemType Directory -Force -Path $job.Dir | Out-Null
                    $said = Join-Path $job.Dir 'run.log'
                    $job.Process = Start-Process -FilePath (Get-Process -Id $PID).Path -PassThru -NoNewWindow -ArgumentList $job.Args `
                        -RedirectStandardOutput $said -RedirectStandardError "$said.err"
                }
                $null = $job.Process.Handle # Without it, ExitCode is empty once the process has gone.
            }
            catch { Write-Stage "  $($job.Label): $($_.Exception.Message)"; $job.Code = $null; $job.Took = 0; $job.Done = $true }
        }
        while ($told -lt $list.Count -and $list[$told].Done)
        {
            $job = $list[$told++]
            if ($job.Skipped) { continue }
            try { & $finish $job $job.Code $job.Took }
            catch { $(if ($job.Kind -eq 'check') { $checkFailures } else { $problems }).Add("$($job.Label) : $($_.Exception.Message)"); Write-Stage "  $($job.Label): $($_.Exception.Message)" }
        }
        if ($told -lt $list.Count) { Start-Sleep -Milliseconds 500 }
    }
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
    $jobs = New-Object System.Collections.Generic.List[hashtable]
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
            $jobs.Add(@{ Kind = 'script'; Name = $name; Label = "$size $name"; Size = $size; Pictures = $pictures
                Dir = (Join-Path $Out "$size\$name"); Minutes = $Minutes
                Args = (Get-ScriptArguments $file.FullName (Join-Path $Out "$size\$name") $Minutes $w $h) })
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
                $png = Join-Path $pictures "$label.png"
                $playerLog = Join-Path $Out "$size\$label.log"
                Remove-Item $png -ErrorAction SilentlyContinue
                New-Item -ItemType Directory -Force -Path (Join-Path $Out $size) | Out-Null
                # Offscreen: Direct3D 11 and the picture's size by our own switches; a screen size
                # with no window hangs the player, and Direct3D 12 fails there (#908, main run 355).
                $argv = @(if ($Window) { '-popupwindow', '-screen-fullscreen', '0', '-screen-width', "$w", '-screen-height', "$h" }
                    else { '-batchmode', '-force-d3d11', '-osshotwidth', "$w", '-osshotheight', "$h" })
                $argv += @('-logFile', (Format-Path $playerLog), '-osfreshsettings', '-osuipage', $page)
                if ($tab) { $argv += @('-osuitab', $tab) }
                $argv += @('-osuishot', (Format-Path $png))
                $jobs.Add(@{ Kind = 'menu'; Name = $label; Label = "$size $label"; Size = $size; Pictures = $pictures
                    Png = $png; PlayerLog = $playerLog; Minutes = [Math]::Min($Minutes, 3); Args = $argv })
            }
        }
    }

    Invoke-Job $jobs $started $Budget {
        param($job, $code, $took)
        $name = $job.Name; $size = $job.Size
        if ($job.Kind -eq 'menu')
        {
            if ($null -eq $code) { $problems.Add("$($job.Label) : timed out") }
            if (Test-Path $job.Png) { $script:taken++; Write-Stage "  $name at ${size}: picture" }
            else
            {
                $problems.Add("$($job.Label) : no picture")
                Write-Stage "  $name at ${size}: no picture; the end of its player log:"
                Write-PlayerLog $job.PlayerLog 6
            }
            return
        }

        $made = 0
        foreach ($png in Get-ChildItem $job.Dir -Filter '*.png' -ErrorAction SilentlyContinue)
        {
            Copy-Item $png.FullName (Join-Path $job.Pictures $png.Name) -Force
            $made++
        }
        $script:taken += $made
        $report = Join-Path $job.Dir "$name.report.txt"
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
            $problems.Add("$size $name : no report (exit $code), see $($job.Dir)\player.log")
            Write-Stage "  $name at ${size}: no report (exit $code) after $took minutes; the end of its player log:"
            Write-PlayerLog (Join-Path $job.Dir 'player.log')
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
            $checks = New-Object System.Collections.Generic.List[hashtable]
            foreach ($file in Get-ChildItem $checksDir -Filter '*.hud' | Sort-Object Name)
            {
                $name = [IO.Path]::GetFileNameWithoutExtension($file.Name)
                if ($Only -and $Only -notcontains $name -and $Only -notcontains 'checks') { continue }
                $dir = Join-Path $Out "checks\$name"
                $page = 'new'; $tab = 'generated'
                foreach ($head in (Get-Content $file.FullName -TotalCount 12))
                {
                    if ($head -match '^#\s*hudrun-page:\s*(\S+)(?:\s+(\S+))?') { $page = $Matches[1]; if ($Matches[2]) { $tab = $Matches[2] } }
                }
                $checks.Add(@{ Kind = 'check'; Name = $name; Label = "check $name"; Size = $Sizes[0]; Dir = $dir; Minutes = $CheckMinutes
                    Args = ((Get-ScriptArguments $file.FullName $dir $CheckMinutes $cw $ch) + @('-Page', $page, '-Tab', $tab)) })
            }
            Invoke-Job $checks $checksStarted $CheckBudget {
                param($job, $code, $took)
                $name = $job.Name; $dir = $job.Dir
                $script:checksRun++
                foreach ($png in Get-ChildItem $dir -Filter '*.png' -ErrorAction SilentlyContinue) { Copy-Item $png.FullName (Join-Path $checkPictures $png.Name) -Force; $script:taken++ }
                $report = Join-Path $dir "$name.report.txt"
                if (-not (Test-Path $report))
                {
                    $checkFailures.Add("$name : no report (exit $code), see $dir\player.log")
                    Write-Stage "  CHECK FAILED $name : no report (exit $code) after $took minutes; the end of its player log:"
                    Write-PlayerLog (Join-Path $dir 'player.log')
                    return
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
