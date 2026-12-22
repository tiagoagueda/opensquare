# Which edit-mode tests this Unity run plays (issue #1303; docs/CI.md, "Test tiers").
#
#   test-tier.ps1 -Out <file>      # writes full, fast or text to the file, and says why
#
#   full  everything: main, a run started by hand, a branch with an open pull request
#   fast  all but the category Slow: any other branch
#   text  only the category Text: weblate, whose pushes change only translation files
#
# From the environment, never pasted into a script (issue #523): REF and EVENT (the run's),
# SERVER and REPO (where to ask for open pull requests; they are public, so no token).
# When the server cannot be asked, the tier is full: never fewer tests by accident.
param([string]$Out)
$branch = $env:REF -replace '^refs/heads/', ''
$tier = 'full'
if ($env:REF -notlike 'refs/heads/*') { $why = "$env:REF is not a branch" }
elseif ($env:EVENT -ne 'push') { $why = 'started by hand' }
elseif ($branch -eq 'main') { $why = 'main' }
elseif ($branch -eq 'weblate') { $tier = 'text'; $why = 'translation files only' }
else {
    try {
        $tier = 'fast'; $why = "no open pull request from $branch"
        for ($page = 1; $page -le 20 -and $tier -eq 'fast'; $page++) {
            $pulls = @(Invoke-RestMethod -TimeoutSec 30 -Uri "$env:SERVER/api/v1/repos/$env:REPO/pulls?state=open&limit=50&page=$page" | ForEach-Object { $_ })
            $own = @($pulls | Where-Object { $_.head.ref -ceq $branch -and $_.head.repo.full_name -eq $env:REPO })
            if ($own.Count) { $tier = 'full'; $why = "pull request #$($own[0].number) is open" }
            if (-not $pulls.Count) { break }
        }
    } catch { $tier = 'full'; $why = "could not ask for open pull requests: $($_.Exception.Message)" }
}
Write-Host "Test tier: $tier ($why)"
if ($Out) {
    New-Item -ItemType Directory -Force -Path (Split-Path $Out) | Out-Null
    Set-Content -LiteralPath $Out -Value $tier -Encoding ascii
}
exit 0
