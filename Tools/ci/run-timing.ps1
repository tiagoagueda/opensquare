# Notes when each part of a Unity CI run starts, and prints the run's timing line (issue #1301).
#
#   run-timing.ps1 -Run <number> -Mark <part> [-First]   # the part starts now (and the one before it ends)
#   run-timing.ps1 -Run <number> -Summary                # the line, also kept as timing.txt
#
# The marks go to timing-marks.csv in %USERPROFILE%\forgejo-ci\results\<run>, one
# "part,time" a line; -First starts the file again (a re-run of the same run number).
# Tools\hudrun\screens.ps1 adds the mark "checks" itself (-TimingMarks). The line is what
# Tools/ci/ci_times.py reads back from the job's log:
#
#   Timing: checkout 45 s, tests 2080 s, playmode 74 s, build 1140 s, total 3339 s
#
# Always exits 0: measuring must never fail a run.
param([string]$Run, [string]$Mark, [switch]$First, [switch]$Summary)
try {
    if ($Run -notmatch '^\d+$') { Write-Host "Not a run number: $Run"; exit 0 }
    $folder = Join-Path $env:USERPROFILE (Join-Path 'forgejo-ci\results' $Run)
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    $marks = Join-Path $folder 'timing-marks.csv'
    $invariant = [Globalization.CultureInfo]::InvariantCulture
    if ($Mark) {
        if ($First) { Remove-Item $marks -ErrorAction SilentlyContinue }
        Add-Content -LiteralPath $marks -Value "$Mark,$([DateTime]::UtcNow.ToString('o', $invariant))" -Encoding ascii
    }
    if ($Summary) {
        $rows = @(Get-Content $marks -ErrorAction SilentlyContinue | ForEach-Object {
            $name, $time = $_ -split ',', 2
            [pscustomobject]@{ Name = $name; At = [DateTime]::Parse($time, $invariant, [Globalization.DateTimeStyles]::RoundtripKind) } })
        if (-not $rows.Count) { Write-Host 'No timing marks.'; exit 0 }
        $now = [DateTime]::UtcNow
        $parts = @(for ($i = 0; $i -lt $rows.Count; $i++) {
            $end = if ($i + 1 -lt $rows.Count) { $rows[$i + 1].At } else { $now }
            "$($rows[$i].Name) $([int]($end - $rows[$i].At).TotalSeconds) s" })
        $line = "Timing: $($parts -join ', '), total $([int]($now - $rows[0].At).TotalSeconds) s"
        Write-Host $line
        Set-Content -LiteralPath (Join-Path $folder 'timing.txt') -Value $line -Encoding ascii
    }
} catch { Write-Host "Timing not written: $($_.Exception.Message)" }
exit 0
