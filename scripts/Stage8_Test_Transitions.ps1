$ErrorActionPreference = 'Continue'
$run = New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot "../artifacts/$(Get-Date -Format yyyyMMdd-HHmmss-fff)")
$OutputPath = Join-Path $run.FullName 'STAGE8_ELEVATED_TEST.md'
$ServiceExe = Join-Path (Split-Path -Parent $PSScriptRoot) 'OpenLaptopControl\OpenLaptopControl.Service\bin\Debug\net10.0-windows\OpenLaptopControl.Service.exe'
$LogDir = Join-Path (Split-Path -Parent $PSScriptRoot) 'OpenLaptopControl\OpenLaptopControl.Service\bin\Debug\net10.0-windows\logs'

$sb = [System.Text.StringBuilder]::new()
function Add-Line([string]$line = '') {
    [void]$sb.AppendLine($line)
}

function Add-Section([string]$title, [string[]]$lines) {
    Add-Line "## $title"
    Add-Line ''
    Add-Line '```text'
    if ($null -eq $lines -or $lines.Count -eq 0) {
        Add-Line '(no output)'
    }
    else {
        foreach ($l in $lines) {
            Add-Line $l
        }
    }
    Add-Line '```'
    Add-Line ''
}

function Get-ModeLabel([Nullable[int]]$mode) {
    switch ($mode) {
        1 { return 'Quiet' }
        2 { return 'Balance' }
        3 { return 'Performance' }
        224 { return 'Extreme' }
        255 { return 'Custom' }
        default { return "Unknown ($mode)" }
    }
}

function Send-IpcLine([string]$payload) {
    $pipeClient = $null
    try {
        $pipeClient = [System.IO.Pipes.NamedPipeClientStream]::new(
            '.',
            'OpenLaptopControl.Ipc',
            [System.IO.Pipes.PipeDirection]::InOut,
            [System.IO.Pipes.PipeOptions]::Asynchronous,
            [System.Security.Principal.TokenImpersonationLevel]::Identification)
        $pipeClient.Connect(5000)

        $utf8NoBom = [System.Text.UTF8Encoding]::new($false)
        $writer = [System.IO.StreamWriter]::new($pipeClient, $utf8NoBom, 1024, $true)
        $writer.AutoFlush = $true
        $reader = [System.IO.StreamReader]::new($pipeClient, $utf8NoBom, $false, 8192, $true)

        $writer.WriteLine($payload)
        $resp = $reader.ReadLine()
        $writer.Dispose()
        $reader.Dispose()
        return $resp
    }
    finally {
        if ($null -ne $pipeClient) {
            $pipeClient.Dispose()
        }
    }
}

function Format-TelemetryCompact([string]$tag, $t) {
    if ($null -eq $t) { return "${tag}: Telemetry=null" }
    return "${tag}: rawSmartFanMode=$($t.rawSmartFanMode) | rawThermalMode=$($t.rawThermalMode) | cpuFanRpm=$($t.cpuFanRpm) | gpuFanRpm=$($t.gpuFanRpm) | wmiCpuTemp=$($t.cpu.wmiTempCelsius) | wmiGpuTemp=$($t.gpu.discreteWmiTempCelsius)"
}

function Format-TelemetrySummary($t) {
    if ($null -eq $t) { return @('Telemetry: null') }
    return @(
        "rawSmartFanMode = $($t.rawSmartFanMode)",
        "rawThermalMode = $($t.rawThermalMode)",
        "cpuFanRpm = $($t.cpuFanRpm)",
        "gpuFanRpm = $($t.gpuFanRpm)",
        "wmiCpuTemp = $($t.cpu.wmiTempCelsius)",
        "wmiGpuTemp = $($t.gpu.discreteWmiTempCelsius)"
    )
}

function Sample-TelemetryTimed([System.Collections.Generic.List[string]]$sectionLines) {
    $delays = @(
        @{ SleepSec = 3; Label = 't=+3s' },
        @{ SleepSec = 3; Label = 't=+6s' },
        @{ SleepSec = 4; Label = 't=+10s' }
    )

    foreach ($step in $delays) {
        Start-Sleep -Seconds $step.SleepSec
        try {
            $raw = Send-IpcLine '{"command":"GetAll"}'
            $obj = $raw | ConvertFrom-Json -ErrorAction Stop
            $sectionLines.Add((Format-TelemetryCompact $step.Label $obj.telemetry))
            if ($step.Label -eq 't=+10s') {
                $sectionLines.Add("GetAll_t10s_RawResponse: $raw")
            }
        }
        catch {
            $sectionLines.Add("$($step.Label): ERROR: $($_.Exception.Message)")
        }
    }
}

Add-Line '# Stage 8 Elevated Transition, Cooldown & Timed RPM Test Output (`83JE` / `LOQ 15IRX10`)'
Add-Line ''
Add-Line ("GeneratedUtc: " + [DateTime]::UtcNow.ToString('O'))
Add-Line ''

# 8.1 - Admin status, timestamp, and AC power
$s81 = [System.Collections.Generic.List[string]]::new()
try {
    $principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    $isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    $s81.Add("IsAdmin: $isAdmin")
    $s81.Add("TimestampUtc: $([DateTime]::UtcNow.ToString('O'))")
    $s81.Add("TimestampLocal: $([DateTimeOffset]::Now.ToString('O'))")
    try {
        $batStatus = Get-CimInstance -Namespace 'root\WMI' -ClassName 'BatteryStatus' -ErrorAction Stop | Select-Object -First 1
        $s81.Add("AcPowerOnline (root\WMI BatteryStatus.PowerOnline): $($batStatus.PowerOnline)")
    }
    catch {
        $s81.Add("AcPowerOnline_ERROR: $($_.Exception.Message)")
    }
}
catch {
    $s81.Add("ERROR: $($_.Exception.Message)")
}
Add-Section '8.1 Admin Status, Timestamp, and AC Power' $s81

# Track initial state and log baseline before launching service
[Nullable[int]]$initialMode = $null
[Nullable[bool]]$powerOnline = $null
$svcProc = $null
$logBaselineLines = @{}

try {
    if (Test-Path -LiteralPath $LogDir) {
        Get-ChildItem -LiteralPath $LogDir -Filter 'service-audit-*.log' -ErrorAction SilentlyContinue | ForEach-Object {
            try {
                $logBaselineLines[$_.FullName] = @(Get-Content -LiteralPath $_.FullName -ErrorAction Stop).Count
            }
            catch {
                $logBaselineLines[$_.FullName] = 0
            }
        }
    }
}
catch { }

try {
    if (-not (Test-Path -LiteralPath $ServiceExe)) {
        Add-Section 'Service Startup Error' @("ERROR: OpenLaptopControl.Service.exe not found at $ServiceExe")
    }
    else {
        try {
            $svcProc = Start-Process -FilePath $ServiceExe -WindowStyle Hidden -PassThru -ErrorAction Stop
            Start-Sleep -Seconds 3
        }
        catch {
            Add-Section 'Service Startup Error' @("ERROR: $($_.Exception.Message)")
        }
    }

    # 8.2 - Baseline GetAll
    $s82 = [System.Collections.Generic.List[string]]::new()
    try {
        if ($null -ne $svcProc) {
            $s82.Add("ServicePid: $($svcProc.Id)")
            $rawGetAll1 = Send-IpcLine '{"command":"GetAll"}'
            $s82.Add("RawResponse: $rawGetAll1")
            $obj1 = $rawGetAll1 | ConvertFrom-Json -ErrorAction Stop
            $t1 = $obj1.telemetry
            if ($null -ne $t1) {
                $initialMode = $t1.rawSmartFanMode
                $powerOnline = $t1.battery.powerOnline
                $s82.Add("initialMode (rawSmartFanMode) = $($t1.rawSmartFanMode)")
                $s82.Add("rawThermalMode = $($t1.rawThermalMode)")
                $s82.Add("powerOnline = $($t1.battery.powerOnline)")
                $s82.Add("cpuFanRpm = $($t1.cpuFanRpm)")
                $s82.Add("gpuFanRpm = $($t1.gpuFanRpm)")
                $s82.Add("wmiCpuTemp = $($t1.cpu.wmiTempCelsius)")
                $s82.Add("wmiGpuTemp = $($t1.gpu.discreteWmiTempCelsius)")
                $s82.Add("discretePnpStatus = $($t1.gpu.discretePnpStatus)")
                $s82.Add("discreteConfigManagerErrorCode = $($t1.gpu.discreteConfigManagerErrorCode)")
            }
            else {
                $s82.Add('ERROR: Telemetry object was null in baseline GetAll response.')
            }
        }
        else {
            $s82.Add('SKIPPED: Service process did not start.')
        }
    }
    catch {
        $s82.Add("ERROR: $($_.Exception.Message)")
    }
    Add-Section '8.2 Baseline GetAll' $s82

    # 8.3 - Pre-position to Balance and live cooldown check
    $s83 = [System.Collections.Generic.List[string]]::new()
    try {
        if ($null -ne $svcProc) {
            if ($initialMode -ne 2) {
                $s83.Add("Pre-positioning from initialMode=$initialMode to Balance (2)...")
            }
            else {
                $s83.Add('Already in Balance (2); sending SetSmartFanMode(2) to arm live cooldown window...')
            }

            $preResp = Send-IpcLine '{"command":"SetSmartFanMode","targetMode":2}'
            $s83.Add("PrePositionBalanceRawResponse: $preResp")

            $cooldownResp = Send-IpcLine '{"command":"SetSmartFanMode","targetMode":1}'
            $s83.Add("ImmediateCooldownCheckRawResponse: $cooldownResp")

            try {
                $cooldownObj = $cooldownResp | ConvertFrom-Json -ErrorAction Stop
                $s83.Add("CooldownResultCode = $($cooldownObj.setSmartFanModeResult.resultCode)")
            }
            catch {
                $s83.Add("CooldownParseError: $($_.Exception.Message)")
            }

            $s83.Add('Waiting 3 seconds for cooldown to clear...')
            Start-Sleep -Seconds 3
        }
        else {
            $s83.Add('SKIPPED: Service process did not start.')
        }
    }
    catch {
        $s83.Add("ERROR: $($_.Exception.Message)")
    }
    Add-Section '8.3 Pre-position to Balance and Live Cooldown Check' $s83

    # 8.4 - Transition 2->1: Balance to Quiet, with timed fan RPM sampling
    $s84 = [System.Collections.Generic.List[string]]::new()
    try {
        if ($null -ne $svcProc) {
            $resp21 = Send-IpcLine '{"command":"SetSmartFanMode","targetMode":1}'
            $s84.Add("SetSmartFanModeRawResponse: $resp21")

            $notice21 = "Switched 2->1 (Quiet) $([char]0x2014) note power button LED colour (sampling RPM at 3s, 6s, 10s)..."
            Write-Host $notice21
            $s84.Add($notice21)

            Sample-TelemetryTimed $s84
        }
        else {
            $s84.Add('SKIPPED: Service process did not start.')
        }
    }
    catch {
        $s84.Add("ERROR: $($_.Exception.Message)")
    }
    Add-Section '8.4 Transition 2->1 (Balance to Quiet)' $s84

    # 8.5 - Transition 1->3: Direct Quiet to Performance (BIOS bug check)
    $s85 = [System.Collections.Generic.List[string]]::new()
    $step85ReachedMode3 = $false
    try {
        if ($null -ne $svcProc) {
            $s85.Add("PowerOnlineAtBaseline: $powerOnline")
            $resp13 = Send-IpcLine '{"command":"SetSmartFanMode","targetMode":3}'
            $s85.Add("SetSmartFanModeRawResponse: $resp13")

            try {
                $obj13 = $resp13 | ConvertFrom-Json -ErrorAction Stop
                if ($null -ne $obj13.setSmartFanModeResult -and $obj13.setSmartFanModeResult.observedSmartFanMode -eq 3) {
                    $step85ReachedMode3 = $true
                }
            }
            catch {
                $s85.Add("ResponseParseError: $($_.Exception.Message)")
            }

            if ($powerOnline -eq $true) {
                $notice13 = "Switched 1->3 (Performance) $([char]0x2014) note power button LED colour (sampling RPM at 3s, 6s, 10s)..."
                Write-Host $notice13
                $s85.Add($notice13)

                Sample-TelemetryTimed $s85
            }
            else {
                $s85.Add('On battery (powerOnline != True): expected Rejected_AcRequired; skipping timed sampling.')
            }
        }
        else {
            $s85.Add('SKIPPED: Service process did not start.')
        }
    }
    catch {
        $s85.Add("ERROR: $($_.Exception.Message)")
    }
    Add-Section '8.5 Transition 1->3 (Direct Quiet to Performance)' $s85

    # 8.6 - Transition 3->2: Performance to Balance, with timed fan RPM sampling
    $s86 = [System.Collections.Generic.List[string]]::new()
    try {
        if ($null -eq $svcProc) {
            $s86.Add('SKIPPED: Service process did not start.')
        }
        elseif ($powerOnline -ne $true) {
            $s86.Add("SKIPPED: powerOnline is '$powerOnline' (AC power required for Performance mode in Step 8.5).")
        }
        elseif (-not $step85ReachedMode3) {
            $s86.Add('SKIPPED: Step 8.5 did not succeed / reach Performance mode (3).')
        }
        else {
            $resp32 = Send-IpcLine '{"command":"SetSmartFanMode","targetMode":2}'
            $s86.Add("SetSmartFanModeRawResponse: $resp32")

            $notice32 = "Switched 3->2 (Balance) $([char]0x2014) note power button LED colour (sampling RPM at 3s, 6s, 10s)..."
            Write-Host $notice32
            $s86.Add($notice32)

            Sample-TelemetryTimed $s86
        }
    }
    catch {
        $s86.Add("ERROR: $($_.Exception.Message)")
    }
    Add-Section '8.6 Transition 3->2 (Performance to Balance)' $s86
}
finally {
    # 8.7 - Mandatory finally rollback and audit-log capture
    $s87 = [System.Collections.Generic.List[string]]::new()
    try {
        Start-Sleep -Seconds 3
        if ($null -ne $svcProc -and -not $svcProc.HasExited) {
            if ($initialMode -in @(1, 2, 3)) {
                try {
                    $rollbackLabel = Get-ModeLabel $initialMode
                    $s87.Add("Rolling back to initialMode=$initialMode ($rollbackLabel)")
                    $rbPayload = "{`"command`":`"SetSmartFanMode`",`"targetMode`":$initialMode}"
                    $rbResp = Send-IpcLine $rbPayload
                    $s87.Add("RollbackRawResponse: $rbResp")

                    Start-Sleep -Seconds 3

                    $postRbRaw = Send-IpcLine '{"command":"GetAll"}'
                    $s87.Add("PostRollbackGetAllRawResponse: $postRbRaw")
                    $postRbObj = $postRbRaw | ConvertFrom-Json -ErrorAction Stop
                    foreach ($line in (Format-TelemetrySummary $postRbObj.telemetry)) {
                        $s87.Add($line)
                    }

                    $observedRb = $postRbObj.telemetry.rawSmartFanMode
                    $verified = ($observedRb -eq $initialMode)
                    $s87.Add("RollbackVerified (rawSmartFanMode == initialMode): $verified (observed=$observedRb, initial=$initialMode)")
                }
                catch {
                    $s87.Add("ROLLBACK_ERROR: $($_.Exception.Message)")
                }
            }
            else {
                $s87.Add("Rollback skipped: initialMode '$initialMode' was not in {1, 2, 3}.")
            }
        }
        else {
            $s87.Add('Rollback skipped: Service process was not running.')
        }
    }
    catch {
        $s87.Add("ERROR: $($_.Exception.Message)")
    }

    try {
        $s87.Add('--- Serilog Audit Log Lines ---')
        if (Test-Path -LiteralPath $LogDir) {
            $logFiles = @(Get-ChildItem -LiteralPath $LogDir -Filter 'service-audit-*.log' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime)
            if ($logFiles.Count -eq 0) {
                $s87.Add('(no service-audit-*.log files found)')
            }
            else {
                foreach ($lf in $logFiles) {
                    $startIdx = if ($logBaselineLines.ContainsKey($lf.FullName)) { [int]$logBaselineLines[$lf.FullName] } else { 0 }
                    $allLines = @(Get-Content -LiteralPath $lf.FullName -ErrorAction Stop)
                    if ($allLines.Count -gt $startIdx) {
                        $s87.Add("File: $($lf.Name)")
                        for ($i = $startIdx; $i -lt $allLines.Count; $i++) {
                            $s87.Add($allLines[$i])
                        }
                    }
                }
            }
        }
        else {
            $s87.Add("Log directory not found: $LogDir")
        }
    }
    catch {
        $s87.Add("AUDIT_LOG_ERROR: $($_.Exception.Message)")
    }

    try {
        if ($null -ne $svcProc -and -not $svcProc.HasExited) {
            Stop-Process -Id $svcProc.Id -Force -ErrorAction Stop
            $svcProc.WaitForExit(3000) | Out-Null
            $s87.Add("StoppedServicePid: $($svcProc.Id)")
        }
    }
    catch {
        $s87.Add("STOP_SERVICE_ERROR: $($_.Exception.Message)")
    }

    Add-Section '8.7 Mandatory Rollback and Audit-Log Capture' $s87
}

# 8.8 - Completion marker
Add-Line 'Stage 8 elevated test complete.'

[System.IO.File]::WriteAllText($OutputPath, $sb.ToString(), [System.Text.UTF8Encoding]::new($false))
Write-Output "Saved: $OutputPath"
Write-Output 'Stage 8 elevated test complete.'
