param([string]$Output = 'TestResults/LoggerUi', [ValidateRange(1, 4)][int]$Parallelism = 2, [switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'UiHarness.ps1')
$dotnetRoot = Split-Path $PSScriptRoot -Parent
$repoRoot = Split-Path $dotnetRoot -Parent
$runRoot = Join-Path ([System.IO.Path]::GetFullPath($Output)) ('run-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runRoot -Force | Out-Null
$harness = Build-UiHarness -ToolsRoot $PSScriptRoot -SkipBuild:$SkipBuild -Failure 'Logger UI harness build failed.'
$script:reports = @()
$cases = @()
foreach ($definitionFile in (Get-ChildItem -LiteralPath (Join-Path $repoRoot 'definitions/logging') -Filter '*.logger.json' | Sort-Object Name)) {
    $calibration = $definitionFile.Name.Replace('.logger.json', '')
    foreach ($mode in @('record-stop', 'connection-failure', 'identity-change')) {
        $cases += ,@{ Definition = $definitionFile.FullName; Vectors = (Join-Path $definitionFile.DirectoryName ($calibration + '.vectors.json')); Calibration = $calibration; Mode = $mode }
    }
}
Invoke-UiBatch -Items $cases -Parallelism $Parallelism -TimeoutMilliseconds 45000 -Start {
    param($case)
    $folder = Join-Path $runRoot ($case.Calibration + '-' + $case.Mode)
    New-Item -ItemType Directory -Path $folder | Out-Null
    $report = Join-Path $folder 'report.json'
    $arguments = @('--logger-offline', '--definition', ('"' + $case.Definition + '"'), '--vectors', ('"' + $case.Vectors + '"'),
        '--vault', ('"' + (Join-Path $folder 'data') + '"'), '--report', ('"' + $report + '"'), '--screenshot', ('"' + (Join-Path $folder 'logger.png') + '"'))
    if ($case.Mode -eq 'connection-failure') { $arguments += '--fault' }
    if ($case.Mode -eq 'identity-change') { $arguments += '--identity-change' }
    $process = Start-Process -FilePath $harness -ArgumentList $arguments -WindowStyle Hidden -PassThru
    @{ Process = $process; Calibration = $case.Calibration; Mode = $case.Mode; Report = $report; TimeoutMessage = "Offline logger UI timed out: $($case.Mode)" }
} -Complete {
    param($job)
    $calibration = $job.Calibration; $mode = $job.Mode; $report = $job.Report
    if ($job.Process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $report)) {
        if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report -Raw | Write-Output }
        throw "Offline logger UI failed: $calibration $mode; see $report"
    }
    $result = Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
    if ($result.passed -ne $true -or $result.realEcuTested -ne $false) { throw "Unexpected offline UI result: $mode" }
    if ($mode -ne 'connection-failure' -and ($result.startStopCycles -ne 3 -or !$result.restartWithoutReconnectVerified -or !$result.immediateStopVerified -or !$result.separateRecordingsVerified -or !$result.recordingOffRestartVerified)) { throw "Logger restart regression missing: $calibration" }
    if ($mode -eq 'identity-change' -and !$result.identityChangeRejected) { throw "Logger identity-change regression missing: $calibration" }
    if ($mode -ne 'connection-failure' -and !$result.latestRecordingShortcutVerified) { throw "Latest-recording shortcut regression missing: $calibration" }
    if ($mode -eq 'connection-failure' -and ($result.startStopCycles -ne 1 -or !$result.connectionReleased -or $result.faultRequests -ne 1)) { throw "Logger failure cleanup regression missing: $calibration" }
    $script:reports += $result
}
$summary = @{ passed = $true; hardwareAccessed = $false; reports = $script:reports }
$summary | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $runRoot 'summary.json') -Encoding utf8
Write-Output ("Offline logger UI checks passed: " + $runRoot)
