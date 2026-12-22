# Checks a change as CI's Unity-free job does (issues #1033, #1035; docs/CI.md, "Checking a change").
#
#   Tools\ci\check.ps1 [--list] [--only a,b] [--skip a,b] [--strict]
#
# Runs Tools/ci/check.sh, which CI runs too, with the bash that comes with Git
# for Windows. Arguments pass through.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$bash = $null
$git = Get-Command git -ErrorAction SilentlyContinue
if ($git) {
    $candidate = Join-Path (Split-Path (Split-Path $git.Source)) 'bin\bash.exe'
    if (Test-Path $candidate) { $bash = $candidate }
}
if (-not $bash) {
    $found = Get-Command bash -ErrorAction SilentlyContinue
    if ($found -and $found.Source -notlike '*\System32\*') { $bash = $found.Source }
}
if (-not $bash) {
    Write-Host 'No bash found: install Git for Windows (it brings Git Bash), then run this again.'
    exit 69
}
Push-Location $root
try {
    & $bash 'Tools/ci/check.sh' @args
    exit $LASTEXITCODE
} finally {
    Pop-Location
}
