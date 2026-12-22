# Makes the curated screenshot set again (issue #850), the same way every time.
#
#   Tools\showcase\shoot.ps1 -Player Build\StandaloneWindows64\OpenSquare.exe
#   Tools\showcase\shoot.ps1 -Player <exe> -Only 01-real-place,09-snow -Sizes 1920x1080
#   Tools\showcase\shoot.ps1 -Player <exe> -Out C:\somewhere\shots -Delay 10
#
# Reads Tools\showcase\shots.txt (the shot list: its header explains the fields). For each shot and each
# size (1920x1080 and 3840x2160 by default) it starts the player with the shot's scene, camera, date, time
# and weather (the switches -oscamera, -osdate, -ostime and -osweather of docs/COMMANDS.md) and
# -osscreenshot, which saves the picture and quits. Pictures go to <Out>\<size>\<id>.png (Logs\showcase by
# default), each player's log to <Out>\logs\, and the list of what was made to <Out>\summary.txt.
#
# A window is needed (the screenshot is read from the screen), so run it on a machine with a desktop; the
# window is borderless and of the size asked, so a screen smaller than 3840x2160 cuts the large size
# short: take that size on a screen that fits it, or leave it out with -Sizes. The 1920x1080 pictures
# are the ones for the site (copy them with their alts.txt to site\media\screenshots, a Git LFS folder); the large ones
# are release assets, never Git (docs/OUTREACH.md). The exit code is 0 unless a picture was not made.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Player,
    [string]$Out,
    [string[]]$Sizes = @('1920x1080', '3840x2160'),
    [string[]]$Only,
    [int]$Delay = 8,
    [int]$Minutes = 40
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $Out) { $Out = Join-Path $root 'Logs\showcase' }
New-Item -ItemType Directory -Force -Path (Join-Path $Out 'logs') | Out-Null
$Out = (Resolve-Path $Out).Path
$Player = (Resolve-Path $Player).Path
$summary = New-Object System.Collections.Generic.List[string]
$failed = 0
$alts = @{}

$shots = Get-Content (Join-Path $PSScriptRoot 'shots.txt') | Where-Object { $_.Trim() -and -not $_.TrimStart().StartsWith('#') }
foreach ($line in $shots) {
    $f = $line.Split('|')
    if ($f.Count -lt 8) { throw "shots.txt: '$line' has $($f.Count) fields, not 8" }
    $id = $f[0].Trim()
    if ($Only -and ($Only -notcontains $id)) { continue }
    $scene, $camera, $date, $time, $weather, $view, $alt = $f[1].Trim(), $f[2].Trim(), $f[3].Trim(), $f[4].Trim(), $f[5].Trim(), $f[6].Trim(), $f[7].Trim()
    $menu = $scene -match '-osuipage'

    foreach ($size in $Sizes) {
        $w, $h = $size.Split('x')
        $dir = Join-Path $Out $size
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        $png = Join-Path $dir "$id.png"
        Remove-Item $png -ErrorAction SilentlyContinue

        $argv = @('-popupwindow', '-screen-fullscreen', '0', '-screen-width', $w, '-screen-height', $h,
                  '-logFile', ('"' + (Join-Path $Out "logs\$id-$size.log") + '"'), '-osfreshsettings')
        $argv += $scene.Split(' ', [StringSplitOptions]::RemoveEmptyEntries)
        if ($menu) {
            $argv += @('-osuishot', ('"' + $png + '"'))
        } else {
            if ($camera) { $argv += @('-oscamera', $camera) }
            if ($date) { $argv += @('-osdate', $date) }
            if ($time) { $argv += @('-ostime', $time) }
            if ($weather) { $argv += @('-osweather', $weather) }
            if ($view -eq 'clean') { $argv += @('-osuiconsole', 'photo', '-osuiconsoleclose') }
            elseif ($view.StartsWith('console:')) { $argv += @('-osuiconsole', ('"' + $view.Substring(8) + '"'), '-osuiconsoleclose') }
            $argv += @('-osscreenshotdelay', "$Delay", '-osscreenshot', ('"' + $png + '"'))
        }

        Write-Host ('{0:HH:mm:ss} {1} {2}' -f (Get-Date), $id, $size)
        $p = Start-Process -FilePath $Player -WorkingDirectory $Out -PassThru -ArgumentList $argv
        if (-not $p.WaitForExit($Minutes * 60000)) { $p.Kill(); Write-Host "  timed out after $Minutes minutes" }
        if (Test-Path $png) {
            $summary.Add("ok`t$size`t$id`t$view`t$alt")
            if (-not $alts.ContainsKey($size)) { $alts[$size] = New-Object System.Collections.Generic.List[string] }
            $alts[$size].Add("$id.png|$alt")
        } else {
            $summary.Add("MISSING`t$size`t$id`t$view`t$alt")
            $failed++
        }
    }
}

# alts.txt next to the pictures: what the site's build reads as their alt text (site/build.py).
foreach ($size in $alts.Keys) { $alts[$size] | Set-Content (Join-Path $Out "$size\alts.txt") -Encoding UTF8 }
$summary | Set-Content (Join-Path $Out 'summary.txt') -Encoding UTF8
$summary | ForEach-Object { Write-Host $_ }
if ($failed) { Write-Host "$failed picture(s) were not made: see $Out\logs"; exit 1 }
