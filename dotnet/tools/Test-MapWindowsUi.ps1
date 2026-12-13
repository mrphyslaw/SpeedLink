param([string]$Output = 'TestResults/MapWindowsUi', [ValidateRange(1, 4)][int]$Parallelism = 2, [switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'UiHarness.ps1')
$runRoot = Join-Path ([IO.Path]::GetFullPath($Output)) ('run-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runRoot -Force | Out-Null
$harness = Build-UiHarness -ToolsRoot $PSScriptRoot -SkipBuild:$SkipBuild -Failure 'Map windows harness build failed.'
$script:reports = @()
$calibrations = @('L33XEH000','L35HEH000','L37JEF000','L38KEH000','L38KEG000','L39SED000','L39SEE000','L39SEF000','L3M6EG000','L3M7EF000','L3P4EM000','L3CGEE000','L3ECEA000')
Invoke-UiBatch -Items $calibrations -Parallelism $Parallelism -TimeoutMilliseconds 120000 -Start {
    param($calibration)
    $folder = Join-Path $runRoot $calibration
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    $report = Join-Path $folder 'report.json'
    $stderr = Join-Path $folder 'stderr.log'
    $process = Start-Process -FilePath $harness -ArgumentList @('--map-windows-offline','--calibration',$calibration,'--output',('"' + $folder + '"'),'--report',('"' + $report + '"')) -WindowStyle Hidden -RedirectStandardError $stderr -PassThru
    @{ Process = $process; Calibration = $calibration; Report = $report; Stderr = $stderr; TimeoutMessage = "Map window UI timed out: $calibration" }
} -Complete {
    param($job)
    $process = $job.Process; $calibration = $job.Calibration; $report = $job.Report; $stderr = $job.Stderr
    if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $report)) {
        Write-Output ("Map window harness exit code: " + $process.ExitCode)
        if (Test-Path -LiteralPath $stderr) { Get-Content -LiteralPath $stderr -Tail 80 | Write-Output }
        if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report -Raw | Write-Output }
        throw "Map window UI failed: $calibration; see $report"
    }
    $result = Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
    if (!$result.passed -or !$result.workflow.passed -or !$result.synthetic -or $result.hardwareAccessed -or $result.workflow.cases.Count -lt 57) { throw "Unexpected map windows result: $calibration" }
    foreach ($required in @('Five scalar panes fit together at 1280x850', 'Five scalar panes fit together at 1024x768', 'Value cards wrap at roughly half the old pane width at 1024x768', 'Value cards reflow to available space when the browser is shown', 'Apply and Cancel appear only while a value is being edited', 'Reopening the calibration restores compact card sizes and maps', 'Compact scalar retains full help and units through Map info', 'Compact invalid input still blocks export without changing bytes', 'Compact state undo restores exact original bytes')) {
        if ($result.workflow.cases -notcontains $required) { throw "Missing compact pane regression: $calibration; $required" }
    }
    foreach ($required in @('Bottom map widens across empty space without moving either upper map', 'Manual resizing allows overlap without moving the covered map', 'Choosing a covered map brings it to the front without changing its bounds', 'Moving one pane allows overlap and leaves all other panes in place', 'The visible corner resize handle receives pointer input', 'Opening another map preserves independently sized panes', 'Docking back restores only that pane''s bounds', 'Smaller workspaces scroll without moving independently sized maps', 'Reopening a ROM restores each pane''s independent position and size', 'Reopening a ROM restores overlapping map stacking order', 'Escape cancels a resize even when keyboard focus belongs to another map', 'Resizing preserves invalid pending input and still blocks ROM export', 'Mixed scalar and table panes resize into empty space without shifting other rows')) {
        if ($result.workflow.cases -notcontains $required) { throw "Missing independent resize regression: $calibration; $required" }
    }
    foreach ($required in @(
        'Blank map header space receives drag input while pinned',
        'The pin button still receives pointer input',
        'Browsing replaces the reusable map pane',
        'Fresh surfaces give the table the available room',
        'F4 opens the full map graph',
        'Table button returns to the grid',
        'Bulk editing tools can be revealed',
        'Close other maps keeps the active view even when it must take the first pane',
        'Close other maps keeps the panes open when any has invalid input',
        'Replacing the preview keeps the pinned map''s size and position',
        'Unpinning changes only the clicked pane and keeps both maps open',
        'Browsing reuses the most recently active unpinned pane without changing the other pane',
        'Invalid scalar input blocks preview replacement without losing the draft',
        'Valid input is applied before preview replacement',
        'Tabs share applied edits and undo history',
        'The trailing plus opens and selects an empty workspace',
        'Invalid pending input keeps the current workspace selected',
        'Invalid grid input also blocks a workspace switch',
        'Returning to a tab restores its pins, selection and detached window bounds',
        'Reopening the ROM restores workspace names, selected tab and preview',
        'Deleting a tab removes only its layout and retains applied edits',
        'Detached maps dock to every edge without shifting the pinned map',
        'Old fuel feedback layouts reopen the same ROM addresses under the new names'
    )) {
        if ($result.workflow.cases -notcontains $required) { throw "Missing workspace tab regression: $calibration; $required" }
    }
    $script:reports += $result
}
@{ passed = $true; hardwareAccessed = $false; reports = $script:reports } | ConvertTo-Json -Depth 14 | Set-Content -LiteralPath (Join-Path $runRoot 'summary.json') -Encoding utf8
Write-Output ('Thirteen map window workflows passed: ' + $runRoot)
