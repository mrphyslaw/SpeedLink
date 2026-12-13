function Invoke-UiBatch {
    param(
        [Parameter(Mandatory)][object[]]$Items,
        [Parameter(Mandatory)][int]$Parallelism,
        [Parameter(Mandatory)][scriptblock]$Start,
        [Parameter(Mandatory)][int]$TimeoutMilliseconds,
        [Parameter(Mandatory)][scriptblock]$Complete
    )
    for ($offset = 0; $offset -lt $Items.Count; $offset += $Parallelism) {
        $batch = @($Items[$offset..([Math]::Min($offset + $Parallelism - 1, $Items.Count - 1))])
        $jobs = @()
        try {
            foreach ($item in $batch) { $jobs += (& $Start $item) }
            foreach ($job in $jobs) {
                if (-not $job.Process.WaitForExit($TimeoutMilliseconds)) {
                    $job.Process.Kill()
                    throw $job.TimeoutMessage
                }
                & $Complete $job
            }
        } finally {
            foreach ($job in $jobs) {
                if ($job.Process -and -not $job.Process.HasExited) { $job.Process.Kill(); [void]$job.Process.WaitForExit() }
                if ($job.Process) { $job.Process.Dispose() }
            }
        }
    }
}

function Build-UiHarness {
    param(
        [Parameter(Mandatory)][string]$ToolsRoot,
        [switch]$SkipBuild,
        [string]$Failure = 'UI harness build failed.'
    )
    $harness = Join-Path $ToolsRoot 'SpeedLink.UiHarness/bin/Release/net10.0-windows/win-x86/SpeedLink.UiHarness.exe'
    if ($SkipBuild) {
        if (-not (Test-Path -LiteralPath $harness)) { throw 'UI harness was not built.' }
        return $harness
    }
    dotnet build (Join-Path $ToolsRoot 'SpeedLink.UiHarness/SpeedLink.UiHarness.csproj') -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw $Failure }
    return $harness
}
