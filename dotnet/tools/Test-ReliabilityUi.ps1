param([string]$Output = 'TestResults/ReliabilityUi', [ValidateRange(1, 4)][int]$Parallelism = 2, [switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'UiHarness.ps1')
$runRoot = Join-Path ([System.IO.Path]::GetFullPath($Output)) ('run-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runRoot -Force | Out-Null
$harness = Build-UiHarness -ToolsRoot $PSScriptRoot -SkipBuild:$SkipBuild -Failure 'Reliability harness build failed.'
$recording = Join-Path $PSScriptRoot '../tests/fixtures/Synthetic-Speed6-log.csv'
$vectors = Join-Path $PSScriptRoot '../../definitions/logging'
$script:reports = @()
$calibrations = @('L33XEH000','L35HEH000','L37JEF000','L38KEH000','L38KEG000','L39SED000','L39SEE000','L39SEF000','L3M6EG000','L3M7EF000','L3P4EM000','L3CGEE000','L3ECEA000')
Invoke-UiBatch -Items $calibrations -Parallelism $Parallelism -TimeoutMilliseconds 45000 -Start {
    param($calibration)
    $folder = Join-Path $runRoot $calibration
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    $report = Join-Path $folder 'report.json'
    $arguments = @('--reliability-offline','--calibration',$calibration,'--output',('"' + $folder + '"'),'--report',('"' + $report + '"'),'--recording',('"' + $recording + '"'),'--vectors-root',('"' + $vectors + '"'))
    $process = Start-Process -FilePath $harness -ArgumentList $arguments -WindowStyle Hidden -PassThru
    @{ Process = $process; Calibration = $calibration; Report = $report; TimeoutMessage = "Reliability UI timed out: $calibration" }
} -Complete {
    param($job)
    $calibration = $job.Calibration; $report = $job.Report
    if ($job.Process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $report)) {
        if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report -Raw | Write-Output }
        throw "Reliability UI failed: $calibration; see $report"
    }
    $result = Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
    if (!$result.passed -or !$result.workflow.passed -or !$result.synthetic -or $result.hardwareAccessed -or $result.workflow.cases.Count -lt 20) { throw "Unexpected reliability result: $calibration" }
    foreach ($required in @('Empty editor: unsupported-program reports one recoverable error', 'Edited multi-map workspace: unsupported-program reports one recoverable error', 'Rejected unsupported-program preserves unsaved bytes and undo', 'Rejected unsupported-program preserves docked and detached maps, selections and zoom', 'Supported calibration-only modified ROM opens after unsupported rejection', 'Unexpected programming errors still reach fatal crash reporting')) {
        if ($result.workflow.cases -notcontains $required) { throw "Missing ROM rejection regression: $calibration; $required" }
    }
    $script:reports += $result
}
@{ passed = $true; hardwareAccessed = $false; reports = $script:reports } | ConvertTo-Json -Depth 14 | Set-Content -LiteralPath (Join-Path $runRoot 'summary.json') -Encoding utf8
Write-Output ('Thirteen reliability workflows passed: ' + $runRoot)
