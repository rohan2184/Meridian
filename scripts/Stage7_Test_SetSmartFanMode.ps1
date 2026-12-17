$ErrorActionPreference = 'Continue'
$run = New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot "../artifacts/$(Get-Date -Format yyyyMMdd-HHmmss-fff)")
$OutputPath = Join-Path $run.FullName 'STAGE7_ELEVATED_TEST.md'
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

Add-Line '# Stage 7 Elevated SetSmartFanMode Test Output (`83JE` / `LOQ 15IRX10`)'
Add-Line ''
Add-Line ("GeneratedUtc: " + [DateTime]::UtcNow.ToString('O'))
Add-Line ''

# 3.1 - Admin status and timestamp
$s31 = [System.Collections.Generic.List[string]]::new()
try {
    $principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    $isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    $s31.Add("IsAdmin: $isAdmin")
    $s31.Add("TimestampUtc: $([DateTime]::UtcNow.ToString('O'))")
    $s31.Add("TimestampLocal: $([DateTimeOffset]::Now.ToString('O'))")
}
catch {
    $s31.Add("ERROR: $($_.Exception.Message)")
}
Add-Section '3.1 Admin Status and Timestamp' $s31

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

    # 3.2 - Baseline GetAll
    $s32 = [System.Collections.Generic.List[string]]::new()
    try {
        if ($null -ne $svcProc) {
            $s32.Add("ServicePid: $($svcProc.Id)")
            $rawGetAll1 = Send-IpcLine '{"command":"GetAll"}'
            $s32.Add("RawResponse: $rawGetAll1")
            $obj1 = $rawGetAll1 | ConvertFrom-Json -ErrorAction Stop
            $t1 = $obj1.telemetry
            if ($null -ne $t1) {
                $initialMode = $t1.rawSmartFanMode
                $powerOnline = $t1.battery.powerOnline
                $s32.Add("initialMode (rawSmartFanMode) = $($t1.rawSmartFanMode)")
                $s32.Add("rawThermalMode = $($t1.rawThermalMode)")
                $s32.Add("powerOnline = $($t1.battery.powerOnline)")
                $s32.Add("cpuFanRpm = $($t1.cpuFanRpm)")
                $s32.Add("gpuFanRpm = $($t1.gpuFanRpm)")
                $s32.Add("fanFullSpeedEnabled = $($t1.fanFullSpeedEnabled)")
                $rawModesHex = if ($null -ne $t1.rawSupportedPowerModes) { ('0x{0:X8}' -f [uint32]$t1.rawSupportedPowerModes) } else { 'null' }
                $s32.Add("rawSupportedPowerModes = $($t1.rawSupportedPowerModes) ($rawModesHex)")
                $s32.Add("discretePnpStatus = $($t1.gpu.discretePnpStatus)")
                $s32.Add("discreteConfigManagerErrorCode = $($t1.gpu.discreteConfigManagerErrorCode)")
                $s32.Add("wmiCpuTemp = $($t1.cpu.wmiTempCelsius)")
                $s32.Add("wmiGpuTemp = $($t1.gpu.discreteWmiTempCelsius)")
            }
            else {
                $s32.Add('ERROR: Telemetry object was null in baseline GetAll response.')
            }
        }
        else {
            $s32.Add('SKIPPED: Service process did not start.')
        }
    }
    catch {
        $s32.Add("ERROR: $($_.Exception.Message)")
    }
    Add-Section '3.2 Baseline GetAll' $s32

    # 3.3 - Guardrail rejection tests (before any hardware write)
    $s33 = [System.Collections.Generic.List[string]]::new()
    try {
        if ($null -ne $svcProc) {
            $tests = @(
                @{ Name = 'Test 1 - Extreme target rejection (224)'; Payload = '{"command":"SetSmartFanMode","targetMode":224}' },
                @{ Name = 'Test 2 - Custom target rejection (255)'; Payload = '{"command":"SetSmartFanMode","targetMode":255}' },
                @{ Name = 'Test 3 - Forbidden command rejection (SetFeatureValue)'; Payload = '{"command":"SetFeatureValue"}' }
            )
            foreach ($test in $tests) {
                $s33.Add("--- $($test.Name) ---")
                try {
                    $resp = Send-IpcLine $test.Payload
                    $s33.Add($resp)
                }
                catch {
                    $s33.Add("ERROR: $($_.Exception.Message)")
                }
            }
        }
        else {
            $s33.Add('SKIPPED: Service process did not start.')
        }
    }
    catch {
        $s33.Add("ERROR: $($_.Exception.Message)")
    }
    Add-Section '3.3 Guardrail Rejection Tests' $s33

    # 3.4 - Controlled Write Test 1 (Balance = 2, or Quiet = 1 if already Balance)
    $s34 = [System.Collections.Generic.List[string]]::new()
    try {
        if ($null -ne $svcProc) {
            $target1 = if ($initialMode -eq 2) { 1 } else { 2 }
            $target1Label = Get-ModeLabel $target1
            $s34.Add("TargetMode: $target1 ($target1Label)")

            $payload1 = "{`"command`":`"SetSmartFanMode`",`"targetMode`":$target1}"
            $writeResp1 = Send-IpcLine $payload1
            $s34.Add("SetSmartFanModeRawResponse: $writeResp1")

            $notice1 = "Switched to $target1Label - observe power button LED colour now (waiting 4 s)..."
            Write-Host $notice1
            $s34.Add($notice1)
            Start-Sleep -Seconds 4

            $getAllAfter1 = Send-IpcLine '{"command":"GetAll"}'
            $s34.Add("PostSwitchGetAllRawResponse: $getAllAfter1")
            $objAfter1 = $getAllAfter1 | ConvertFrom-Json -ErrorAction Stop
            foreach ($line in (Format-TelemetrySummary $objAfter1.telemetry)) {
                $s34.Add($line)
            }
        }
        else {
            $s34.Add('SKIPPED: Service process did not start.')
        }
    }
    catch {
        $s34.Add("ERROR: $($_.Exception.Message)")
    }
    Add-Section '3.4 Controlled Write Test 1' $s34

    # 3.5 - Controlled Write Test 2 (Performance = 3)
    $s35 = [System.Collections.Generic.List[string]]::new()
    try {
        if ($null -ne $svcProc) {
            $s35.Add("PowerOnlineAtBaseline: $powerOnline")
            $writeResp2 = Send-IpcLine '{"command":"SetSmartFanMode","targetMode":3}'
            $s35.Add("SetSmartFanModeRawResponse: $writeResp2")

            if ($powerOnline -eq $true) {
                $notice2 = "Switched to Performance - observe power button LED colour now (waiting 4 s)..."
                Write-Host $notice2
                $s35.Add($notice2)
                Start-Sleep -Seconds 4

                $getAllAfter2 = Send-IpcLine '{"command":"GetAll"}'
                $s35.Add("PostSwitchGetAllRawResponse: $getAllAfter2")
                $objAfter2 = $getAllAfter2 | ConvertFrom-Json -ErrorAction Stop
                foreach ($line in (Format-TelemetrySummary $objAfter2.telemetry)) {
                    $s35.Add($line)
                }
            }
            else {
                $s35.Add('On battery (PowerOnline != True): expected Rejected_AcRequired; skipping LED wait.')
            }
        }
        else {
            $s35.Add('SKIPPED: Service process did not start.')
        }
    }
    catch {
        $s35.Add("ERROR: $($_.Exception.Message)")
    }
    Add-Section '3.5 Controlled Write Test 2' $s35
}
finally {
    # 3.6 - Mandatory rollback and audit-log capture
    $s36 = [System.Collections.Generic.List[string]]::new()
    try {
        if ($null -ne $svcProc -and -not $svcProc.HasExited) {
            if ($initialMode -in @(1, 2, 3)) {
                try {
                    $rollbackLabel = Get-ModeLabel $initialMode
                    $s36.Add("Rolling back to initialMode=$initialMode ($rollbackLabel)")
                    $rbPayload = "{`"command`":`"SetSmartFanMode`",`"targetMode`":$initialMode}"
                    $rbResp = Send-IpcLine $rbPayload
                    $s36.Add("RollbackRawResponse: $rbResp")

                    Start-Sleep -Seconds 3

                    $postRbRaw = Send-IpcLine '{"command":"GetAll"}'
                    $s36.Add("PostRollbackGetAllRawResponse: $postRbRaw")
                    $postRbObj = $postRbRaw | ConvertFrom-Json -ErrorAction Stop
                    foreach ($line in (Format-TelemetrySummary $postRbObj.telemetry)) {
                        $s36.Add($line)
                    }

                    $observedRb = $postRbObj.telemetry.rawSmartFanMode
                    $verified = ($observedRb -eq $initialMode)
                    $s36.Add("RollbackVerified (rawSmartFanMode == initialMode): $verified (observed=$observedRb, initial=$initialMode)")
                }
                catch {
                    $s36.Add("ROLLBACK_ERROR: $($_.Exception.Message)")
                }
            }
            else {
                $s36.Add("Rollback skipped: initialMode '$initialMode' was not in {1, 2, 3}.")
            }
        }
        else {
            $s36.Add('Rollback skipped: Service process was not running.')
        }
    }
    catch {
        $s36.Add("ERROR: $($_.Exception.Message)")
    }

    try {
        $s36.Add('--- Serilog Audit Log Lines ---')
        if (Test-Path -LiteralPath $LogDir) {
            $logFiles = @(Get-ChildItem -LiteralPath $LogDir -Filter 'service-audit-*.log' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime)
            if ($logFiles.Count -eq 0) {
                $s36.Add('(no service-audit-*.log files found)')
            }
            else {
                foreach ($lf in $logFiles) {
                    $startIdx = if ($logBaselineLines.ContainsKey($lf.FullName)) { [int]$logBaselineLines[$lf.FullName] } else { 0 }
                    $allLines = @(Get-Content -LiteralPath $lf.FullName -ErrorAction Stop)
                    if ($allLines.Count -gt $startIdx) {
                        $s36.Add("File: $($lf.Name)")
                        for ($i = $startIdx; $i -lt $allLines.Count; $i++) {
                            $s36.Add($allLines[$i])
                        }
                    }
                }
            }
        }
        else {
            $s36.Add("Log directory not found: $LogDir")
        }
    }
    catch {
        $s36.Add("AUDIT_LOG_ERROR: $($_.Exception.Message)")
    }

    try {
        if ($null -ne $svcProc -and -not $svcProc.HasExited) {
            Stop-Process -Id $svcProc.Id -Force -ErrorAction Stop
            $svcProc.WaitForExit(3000) | Out-Null
            $s36.Add("StoppedServicePid: $($svcProc.Id)")
        }
    }
    catch {
        $s36.Add("STOP_SERVICE_ERROR: $($_.Exception.Message)")
    }

    Add-Section '3.6 Mandatory Rollback and Audit-Log Capture' $s36
}

# 3.7 - Completion marker
Add-Line 'Stage 7 elevated test complete.'

[System.IO.File]::WriteAllText($OutputPath, $sb.ToString(), [System.Text.UTF8Encoding]::new($false))
Write-Output "Saved: $OutputPath"
Write-Output 'Stage 7 elevated test complete.'
