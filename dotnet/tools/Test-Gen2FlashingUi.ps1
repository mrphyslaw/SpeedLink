param([string]$Output='TestResults/Gen2Flashing', [string]$Executable='publish/SpeedLink.exe')
$ErrorActionPreference='Stop'
$folder=[IO.Path]::GetFullPath($Output)
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$report=Join-Path $folder 'report.json'
$process=Start-Process -FilePath ([IO.Path]::GetFullPath($Executable)) -ArgumentList @('--gen2-flash-smoke','--output',('"'+$folder+'"'),'--smoke-report',('"'+$report+'"')) -WindowStyle Hidden -PassThru
if(!$process.WaitForExit(45000)){$process.Kill();throw 'Gen 2 flashing UI check timed out.'}
if($process.ExitCode -ne 0){if(Test-Path -LiteralPath $report){Get-Content -LiteralPath $report};throw 'Gen 2 flashing UI check failed.'}
$result=Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
if(!$result.passed -or $result.hardwareAccess -or !$result.writeRequiresConfirmation -or $result.readbackPasses -ne 2 -or
    $result.driverSha256 -ne 'fc5c00b15bc5594ea6e8af7d934697b381fa7caf934526e97bb72916255b2468' -or
    $result.supportedProfiles.Count -ne 2 -or $result.supportedProfiles -notcontains 'L3ECEA000' -or $result.supportedProfiles -notcontains 'L3CGEE000'){
    throw 'Gen 2 published resources, profile coverage or idle write guard differ.'
}
Write-Output 'Standalone Gen 2 flashing resource and UI checks passed without opening hardware.'
