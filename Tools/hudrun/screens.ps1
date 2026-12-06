# Takes a picture of every HUD state (issue #491), at 1920x1080 and 1366x768.
#
#   Tools\hudrun\screens.ps1 -Player Build\StandaloneWindows64\OpenSquare.exe
#   Tools\hudrun\screens.ps1 -Player <exe> -Only dock,lens -Sizes 1920x1080
#
# Plays every script in Tools\hudrun\screens\*.hud (a city, one picture per
# state) and every line of Tools\hudrun\screens\menus.txt (a menu page or a
# Settings tab, from a player that opens straight on it), once for each size.
# The pictures go to <Out>\pictures\<size>\; each script's report and player
# log to <Out>\<size>\<script>\, and the summary to <Out>\summary.txt. <Out> is
# Logs\screens by default.
#
# It never fails: a script that cannot run, or a step that finds nothing, is
# listed in the summary and the next one goes on. The exit code is always 0,
# so a CI step that runs it cannot stop a build. Each player is stopped after
# -Minutes (default 15). Needs a machine with a display and a GPU.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Player,
    [string]$Out,
    [string[]]$Sizes = @('1920x1080', '1366x768'),
    [string[]]$Only,
    [int]$Minutes = 15
)
$ErrorActionPreference = 'Continue'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $Out) { $Out = Join-Path $root 'Logs\screens' }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$Player = (Resolve-Path $Player).Path
$runner = Join-Path $PSScriptRoot 'run.ps1'
$screens = Join-Path $PSScriptRoot 'screens'
$problems = New-Object System.Collections.Generic.List[string]
$taken = 0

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
        $dir = Join-Path $Out "$size\$name"
        Write-Host "== $name at $size"
        try
        {
            & $runner $file.FullName $dir $Player -Minutes $Minutes -Width $w -Height $h -Borderless *> $null
            $code = $LASTEXITCODE
            $report = Join-Path $dir "$name.report.txt"
            if (Test-Path $report)
            {
                Get-Content $report -Tail 1 | Write-Host
                foreach ($l in (Select-String -Path $report -Pattern ' (REFUSED|FAIL|MISSING) ')) { $problems.Add("$size $name : " + $l.Line.Trim()) }
            }
            else { $problems.Add("$size $name : no report (exit $code), see $dir\player.log") }
            foreach ($png in Get-ChildItem $dir -Filter '*.png' -ErrorAction SilentlyContinue)
            {
                Copy-Item $png.FullName (Join-Path $pictures $png.Name) -Force
                $taken++
            }
        }
        catch { $problems.Add("$size $name : $($_.Exception.Message)") }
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
            Remove-Item $png -ErrorAction SilentlyContinue
            Write-Host "== $label at $size"
            try
            {
                $argv = @('-screen-fullscreen', '0', '-screen-width', "$w", '-screen-height', "$h", '-popupwindow',
                    '-logFile', (Join-Path $Out "$size\$label.log"), '-osuipage', $page)
                if ($tab) { $argv += @('-osuitab', $tab) }
                $argv += @('-osuishot', $png)
                New-Item -ItemType Directory -Force -Path (Join-Path $Out $size) | Out-Null
                $p = Start-Process -FilePath $Player -WorkingDirectory $pictures -PassThru -ArgumentList $argv
                if (-not $p.WaitForExit([Math]::Min($Minutes, 3) * 60000)) { $p.Kill(); $problems.Add("$size $label : timed out") }
                if (Test-Path $png) { $taken++ } else { $problems.Add("$size $label : no picture") }
            }
            catch { $problems.Add("$size $label : $($_.Exception.Message)") }
        }
    }
}

# The summary also goes to <Out>\summary.txt, which CI keeps with the run's
# results (docs/CI.md, "HUD screenshots").
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("$taken pictures in $(Join-Path $Out 'pictures')")
if ($problems.Count)
{
    $lines.Add("$($problems.Count) things went wrong (none stops the run):")
    $problems | ForEach-Object { $lines.Add("  $_") }
}
Write-Host ''
$lines | ForEach-Object { Write-Host $_ }
Set-Content -LiteralPath (Join-Path $Out 'summary.txt') -Value $lines -Encoding utf8 -ErrorAction SilentlyContinue
exit 0
