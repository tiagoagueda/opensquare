# Runs Unity in batch mode for CI and local checks. Windows (PowerShell 5.1
# or 7); on Linux and macOS use unity.sh, which takes the same commands.
#
#   Tools\ci\unity.ps1 test-editmode [results.xml] [categories]
#   Tools\ci\unity.ps1 test-playmode [results.xml]
#   Tools\ci\unity.ps1 build <linux|windows|macos> [output path]
#   Tools\ci\unity.ps1 asset-editor <linux|windows|macos> [output path]
#
# [categories] plays only those tests: Text, or all but one with "!Slow"
# (docs\CI.md, "Test tiers").
#
# "build" makes the game's player (Build\<target>\), "asset-editor" the
# asset editor's (Build\AssetEditor<target>\, docs\ASSETS.md "Builds").
#
# Finds the editor version in ProjectSettings\ProjectVersion.txt under the
# default Unity Hub folder, or uses $env:UNITY_EDITOR if set. The machine must
# already have an activated Unity license (docs\CI.md, "Unity licensing").
# This script never takes or prints license credentials.
param(
    [Parameter(Position = 0)][string]$Command,
    [Parameter(Position = 1)][string]$Arg1,
    [Parameter(Position = 2)][string]$Arg2
)
$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location $root

function Show-Usage {
    Write-Host 'Tools\ci\unity.ps1 test-editmode [results.xml] [categories]'
    Write-Host 'Tools\ci\unity.ps1 test-playmode [results.xml]'
    Write-Host 'Tools\ci\unity.ps1 build <linux|windows|macos> [output path]'
    Write-Host 'Tools\ci\unity.ps1 asset-editor <linux|windows|macos> [output path]'
    exit 64
}

$version = ((Get-Content 'ProjectSettings\ProjectVersion.txt' | Where-Object { $_ -like 'm_EditorVersion:*' }) -replace '^m_EditorVersion:\s*', '').Trim()
$editor = $env:UNITY_EDITOR
if (-not $editor) { $editor = "C:\Program Files\Unity\Hub\Editor\$version\Editor\Unity.exe" }
if (-not (Test-Path $editor)) {
    Write-Host "Unity $version not found at $editor. Install it from Unity Hub or set UNITY_EDITOR."
    exit 69
}

New-Item -ItemType Directory -Force -Path 'Logs' | Out-Null

# Unity writes down which assemblies it compiled only when it is done. One that was killed on the way (a cancelled
# run) leaves new assemblies with an old record, and a later run may then take an old OpenSquare.Core for the new one
# (issue #1740). So a mark stays in Library while Unity runs, and what a killed Unity compiled is thrown away.
$mark = Join-Path $root 'Library\ci-unity-running'

# False while the Unity that left the mark still runs: the mark is its own then.
function Clear-HalfCompiled {
    if (-not (Test-Path $mark)) { return $true }
    $id = 0
    if ([int]::TryParse("$(Get-Content $mark -TotalCount 1)", [ref]$id)) {
        $running = Get-Process -Id $id -ErrorAction SilentlyContinue
        # Still at work on this project: Unity itself refuses to open it twice.
        if ($running -and $running.ProcessName -eq [IO.Path]::GetFileNameWithoutExtension($editor)) { return $false }
    }
    Write-Host 'An earlier Unity did not end by itself: all scripts are compiled again.'
    foreach ($folder in 'Library\Bee', 'Library\ScriptAssemblies') {
        $path = Join-Path $root $folder
        if (Test-Path $path) { Remove-Item -Recurse -Force $path }
    }
    Remove-Item -Force $mark
    return $true
}

function Invoke-Unity([string]$log, [string[]]$unityArgs) {
    $marks = Clear-HalfCompiled
    if ($marks) {
        New-Item -ItemType Directory -Force -Path (Split-Path $mark) | Out-Null
        Set-Content $mark 'starting'
    }
    Write-Host "Unity ${version}: $($unityArgs -join ' ')"
    # -timestamps: each log line starts with the time, so the log says where a slow run's time went (issue #1301).
    $all = @('-batchmode', '-nographics', '-timestamps', '-projectPath', $root, '-logFile', $log) + $unityArgs |
        ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }
    # Wait for Unity itself. "Start-Process -Wait" also waits for every process Unity leaves behind:
    # after a player build that was 18 minutes for a build of 87 seconds (issue #1304).
    # No -NoNewWindow either: those processes would inherit the job's output, and the runner waits until that closes.
    $p = Start-Process -FilePath $editor -ArgumentList $all -PassThru
    $null = $p.Handle # without it, Windows PowerShell 5.1 forgets the exit code
    if ($marks) { Set-Content $mark $p.Id }
    $p.WaitForExit()
    # 0 is success, 2 failed tests, 3 a run that could not start. Any other may be a crash or a kill (which gives 1).
    if ($marks -and $p.ExitCode -in 0, 2, 3) { Remove-Item -Force $mark }
    if ($p.ExitCode -ne 0) {
        Write-Host "Unity exited with $($p.ExitCode). Last lines of ${log}:"
        Get-Content $log -Tail 60 -ErrorAction SilentlyContinue | Out-Host
    }
    return $p.ExitCode
}

switch ($Command) {
    'test-editmode' {
        $results = if ($Arg1) { $Arg1 } else { Join-Path $root 'Logs\editmode-results.xml' }
        # No -quit with -runTests. Exit code 2 means tests failed, 3 means the run could not start.
        $testArgs = @('-runTests', '-testPlatform', 'EditMode', '-testResults', $results)
        if ($Arg2) { $testArgs += @('-testCategory', $Arg2) }
        $code = Invoke-Unity 'Logs\ci-editmode.log' $testArgs
        Write-Host "Results: $results"
        exit $code
    }
    'test-playmode' {
        # The tests under Assets\OpenSquare\Tests\PlayMode run in the player loop, so
        # they load scenes (issue #1021). Same exit codes as test-editmode.
        $results = if ($Arg1) { $Arg1 } else { Join-Path $root 'Logs\playmode-results.xml' }
        $code = Invoke-Unity 'Logs\ci-playmode.log' @('-runTests', '-testPlatform', 'PlayMode', '-testResults', $results)
        Write-Host "Results: $results"
        exit $code
    }
    { $_ -in 'build', 'asset-editor' } {
        $target = if ($Arg1) { @{ linux = 'Linux64'; windows = 'Win64'; macos = 'OSXUniversal' }[$Arg1] }
        if (-not $target) { Show-Usage }
        if ($Command -eq 'build') {
            $method = 'OpenSquare.Editor.PlayerBuild.BuildFromCommandLine'
            $log = "Logs\ci-build-$Arg1.log"
        } else {
            $method = 'OpenSquare.Editor.AssetEditorBuild.BuildFromCommandLine'
            $log = "Logs\ci-asset-editor-$Arg1.log"
        }
        $unityArgs = @('-quit', '-buildTarget', $target, '-executeMethod', $method)
        if ($Arg2) { $unityArgs += @('-buildOutput', $Arg2) }
        exit (Invoke-Unity $log $unityArgs)
    }
    default { Show-Usage }
}
