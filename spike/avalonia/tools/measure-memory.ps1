# Measure the private working set (Task Manager's "Memory") for one process tree.
# Based on the protocol used by the Slint experiment (spike/p5/mem_footprint.ps1)
# so the Tauri / Slint / Avalonia numbers stay comparable.
#
#   pwsh -File spike/avalonia/tools/measure-memory.ps1 -Exe artifacts/publish/fw/QuotaTray.Avalonia.exe -Arguments "--show"
#   pwsh -File spike/avalonia/tools/measure-memory.ps1 -ProcessId 12345
#
# -Exe starts the process, waits -SettleSeconds, measures the tree rooted at the
# launched PID, and stops that PID again unless -KeepRunning is passed.
# WorkingSetPrivate comes from the formatted perf counter; if that counter is
# unavailable the script prints a clear error instead of substituting a
# different metric under the same label.
param(
    [string]$Exe,
    [int]$ProcessId,
    [string]$Arguments = '',
    [int]$SettleSeconds = 5,
    [switch]$KeepRunning
)

$ErrorActionPreference = 'Stop'

function Get-ProcessTree([int]$Root) {
    $procs = Get-CimInstance Win32_Process | Select-Object ProcessId, ParentProcessId, Name
    $tree = [System.Collections.Generic.List[int]]::new()
    $queue = [System.Collections.Generic.Queue[int]]::new()
    $queue.Enqueue($Root)
    while ($queue.Count -gt 0) {
        $cur = $queue.Dequeue()
        if ($tree.Contains($cur)) { continue }
        $tree.Add($cur)
        foreach ($child in $procs | Where-Object { $_.ParentProcessId -eq $cur }) {
            $queue.Enqueue([int]$child.ProcessId)
        }
    }
    return $tree
}

$started = $null
if ($Exe) {
    if (-not (Test-Path -LiteralPath $Exe)) { throw "not found: $Exe" }
    $startArgs = @{ FilePath = $Exe; PassThru = $true }
    if ($Arguments.Trim()) {
        $startArgs.ArgumentList = $Arguments
    }
    $started = Start-Process @startArgs
    Write-Output ("started pid={0}, settling for {1}s" -f $started.Id, $SettleSeconds)
    Start-Sleep -Seconds $SettleSeconds
    $ProcessId = $started.Id
}
if (-not $ProcessId) { throw 'pass -Exe or -ProcessId' }

$private = @{}
$perf = Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -ErrorAction Stop
foreach ($row in $perf) {
    if ($row.IDProcess -ne 0) {
        $private[[int]$row.IDProcess] = [int64]$row.WorkingSetPrivate
    }
}

$tree = Get-ProcessTree $ProcessId
$sumPrivate = [int64]0
$sumWorkingSet = [int64]0
foreach ($childPid in $tree) {
    $proc = Get-Process -Id $childPid -ErrorAction SilentlyContinue
    if (-not $proc) { continue }
    $priv = if ($private.ContainsKey($childPid)) { $private[$childPid] } else { 0 }
    $sumPrivate += $priv
    $sumWorkingSet += $proc.WorkingSet64
    '{0,-24} pid={1,-6} private={2,8:N1} MB  workingSet={3,8:N1} MB' -f $proc.ProcessName, $childPid, ($priv / 1MB), ($proc.WorkingSet64 / 1MB)
}
'--- {0} process(es), private total {1:N1} MB, workingSet total {2:N1} MB' -f $tree.Count, ($sumPrivate / 1MB), ($sumWorkingSet / 1MB)

if ($started -and -not $KeepRunning) {
    Get-Process -Id $started.Id -ErrorAction SilentlyContinue | Stop-Process -Force
    'stopped the instance this script started'
}
