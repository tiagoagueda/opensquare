# The counts of a Unity test run, and the name and message of each test that made it fail, for the job's log.
#
#   Tools\ci\test-summary.ps1 <results.xml> <heading>
#
# An inconclusive test (an Assume.That that did not hold) fails the run like a
# failed one, but Unity counts it apart (issue #1304).
param(
    [Parameter(Mandatory, Position = 0)][string]$Results,
    [Parameter(Mandatory, Position = 1)][string]$Heading
)
$ErrorActionPreference = 'Stop'
$xml = [xml](Get-Content $Results -Raw)
$run = $xml.'test-run'
$line = "${Heading}: $($run.total) total, $($run.passed) passed, $($run.failed) failed, $($run.skipped) skipped"
if ([int]$run.inconclusive -gt 0) { $line += ", $($run.inconclusive) inconclusive" }
$line
foreach ($kind in 'Failed', 'Inconclusive') {
    foreach ($t in $xml.SelectNodes("//test-case[@result='$kind']")) {
        "$($kind.ToUpperInvariant()) $($t.fullname)"
        # A failed test says why under <failure>, an inconclusive one under <reason>.
        $message = $t.SelectSingleNode('failure/message | reason/message')
        if ($message) { "  $($message.InnerText.Trim())" }
    }
}
