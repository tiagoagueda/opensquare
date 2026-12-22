# PSScriptAnalyzer's settings for Tools/**/*.ps1 (issue #1035; Tools/ci/check.sh).
@{
    Severity     = @('Error', 'Warning')
    ExcludeRules = @(
        # The scripts write a CI log: Write-Host is the point.
        'PSAvoidUsingWriteHost',
        # Reports a parameter used only inside a nested function (Tools/hudrun/screens.ps1's -Log).
        'PSReviewUnusedParameter'
    )
}
