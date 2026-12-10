param(
    [Parameter(Mandatory = $true)]
    [string]$EvidenceDir,
    [double]$PollSeconds = 2.0,
    [double]$MaxWaitSeconds = 2400.0,
    [double]$MaxHeartbeatStaleSec = 20.0,
    [double]$MaxTickStallSec = 35.0,
    [double]$MaxGpuTempC = 85.0,
    [double]$MinFreeRamMb = 250.0
)

$ErrorActionPreference = 'Continue'
if (-not (Test-Path $EvidenceDir)) {
    New-Item -ItemType Directory -Path $EvidenceDir -Force | Out-Null
}

$hwCsvPath = Join-Path $EvidenceDir "watchdog_hardware.csv"
$statusJsonPath = Join-Path $EvidenceDir "watchdog_status.json"
$heartbeatPath = Join-Path $EvidenceDir "heartbeat.json"
$finalSummaryPath = Join-Path $EvidenceDir "final_summary.json"
$thermalFlagPath = Join-Path $EvidenceDir "thermal_abort.flag"

if (-not (Test-Path $hwCsvPath)) {
    "timestamp_utc,wall_elapsed_sec,unity_alive,unity_ws_mb,gpu_util_pct,vram_used_mb,vram_total_mb,gpu_temp_c,free_ram_mb,heartbeat_age_sec,tick_stall_sec,sim_tick,stage_id,health_state" | Out-File -FilePath $hwCsvPath -Encoding utf8
}

$startWall = Get-Date
$lastObservedTick = -1
$lastTickChangeTime = Get-Date
$lastObservedFrame = -1
$lastFrameChangeTime = Get-Date
$deadUnityStrikes = 0
$thermalStrikes = 0
$ramStrikes = 0

function Classify-WatchdogState {
    param(
        [bool]$ProcessAlive,
        [bool]$Completed,
        [bool]$Failed,
        [bool]$TimedOut,
        [bool]$Paused,
        [double]$HeartbeatAgeSec,
        [double]$TickStallSec,
        [double]$FrameStallSec,
        [double]$MaxHbStale,
        [double]$MaxTickStall
    )
    if ($Completed) { return "Completed" }
    if ($TimedOut) { return "TimedOut" }
    if ($Failed) { return "Failed" }
    if (-not $ProcessAlive) { return "Unresponsive" }
    if ($HeartbeatAgeSec -gt $MaxHbStale) {
        if ($FrameStallSec -gt $MaxHbStale) { return "Unresponsive" }
        return "MonitoringDisconnected"
    }
    if ($Paused) { return "PausedIntentionally" }
    if ($TickStallSec -gt $MaxTickStall) { return "ResponsiveStalled" }
    return "ResponsiveProgressing"
}

while ($true) {
    $now = Get-Date
    $wallElapsed = ($now - $startWall).TotalSeconds

    $unityProcs = @(Get-Process -Name "Unity" -ErrorAction SilentlyContinue)
    $unityAlive = $unityProcs.Count -gt 0
    $unityWsMb = 0.0
    if ($unityAlive) {
        $deadUnityStrikes = 0
        $unityWsMb = [Math]::Round(($unityProcs | Measure-Object -Property WorkingSet64 -Sum).Sum / 1MB, 1)
    } else {
        $deadUnityStrikes++
    }

    # GPU telemetry
    $gpuUtil = -1
    $vramUsed = -1
    $vramTotal = -1
    $gpuTemp = -1
    try {
        $smiOut = & nvidia-smi --query-gpu=utilization.gpu,memory.used,memory.total,temperature.gpu --format=csv,noheader,nounits 2>$null
        if ($LASTEXITCODE -eq 0 -and $smiOut) {
            $firstLine = ($smiOut -split "`r?`n" | Select-Object -First 1).Trim()
            $parts = $firstLine -split ","
            if ($parts.Count -ge 4) {
                $gpuUtil = [double]($parts[0].Trim())
                $vramUsed = [double]($parts[1].Trim())
                $vramTotal = [double]($parts[2].Trim())
                $gpuTemp = [double]($parts[3].Trim())
            }
        }
    } catch {}

    # Free RAM
    $freeRamMb = -1.0
    try {
        $os = Get-CimInstance Win32_OperatingSystem -ErrorAction SilentlyContinue
        if ($os) {
            $freeRamMb = [Math]::Round($os.FreePhysicalMemory / 1024.0, 1)
        }
    } catch {}

    # Thermal & memory hardware guard (2 consecutive violations required)
    if ($gpuTemp -gt $MaxGpuTempC) { $thermalStrikes++ } else { $thermalStrikes = 0 }
    if ($freeRamMb -gt 0 -and $freeRamMb -lt $MinFreeRamMb) { $ramStrikes++ } else { $ramStrikes = 0 }
    if (-not (Test-Path $thermalFlagPath)) {
        if ($thermalStrikes -ge 2) {
            "Thermal guard triggered: GPU temp=${gpuTemp}C > limit=${MaxGpuTempC}C at $($now.ToUniversalTime().ToString('o'))" | Out-File -FilePath $thermalFlagPath -Encoding utf8
        } elseif ($ramStrikes -ge 2) {
            "Memory guard triggered: Free RAM=${freeRamMb}MB < limit=${MinFreeRamMb}MB at $($now.ToUniversalTime().ToString('o'))" | Out-File -FilePath $thermalFlagPath -Encoding utf8
        }
    }

    # Heartbeat read
    $hbAge = 9999.0
    $simTick = -1
    $stageId = ""
    $paused = $false
    $frameCount = -1
    $hbRawHealth = ""
    if (Test-Path $heartbeatPath) {
        try {
            $item = Get-Item $heartbeatPath
            $hbAge = [Math]::Round(($now - $item.LastWriteTime).TotalSeconds, 2)
            $hbObj = Get-Content $heartbeatPath -Raw | ConvertFrom-Json
            if ($hbObj) {
                $simTick = [int]$hbObj.simTick
                $stageId = [string]$hbObj.stageId
                $paused = [bool]$hbObj.paused
                $frameCount = [int]$hbObj.frameCount
                $hbRawHealth = [string]$hbObj.healthState
                if ($simTick -ne $lastObservedTick) {
                    $lastObservedTick = $simTick
                    $lastTickChangeTime = $now
                }
                if ($frameCount -ne $lastObservedFrame) {
                    $lastObservedFrame = $frameCount
                    $lastFrameChangeTime = $now
                }
            }
        } catch {}
    }

    $tickStallSec = [Math]::Round(($now - $lastTickChangeTime).TotalSeconds, 2)
    $frameStallSec = [Math]::Round(($now - $lastFrameChangeTime).TotalSeconds, 2)

    $finalObj = $null
    if (Test-Path $finalSummaryPath) {
        try { $finalObj = Get-Content $finalSummaryPath -Raw | ConvertFrom-Json } catch {}
    }

    $completed = $false
    $failed = $false
    $timedOut = $false
    if ($finalObj) {
        $fState = [string]$finalObj.finalHealthState
        if ($fState -eq "Completed" -and [bool]$finalObj.allPassed) { $completed = $true }
        elseif ($fState -eq "TimedOut") { $timedOut = $true }
        else { $failed = $true }
    }

    $health = Classify-WatchdogState -ProcessAlive $unityAlive -Completed $completed -Failed $failed -TimedOut $timedOut -Paused $paused -HeartbeatAgeSec $hbAge -TickStallSec $tickStallSec -FrameStallSec $frameStallSec -MaxHbStale $MaxHeartbeatStaleSec -MaxTickStall $MaxTickStallSec

    $tsUtc = $now.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
    "$tsUtc,$([Math]::Round($wallElapsed,2)),$($unityAlive.ToString().ToLowerInvariant()),$unityWsMb,$gpuUtil,$vramUsed,$vramTotal,$gpuTemp,$freeRamMb,$hbAge,$tickStallSec,$simTick,`"$stageId`",$health" | Add-Content -Path $hwCsvPath -Encoding utf8

    $statusPayload = [ordered]@{
        timestampUtc = $tsUtc
        wallElapsedSec = [Math]::Round($wallElapsed, 2)
        unityAlive = $unityAlive
        unityWorkingSetMb = $unityWsMb
        gpuUtilPct = $gpuUtil
        vramUsedMb = $vramUsed
        gpuTempC = $gpuTemp
        freeRamMb = $freeRamMb
        heartbeatAgeSec = $hbAge
        tickStallSec = $tickStallSec
        simTick = $simTick
        stageId = $stageId
        supervisorReportedHealth = $hbRawHealth
        watchdogHealth = $health
    } | ConvertTo-Json
    Set-Content -Path $statusJsonPath -Value $statusPayload -Encoding utf8

    if ($finalObj) {
        $allPassed = [bool]$finalObj.allPassed
        Write-Output "WATCHDOG_DONE status=$health allPassed=$allPassed passed=$($finalObj.passedCount) failed=$($finalObj.failedCount) timedOut=$($finalObj.timedOutCount) ticks=$($finalObj.ticksAdvanced) wall=$([Math]::Round($wallElapsed,1))s maxTemp=${gpuTemp}C"
        if ($allPassed) { exit 0 } else { exit 2 }
    }

    if ($deadUnityStrikes -ge 3 -and $wallElapsed -gt 10.0) {
        Write-Output "WATCHDOG_ABORT_UNRESPONSIVE Unity process absent without final_summary.json (wall=$([Math]::Round($wallElapsed,1))s stage=$stageId tick=$simTick)"
        exit 3
    }

    if ($wallElapsed -gt $MaxWaitSeconds) {
        Write-Output "WATCHDOG_TIMEOUT Exceeded MaxWaitSeconds=$MaxWaitSeconds stage=$stageId tick=$simTick"
        exit 4
    }

    Start-Sleep -Seconds $PollSeconds
}
