param([string]$Output = 'TestResults/DefinitionImportUi', [ValidateRange(1, 4)][int]$Parallelism = 2, [switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'UiHarness.ps1')
$runRoot = Join-Path ([System.IO.Path]::GetFullPath($Output)) ('run-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runRoot -Force | Out-Null
$harness = Build-UiHarness -ToolsRoot $PSScriptRoot -SkipBuild:$SkipBuild -Failure 'Definition import harness build failed.'
$script:reports = @()
$calibrations = @('L33XEH000','L35HEH000','L37JEF000','L38KEH000','L38KEG000','L39SED000','L39SEE000','L39SEF000','L3M6EG000','L3M7EF000','L3P4EM000','L3CGEE000','L3ECEA000')
Invoke-UiBatch -Items $calibrations -Parallelism $Parallelism -TimeoutMilliseconds 45000 -Start {
    param($calibration)
    $folder = Join-Path $runRoot $calibration
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    $report = Join-Path $folder 'report.json'
    $arguments = @('--definitions-offline','--calibration',$calibration,'--output',('"' + $folder + '"'),'--report',('"' + $report + '"'))
    $process = Start-Process -FilePath $harness -ArgumentList $arguments -WindowStyle Hidden -PassThru
    @{ Process = $process; Calibration = $calibration; Report = $report; TimeoutMessage = "Definition import UI timed out: $calibration" }
} -Complete {
    param($job)
    $calibration = $job.Calibration; $report = $job.Report
    if ($job.Process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $report)) { throw "Definition import UI failed: $calibration; see $report" }
    $result = Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
    if ($result.passed -ne $true -or $result.synthetic -ne $true -or $result.hardwareAccessed -ne $false -or $result.workflow.openEditsPreserved -ne $true -or $result.workflow.bundledRestored -ne $true -or $result.workflow.persistedInFreshWindow -ne $true) { throw "Unexpected definition import result: $calibration" }
    $script:reports += $result
}
@{ passed = $true; hardwareAccessed = $false; reports = $script:reports } | ConvertTo-Json -Depth 14 | Set-Content -LiteralPath (Join-Path $runRoot 'summary.json') -Encoding utf8
Write-Output ("Thirteen definition import workflows passed: " + $runRoot)
