param([ValidateRange(5,120)][int]$Seconds = 15)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$exe = (Resolve-Path '.\bin\Release\net8.0-windows10.0.19041.0\OpenNotch.exe').Path
$p = Start-Process $exe -ArgumentList '--idle-test' -WorkingDirectory (Split-Path $exe) -PassThru
try {
    Start-Sleep -Seconds 8
    $p.Refresh()
    if ($p.HasExited) { throw 'OpenNotch exited before measurement; close any already-running copy first.' }
    $cpuStart = $p.TotalProcessorTime.TotalSeconds
    $watch = [Diagnostics.Stopwatch]::StartNew()
    Start-Sleep -Seconds $Seconds
    $p.Refresh()
    if ($p.HasExited) { throw 'OpenNotch exited during measurement.' }
    $oneCore = 100 * ($p.TotalProcessorTime.TotalSeconds - $cpuStart) / $watch.Elapsed.TotalSeconds
    [pscustomobject]@{
        WorkingSetMiB = [math]::Round($p.WorkingSet64 / 1MB, 2)
        PrivateBytesMiB = [math]::Round($p.PrivateMemorySize64 / 1MB, 2)
        CPUPercentOneLogicalCore = [math]::Round($oneCore, 3)
        CPUPercentWholeMachine = [math]::Round($oneCore / [Environment]::ProcessorCount, 3)
        DurationSeconds = [math]::Round($watch.Elapsed.TotalSeconds, 2)
    }
} finally {
    if (!$p.HasExited) {
        [void]$p.CloseMainWindow()
        if (!$p.WaitForExit(4000)) { $p.Kill() }
    }
}