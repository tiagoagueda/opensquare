# Which edit-mode tests this Unity run plays (issue #1303; docs/CI.md, "Test tiers").
#
#   test-tier.ps1 -Out <file>      # writes full or fast to the file, and says why
#
#   full  everything: main, a run started by hand, a branch whose open pull request is not marked WIP
#   fast  all but the category Slow: any other branch
#
# A branch that changes only translations, docs or the website never gets here (needs_unity.py).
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
else {
    try {
        $tier = 'fast'; $why = "no open pull request from $branch"
        for ($page = 1; $page -le 20 -and $tier -eq 'fast'; $page++) {
            $pulls = @(Invoke-RestMethod -TimeoutSec 30 -Uri "$env:SERVER/api/v1/repos/$env:REPO/pulls?state=open&limit=50&page=$page" | ForEach-Object { $_ })
            $own = @($pulls | Where-Object { $_.head.ref -ceq $branch -and $_.head.repo.full_name -eq $env:REPO })
            $ready = @($own | Where-Object { -not $_.draft })
            if ($ready.Count) { $tier = 'full'; $why = "pull request #$($ready[0].number) is open" }
            elseif ($own.Count) { $why = "pull request #$($own[0].number) is marked WIP" }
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
