<#
.SYNOPSIS
  Measures start-up time, idle CPU and memory of a built OpenSSC, in demo mode.

.DESCRIPTION
  Demo mode never touches Bluetooth or the saved settings, so this is safe to run at any time.
  Start-up is the time from launching the process until its main window exists and answers messages,
  as the median of several launches. Idle CPU is processor time used over a quiet period, as a
  percentage of one core. Only processes started here are stopped.

.EXAMPLE
  dotnet build src\OpenSSC -c Release
  powershell -ExecutionPolicy Bypass -File tools\Measure-App.ps1 -Exe src\OpenSSC\bin\Release\net10.0-windows10.0.22621.0\OpenSSC.exe
#>
param(
    [Parameter(Mandatory)] [string] $Exe,
    [int] $Launches = 7,
    [int] $SettleSeconds = 8,
    [int] $IdleSeconds = 15
)

$ErrorActionPreference = 'Stop'
$Exe = (Resolve-Path $Exe).Path

function Start-Demo([string[]] $Arguments) {
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process -FilePath $Exe -ArgumentList $Arguments -PassThru
    return @{ Process = $process; Watch = $watch }
}

function Stop-Demo($Process) {
    if (-not $Process.HasExited) { $Process.Kill(); $Process.WaitForExit() }
    Start-Sleep -Milliseconds 300   # lets the single-instance mutex go
}

function Measure-Idle($Process) {
    $Process.Refresh()
    $before = $Process.TotalProcessorTime
    Start-Sleep -Seconds $IdleSeconds
    $Process.Refresh()
    [pscustomobject]@{
        CpuPercentOfOneCore = [math]::Round(($Process.TotalProcessorTime - $before).TotalSeconds / $IdleSeconds * 100, 2)
        WorkingSetMB        = [math]::Round($Process.WorkingSet64 / 1MB, 1)
        PrivateMB           = [math]::Round($Process.PrivateMemorySize64 / 1MB, 1)
        Threads             = $Process.Threads.Count
        Handles             = $Process.HandleCount
    }
}

# Start-up. The first launch warms the file cache and is not counted.
$times = @()
for ($i = 0; $i -le $Launches; $i++) {
    $demo = Start-Demo @('--demo')
    while ($true) {
        $demo.Process.Refresh()
        if ($demo.Process.HasExited) { throw 'OpenSSC exited during start-up.' }
        if ($demo.Process.MainWindowHandle -ne 0 -and $demo.Process.Responding) { break }
        if ($demo.Watch.Elapsed.TotalSeconds -gt 30) { Stop-Demo $demo.Process; throw 'No window after 30 s.' }
        Start-Sleep -Milliseconds 5
    }
    if ($i -gt 0) { $times += $demo.Watch.ElapsedMilliseconds }
    Stop-Demo $demo.Process
}
$sorted = $times | Sort-Object

# Idle, with the window open and then hidden in the notification area.
$shown = Start-Demo @('--demo')
Start-Sleep -Seconds $SettleSeconds
$idleShown = Measure-Idle $shown.Process
Stop-Demo $shown.Process

$hidden = Start-Demo @('--demo', '--background')
Start-Sleep -Seconds $SettleSeconds
$idleHidden = Measure-Idle $hidden.Process
Stop-Demo $hidden.Process

"Start-up to responsive window: median $($sorted[[int][math]::Floor($sorted.Count / 2)]) ms (min $($sorted[0]), max $($sorted[-1]), n=$($sorted.Count))"
"Idle, window open:   $($idleShown | ConvertTo-Json -Compress)"
"Idle, in background: $($idleHidden | ConvertTo-Json -Compress)"
