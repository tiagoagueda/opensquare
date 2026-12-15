# Plays one shot of the trailer (issue #851): opens its scene and flies the camera along its path, for the
# maintainer to record with a screen recorder.
#
#   Tools\showcase\trailer.ps1 -Player Build\StandaloneWindows64\OpenSquare.exe            (lists the shots)
#   Tools\showcase\trailer.ps1 -Player <exe> -Shot t1-place [-Size 3840x2160] [-Delay 5]
#   Tools\showcase\trailer.ps1 -Player <exe> -All                                          (every shot in turn)
#
# Reads Tools\showcase\trailer.txt (its header explains the fields) and the paths in Tools\showcase\paths\
# (text files, one "key x z yaw distance [tilt] [seconds]" a line: docs/CAMERA.md, "Camera paths from a
# file"). The player is started with -oscinematic, so the path plays by itself once the city has settled
# (-Delay seconds, 5 by default), and quits when it ends (-oscinematicquit). Start the recording before
# the player's window shows the city, and stop it when the window closes; the same path gives the same move
# every time. A shot that needs a console command (a disaster) runs it as the city opens.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Player,
    [string]$Shot,
    [switch]$All,
    [string]$Size = '1920x1080',
    [int]$Delay = 5,
    [int]$Minutes = 10
)
$ErrorActionPreference = 'Stop'
$Player = (Resolve-Path $Player).Path
$rows = Get-Content (Join-Path $PSScriptRoot 'trailer.txt') | Where-Object { $_.Trim() -and -not $_.TrimStart().StartsWith('#') } |
    ForEach-Object {
        $f = $_.Split('|')
        if ($f.Count -lt 7) { throw "trailer.txt: '$_' has $($f.Count) fields, not 7" }
        [pscustomobject]@{ Id = $f[0].Trim(); Scene = $f[1].Trim(); Path = $f[2].Trim(); Date = $f[3].Trim(); Time = $f[4].Trim(); Weather = $f[5].Trim(); Console = $f[6].Trim() }
    }
if (-not $Shot -and -not $All) { $rows | ForEach-Object { Write-Host "$($_.Id)  $($_.Path)" }; exit 0 }

$w, $h = $Size.Split('x')
foreach ($row in $rows) {
    if (-not $All -and $row.Id -ne $Shot) { continue }
    $path = Join-Path $PSScriptRoot "paths\$($row.Path)"
    if (-not (Test-Path $path)) { throw "no camera path $path" }
    $argv = @('-popupwindow', '-screen-fullscreen', '0', '-screen-width', $w, '-screen-height', $h, '-osfreshsettings')
    $argv += $row.Scene.Split(' ', [StringSplitOptions]::RemoveEmptyEntries)
    if ($row.Date) { $argv += @('-osdate', $row.Date) }
    if ($row.Time) { $argv += @('-ostime', $row.Time) }
    if ($row.Weather) { $argv += @('-osweather', $row.Weather) }
    if ($row.Console) { $argv += @('-osuiconsole', ('"' + $row.Console + '"'), '-osuiconsoleclose') }
    $argv += @('-oscinematic', ('"' + $path + '"'), '-oscinematicdelay', "$Delay", '-oscinematicquit')
    Write-Host ('{0:HH:mm:ss} {1}' -f (Get-Date), $row.Id)
    $p = Start-Process -FilePath $Player -PassThru -ArgumentList $argv
    if (-not $p.WaitForExit($Minutes * 60000)) { $p.Kill(); Write-Host "  timed out after $Minutes minutes" }
}
