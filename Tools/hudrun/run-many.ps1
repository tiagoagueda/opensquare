#Requires -Version 7.0
# Plays several HUD scripts (issue #619) at once, each in its own player, and
# prints each one's summary as it ends.
#
#   Tools\hudrun\run-many.ps1 -Player Build\Next\OpenSquare.exe -Parallel 3 normal-heat normal-airport ...
#
# A name is a script in Tools\hudrun (with or without .txt) or a path. Each
# run's script, report, screenshots and player log go to Logs\<prefix>-<name>
# (prefix "hud"). The player keeps running in the background and takes its
# input from the script, so the windows may overlap. Exit code: the number of
# runs with a step not ok.
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory = $true)][string]$Player,
    [int]$Parallel = 3,
    [int]$Minutes = 120,
    [string]$Prefix = 'hud',
    [Parameter(Mandatory = $true, ValueFromRemainingArguments = $true)][string[]]$Scripts
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$Player = (Resolve-Path $Player).Path
$runner = Join-Path $PSScriptRoot 'run.ps1'

$runs = foreach ($s in $Scripts)
{
    $path = if (Test-Path $s) { (Resolve-Path $s).Path } else { Join-Path $PSScriptRoot ([IO.Path]::ChangeExtension($s, '.txt')) }
    if (-not (Test-Path $path)) { throw "No such script: $s" }
    $name = [IO.Path]::GetFileNameWithoutExtension($path)
    [pscustomobject]@{ Name = $name; Script = $path; Out = Join-Path $root "Logs\$Prefix-$name" }
}

$failed = 0
$runs | ForEach-Object -ThrottleLimit $Parallel -Parallel {
    $run = $_
    $start = Get-Date
    & $using:runner $run.Script $run.Out $using:Player -Minutes $using:Minutes *> $null
    $code = $LASTEXITCODE
    $report = Join-Path $run.Out "$($run.Name).report.txt"
    $lines = @("== $($run.Name) ($([int]((Get-Date) - $start).TotalMinutes) min, exit $code)")
    if (Test-Path $report)
    {
        $lines += (Get-Content $report -Tail 1)
        $lines += Select-String -Path $report -Pattern ' (REFUSED|FAIL|MISSING) | asks \|' | ForEach-Object {
            $l = $_.Line; if ($l.Length -gt 400) { $l.Substring(0, 400) } else { $l } }
    }
    else { $lines += "no report: see $(Join-Path $run.Out 'player.log')" }
    [pscustomobject]@{ Code = $code; Text = ($lines -join "`n") }
} | ForEach-Object {
    if ($_.Code -ne 0) { $failed++ }
    Write-Output $_.Text
}

exit $failed
