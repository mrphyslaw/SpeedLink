param([string]$Output = 'TestResults/NavigationUi', [ValidateRange(1, 4)][int]$Parallelism = 2, [switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'UiHarness.ps1')
$runRoot = Join-Path ([IO.Path]::GetFullPath($Output)) ('run-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runRoot -Force | Out-Null
$harness = Build-UiHarness -ToolsRoot $PSScriptRoot -SkipBuild:$SkipBuild -Failure 'Navigation harness build failed.'
$script:reports = @()
$calibrations = @('L33XEH000','L35HEH000','L37JEF000','L38KEH000','L38KEG000','L39SED000','L39SEE000','L39SEF000','L3M6EG000','L3M7EF000','L3P4EM000','L3CGEE000','L3ECEA000')
Invoke-UiBatch -Items $calibrations -Parallelism $Parallelism -TimeoutMilliseconds 45000 -Start {
    param($calibration)
    $folder = Join-Path $runRoot $calibration
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    $report = Join-Path $folder 'report.json'
    $process = Start-Process -FilePath $harness -ArgumentList @('--navigation-offline','--calibration',$calibration,'--output',('"' + $folder + '"'),'--report',('"' + $report + '"')) -WindowStyle Hidden -PassThru
    @{ Process = $process; Calibration = $calibration; Report = $report; TimeoutMessage = "Navigation UI timed out: $calibration" }
} -Complete {
    param($job)
    $calibration = $job.Calibration; $report = $job.Report
    if ($job.Process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $report)) { throw "Navigation UI failed: $calibration; see $report" }
    $result = Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
    if (!$result.passed -or $result.hardwareAccessed -or !$result.synthetic -or !$result.workflow.editorCommands -or !$result.workflow.navigationPreservesEdits -or !$result.workflow.minimumLayout -or !$result.workflow.menuChecks.permanentMenus -or !$result.workflow.menuChecks.labeledNavigation -or !$result.workflow.menuChecks.navigationRemembered -or !$result.workflow.menuChecks.fourSections -or !$result.workflow.menuChecks.sharedConnection -or !$result.workflow.appearanceVerified -or !$result.workflow.gridAdjustmentsVerified -or !$result.workflow.mapFoldersVerified -or !$result.workflow.focusedMapCommands -or !$result.workflow.menuChecks.shortcutSettings -or !$result.workflow.remappedEditorShortcuts -or !$result.workflow.stableMapBrowserScroll) { throw "Unexpected navigation result: $calibration" }
    $script:reports += $result
}
@{ passed = $true; hardwareAccessed = $false; reports = $script:reports } | ConvertTo-Json -Depth 14 | Set-Content -LiteralPath (Join-Path $runRoot 'summary.json') -Encoding utf8
Write-Output ("Thirteen application-navigation workflows passed: " + $runRoot)
