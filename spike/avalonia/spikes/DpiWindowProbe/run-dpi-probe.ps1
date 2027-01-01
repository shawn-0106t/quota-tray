# S2 DPI probe orchestrator.
# Starts DpiWindowProbe twice (mode=default and mode=donotround), captures the
# composited desktop region around the window at physical pixel scale, saves
# measurements to spike/avalonia/evidence/s2/dpi-window-<mode>.json and the
# screenshots next to them. The probe removes itself; nothing is left running.
$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class S2DpiAware {
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    public static string Enable() {
        bool ok = SetProcessDpiAwarenessContext(new IntPtr(-4)); // PER_MONITOR_AWARE_V2
        return "SetProcessDpiAwarenessContext(-4)=" + ok;
    }
}
'@
Write-Output ([S2DpiAware]::Enable())
Add-Type -AssemblyName System.Drawing

$scriptDir = $PSScriptRoot
$repoRoot = (Resolve-Path (Join-Path $scriptDir '..\..\..\..')).Path
$evidenceDir = Join-Path $repoRoot 'spike\avalonia\evidence\s2'
New-Item -ItemType Directory -Force -Path $evidenceDir | Out-Null
$proj = Join-Path $scriptDir 'DpiWindowProbe.csproj'

dotnet build $proj -c Debug --nologo | Select-Object -Last 5
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed: $LASTEXITCODE" }
$exe = Join-Path $scriptDir 'bin\Debug\net10.0-windows\DpiWindowProbe.exe'

foreach ($mode in @('default', 'donotround')) {
    $ready = Join-Path $env:TEMP "qt-s2-dpi-$mode-ready.json"
    $exitFlag = Join-Path $env:TEMP "qt-s2-dpi-$mode-exit.flag"
    $out = Join-Path $evidenceDir "dpi-window-$mode.json"
    $png = Join-Path $evidenceDir "dpi-window-$mode.png"
    foreach ($f in @($ready, $exitFlag, $out, $png)) { if (Test-Path $f) { Remove-Item $f -Force } }

    $proc = Start-Process -FilePath $exe -ArgumentList @('--mode', $mode, '--ready', $ready, '--exit', $exitFlag, '--out', $out) -PassThru
    $deadline = (Get-Date).AddSeconds(25)
    while (-not (Test-Path $ready) -and -not $proc.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 100 }
    if (-not (Test-Path $ready)) {
        if (-not $proc.HasExited) { $proc.Kill() }
        throw "probe($mode) did not reach ready state"
    }

    $info = Get-Content $ready -Raw -Encoding UTF8 | ConvertFrom-Json
    $region = $info.captureRegion
    Start-Sleep -Milliseconds 250
    try {
        $w = [int]$region.width
        $h = [int]$region.height
        $bmp = [System.Drawing.Bitmap]::new($w, $h)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen([int]$region.x, [int]$region.y, 0, 0, [System.Drawing.Size]::new($w, $h))
        $g.Dispose()
        $bmp.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
    }
    catch {
        if (-not $proc.HasExited) { $proc.Kill() }
        throw
    }
    Write-Output "captured $mode region=($($region.x),$($region.y),$($region.width)x$($region.height)) -> $(Split-Path $png -Leaf)"

    Set-Content -Path $exitFlag -Value 'captured' -Encoding ASCII
    if (-not $proc.WaitForExit(15000)) { $proc.Kill(); throw "probe($mode) did not exit" }
    Write-Output "probe($mode) exit=$($proc.ExitCode)"
    if ($proc.ExitCode -ne 0) { throw "probe($mode) exit code $($proc.ExitCode)" }
    if (Test-Path $out) {
        $m = Get-Content $out -Raw -Encoding UTF8 | ConvertFrom-Json
        Write-Output "mode=$($m.mode) cornerPreference=$($m.cornerPreference.readBack) windowRect=$($m.'win32.windowRect'.left),$($m.'win32.windowRect'.top),$($m.'win32.windowRect'.width)x$($m.'win32.windowRect'.height) errorsPx=$($m.errorsPx | ConvertTo-Json -Compress)"
    }
    foreach ($f in @($ready, $exitFlag)) { if (Test-Path $f) { Remove-Item $f -Force } }
}

Write-Output 'leftover probe processes:'
Get-Process -Name 'DpiWindowProbe' -ErrorAction SilentlyContinue | Select-Object Id, ProcessName | Format-Table -AutoSize | Out-String
