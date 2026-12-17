$ErrorActionPreference = 'Continue'
$run = New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot "../artifacts/$(Get-Date -Format yyyyMMdd-HHmmss-fff)")
$OutputPath = Join-Path $run.FullName 'STAGE9_ELEVATED_TEST.md'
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

function Format-HexUint([object]$val) {
    if ($null -eq $val) { return 'null' }
    $u = [uint32]$val
    return ("{0} (0x{0:X8})" -f $u)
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

Add-Line '# Stage 9 Elevated WMI Events & Conservation Mode Test Output (`83JE` / `LOQ 15IRX10`)'
Add-Line ''
Add-Line ("GeneratedUtc: " + [DateTime]::UtcNow.ToString('O'))
Add-Line ''

# 9.1 - Admin status, timestamps, AC state, and existing service check
$s91 = [System.Collections.Generic.List[string]]::new()
$isAdmin = $false
$existingService = @()
$canProceed = $false

try {
    $principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    $isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    $s91.Add("IsAdmin: $isAdmin")
    $s91.Add("TimestampUtc: $([DateTime]::UtcNow.ToString('O'))")
    $s91.Add("TimestampLocal: $([DateTimeOffset]::Now.ToString('O'))")

    try {
        $batStatus = Get-CimInstance -Namespace 'root\WMI' -ClassName 'BatteryStatus' -ErrorAction Stop | Select-Object -First 1
        $s91.Add("AcPowerOnline (root\WMI BatteryStatus.PowerOnline): $($batStatus.PowerOnline)")
    }
    catch {
        $s91.Add("AcPowerOnline_ERROR: $($_.Exception.Message)")
    }

    $existingService = @(Get-Process -Name 'OpenLaptopControl.Service' -ErrorAction SilentlyContinue)
    $s91.Add("ExistingServiceProcesses: $($existingService.Count)")
    if (-not $isAdmin) {
        $s91.Add('STOPPED: Shell is not elevated (IsAdmin=False). Run from an Administrator PowerShell.')
    }
    elseif ($existingService.Count -gt 0) {
        $pids = ($existingService | ForEach-Object { $_.Id }) -join ', '
        $s91.Add("STOPPED: OpenLaptopControl.Service is already running (PIDs: $pids). Close it before running this test.")
    }
    elseif (-not (Test-Path -LiteralPath $ServiceExe)) {
        $s91.Add("STOPPED: Service executable not found at $ServiceExe")
    }
    else {
        $canProceed = $true
    }
}
catch {
    $s91.Add("ERROR: $($_.Exception.Message)")
}
Add-Section '9.1 Admin Status, Timestamp, AC State, and Pre-Check' $s91

[Nullable[int]]$initialMode = $null
$initialConservation = $null
$initialRawUint = $null
$energyDrvError = $null
$conservationWriteSent = $false
$svcProc = $null
$logBaselineLines = @{}

if ($canProceed) {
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
}

try {
    if ($canProceed) {
        try {
            $svcProc = Start-Process -FilePath $ServiceExe -WindowStyle Hidden -PassThru -ErrorAction Stop
            Start-Sleep -Seconds 3
        }
        catch {
            Add-Section 'Service Startup Error' @("ERROR: $($_.Exception.Message)")
        }

        # 9.2 - Start service and baseline GetAll
        $s92 = [System.Collections.Generic.List[string]]::new()
        try {
            if ($null -ne $svcProc -and -not $svcProc.HasExited) {
                $s92.Add("ServicePid: $($svcProc.Id)")
                $rawGetAll1 = Send-IpcLine '{"command":"GetAll"}'
                $s92.Add("RawResponse: $rawGetAll1")
                $obj1 = $rawGetAll1 | ConvertFrom-Json -ErrorAction Stop
                $t1 = $obj1.telemetry
                if ($null -ne $t1) {
                    $initialMode = $t1.rawSmartFanMode
                    $initialConservation = $t1.battery.conservationModeEnabled
                    $initialRawUint = $t1.battery.energyDrvRawUint
                    $energyDrvError = $t1.battery.energyDrvError
                    $eventStatusJson = $t1.wmiEventStatus | ConvertTo-Json -Depth 6 -Compress

                    $s92.Add("initialMode (rawSmartFanMode) = $initialMode")
                    $s92.Add("rawThermalMode = $($t1.rawThermalMode)")
                    $s92.Add("rawPowerChargeMode = $($t1.rawPowerChargeMode)")
                    $s92.Add("initialConservation = $initialConservation")
                    $s92.Add("initialRawUint = $(Format-HexUint $initialRawUint)")
                    $s92.Add("energyDrvChargeState = $($t1.battery.energyDrvChargeState)")
                    $s92.Add("energyDrvError = $energyDrvError")
                    $s92.Add("wmiEventStatus = $eventStatusJson")
                }
                else {
                    $s92.Add('ERROR: Telemetry object was null in baseline GetAll response.')
                }
            }
            else {
                $s92.Add('SKIPPED: Service process did not start.')
            }
        }
        catch {
            $s92.Add("ERROR: $($_.Exception.Message)")
        }
        Add-Section '9.2 Baseline GetAll' $s92

        # 9.3 - Guardrail rejection checks
        $s93 = [System.Collections.Generic.List[string]]::new()
        try {
            if ($null -ne $svcProc -and -not $svcProc.HasExited) {
                $respMissingArg = Send-IpcLine '{"command":"SetConservationMode"}'
                $s93.Add("SetConservationMode_NoArg_RawResponse: $respMissingArg")

                $respUnknown = Send-IpcLine '{"command":"SetFeatureValue"}'
                $s93.Add("SetFeatureValue_RawResponse: $respUnknown")
            }
            else {
                $s93.Add('SKIPPED: Service process is not running.')
            }
        }
        catch {
            $s93.Add("ERROR: $($_.Exception.Message)")
        }
        Add-Section '9.3 IPC Guardrail Rejections' $s93

        # 9.4 - Mode switch test and WMI event status check
        $s94 = [System.Collections.Generic.List[string]]::new()
        try {
            if ($null -eq $svcProc -or $svcProc.HasExited) {
                $s94.Add('SKIPPED: Service process is not running.')
            }
            elseif ($initialMode -notin @(1, 2, 3)) {
                $s94.Add("SKIPPED: initialMode '$initialMode' is not in {1, 2, 3}.")
            }
            else {
                $tempMode = if ($initialMode -eq 2) { 1 } else { 2 }
                $s94.Add("Switching initialMode=$initialMode -> tempMode=$tempMode...")
                $respTemp = Send-IpcLine "{`"command`":`"SetSmartFanMode`",`"targetMode`":$tempMode}"
                $s94.Add("SwitchToTempRawResponse: $respTemp")

                Start-Sleep -Seconds 3

                $s94.Add("Switching back tempMode=$tempMode -> initialMode=$initialMode...")
                $respBack = Send-IpcLine "{`"command`":`"SetSmartFanMode`",`"targetMode`":$initialMode}"
                $s94.Add("SwitchBackRawResponse: $respBack")

                Start-Sleep -Seconds 3

                $rawAfterEvents = Send-IpcLine '{"command":"GetAll"}'
                $objAfterEvents = $rawAfterEvents | ConvertFrom-Json -ErrorAction Stop
                $evJson = $objAfterEvents.telemetry.wmiEventStatus | ConvertTo-Json -Depth 6 -Compress
                $s94.Add("PostSwitch_rawSmartFanMode = $($objAfterEvents.telemetry.rawSmartFanMode)")
                $s94.Add("PostSwitch_rawThermalMode = $($objAfterEvents.telemetry.rawThermalMode)")
                $s94.Add("PostSwitch_wmiEventStatus = $evJson")
            }
        }
        catch {
            $s94.Add("ERROR: $($_.Exception.Message)")
        }
        Add-Section '9.4 SmartFan Mode Switch & WMI Event Status' $s94

        # 9.5 - Controlled Battery Conservation toggle, cooldown, and 31 s cache-expiry read-back
        $s95 = [System.Collections.Generic.List[string]]::new()
        try {
            $isBool = ($null -ne $initialConservation) -and ($initialConservation -is [bool])
            $noErr = [string]::IsNullOrWhiteSpace([string]$energyDrvError)
            $rawNotZero = ($null -ne $initialRawUint) -and (([uint32]$initialRawUint) -ne 0)
            $rapidClear = ($null -ne $initialRawUint) -and ((([uint32]$initialRawUint) -band 0x04) -eq 0)

            if ($null -eq $svcProc -or $svcProc.HasExited) {
                $s95.Add('SKIPPED: Service process is not running.')
            }
            elseif (-not ($isBool -and $noErr -and $rawNotZero -and $rapidClear)) {
                $s95.Add("SKIPPED: Pre-conditions not met (isBool=$isBool, initialConservation=$initialConservation, energyDrvError='$energyDrvError', initialRawUint=$(Format-HexUint $initialRawUint), rapidChargeBitClear=$rapidClear).")
            }
            else {
                $targetConservation = -not ([bool]$initialConservation)
                $targetJson = if ($targetConservation) { 'true' } else { 'false' }
                $initialJson = if ([bool]$initialConservation) { 'true' } else { 'false' }

                $s95.Add("initialConservation=$initialJson -> targetConservation=$targetJson")
                $conservationWriteSent = $true
                $respToggle = Send-IpcLine "{`"command`":`"SetConservationMode`",`"enableConservation`":$targetJson}"
                $s95.Add("SetConservationTargetRawResponse: $respToggle")

                $respCooldown = Send-IpcLine "{`"command`":`"SetConservationMode`",`"enableConservation`":$initialJson}"
                $s95.Add("ImmediateCooldownCheckRawResponse: $respCooldown")
                try {
                    $cdObj = $respCooldown | ConvertFrom-Json -ErrorAction Stop
                    $s95.Add("CooldownResultCode = $($cdObj.setConservationModeResult.resultCode)")
                }
                catch {
                    $s95.Add("CooldownParseError: $($_.Exception.Message)")
                }

                $s95.Add('Waiting 31 seconds for EnergyDrv 30 s read cache to expire...')
                Start-Sleep -Seconds 31

                $rawPost31 = Send-IpcLine '{"command":"GetAll"}'
                $objPost31 = $rawPost31 | ConvertFrom-Json -ErrorAction Stop
                $tPost31 = $objPost31.telemetry
                $s95.Add("Post31s_GetAll_RawResponse: $rawPost31")
                if ($null -ne $tPost31) {
                    $s95.Add("Post31s_conservationModeEnabled = $($tPost31.battery.conservationModeEnabled)")
                    $s95.Add("Post31s_energyDrvChargeState = $($tPost31.battery.energyDrvChargeState)")
                    $s95.Add("Post31s_energyDrvRawUint = $(Format-HexUint $tPost31.battery.energyDrvRawUint)")
                    $s95.Add("Post31s_GetPowerChargeMode (rawPowerChargeMode) = $($tPost31.rawPowerChargeMode)")
                    $s95.Add("Post31s_wmiEventStatus = $($tPost31.wmiEventStatus | ConvertTo-Json -Depth 6 -Compress)")
                }
            }
        }
        catch {
            $s95.Add("ERROR: $($_.Exception.Message)")
        }
        Add-Section '9.5 Conservation Toggle, Cooldown & 31 s Read-Back' $s95
    }
    else {
        Add-Section '9.2-9.5 Execution Skipped' @('SKIPPED: Pre-checks in Section 9.1 did not pass.')
    }
}
finally {
    # 9.6 - Mandatory finally rollback, mode verification, and audit/event log capture
    $s96 = [System.Collections.Generic.List[string]]::new()
    if ($canProceed) {
        try {
            if ($conservationWriteSent) {
                $initialLabel = if ([bool]$initialConservation) { 'ON' } else { 'OFF' }
                $initialJson = if ([bool]$initialConservation) { 'true' } else { 'false' }
                $rollbackVerified = $false
                $observedRollbackRaw = $null

                try {
                    Start-Sleep -Seconds 3

                    if ($null -eq $svcProc -or $svcProc.HasExited) {
                        $s96.Add('Service had stopped; starting OpenLaptopControl.Service once for Conservation rollback...')
                        $svcProc = Start-Process -FilePath $ServiceExe -WindowStyle Hidden -PassThru -ErrorAction Stop
                        Start-Sleep -Seconds 3
                    }

                    $s96.Add("Rolling back Conservation Mode to initialConservation=$initialJson ($initialLabel)...")
                    $rbResp = Send-IpcLine "{`"command`":`"SetConservationMode`",`"enableConservation`":$initialJson}"
                    $s96.Add("ConservationRollbackRawResponse: $rbResp")

                    Start-Sleep -Seconds 31

                    $postRbRaw = Send-IpcLine '{"command":"GetAll"}'
                    $s96.Add("PostRollbackGetAllRawResponse: $postRbRaw")
                    $postRbObj = $postRbRaw | ConvertFrom-Json -ErrorAction Stop
                    if ($null -ne $postRbObj.telemetry -and $null -ne $postRbObj.telemetry.battery) {
                        $obsCons = $postRbObj.telemetry.battery.conservationModeEnabled
                        $observedRollbackRaw = $postRbObj.telemetry.battery.energyDrvRawUint
                        $rollbackVerified = ($obsCons -eq [bool]$initialConservation)
                        $s96.Add("initialRawUint = $(Format-HexUint $initialRawUint)")
                        $s96.Add("observedRawUint = $(Format-HexUint $observedRollbackRaw)")
                        $s96.Add("ConservationRollbackVerified: $rollbackVerified (observed=$obsCons, initial=$initialConservation)")
                    }
                }
                catch {
                    $s96.Add("CONSERVATION_ROLLBACK_ERROR: $($_.Exception.Message)")
                }

                if (-not $rollbackVerified) {
                    $warnText = "Open Lenovo Vantage and set Conservation Mode to $initialLabel."
                    $s96.Add('=====================================================================')
                    $s96.Add("WARNING: $warnText")
                    $s96.Add('=====================================================================')
                    Write-Host '=====================================================================' -ForegroundColor Red
                    Write-Host "WARNING: $warnText" -ForegroundColor Red
                    Write-Host '=====================================================================' -ForegroundColor Red
                }
            }
            else {
                $s96.Add('Conservation rollback not required (no Conservation write was sent in 9.5).')
            }

            if ($initialMode -in @(1, 2, 3)) {
                try {
                    if ($null -eq $svcProc -or $svcProc.HasExited) {
                        $svcProc = Start-Process -FilePath $ServiceExe -WindowStyle Hidden -PassThru -ErrorAction Stop
                        Start-Sleep -Seconds 3
                    }

                    $modeCheckRaw = Send-IpcLine '{"command":"GetAll"}'
                    $modeCheckObj = $modeCheckRaw | ConvertFrom-Json -ErrorAction Stop
                    $currentMode = $modeCheckObj.telemetry.rawSmartFanMode
                    $s96.Add("ModeCheckBeforeExit: current=$currentMode, initialMode=$initialMode")
                    if ($currentMode -ne $initialMode) {
                        Start-Sleep -Seconds 3
                        $restoreResp = Send-IpcLine "{`"command`":`"SetSmartFanMode`",`"targetMode`":$initialMode}"
                        $s96.Add("ModeRestoreRawResponse: $restoreResp")
                        Start-Sleep -Seconds 1
                        $verifyRaw = Send-IpcLine '{"command":"GetAll"}'
                        $verifyObj = $verifyRaw | ConvertFrom-Json -ErrorAction Stop
                        $s96.Add("ModeRestoreVerified: observed=$($verifyObj.telemetry.rawSmartFanMode), initial=$initialMode")
                    }
                }
                catch {
                    $s96.Add("MODE_VERIFY_ERROR: $($_.Exception.Message)")
                }
            }
        }
        catch {
            $s96.Add("ROLLBACK_OUTER_ERROR: $($_.Exception.Message)")
        }

        try {
            $s96.Add('--- Serilog Audit & WMI Event Log Lines ---')
            if (Test-Path -LiteralPath $LogDir) {
                $logFiles = @(Get-ChildItem -LiteralPath $LogDir -Filter 'service-audit-*.log' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime)
                if ($logFiles.Count -eq 0) {
                    $s96.Add('(no service-audit-*.log files found)')
                }
                else {
                    foreach ($lf in $logFiles) {
                        $startIdx = if ($logBaselineLines.ContainsKey($lf.FullName)) { [int]$logBaselineLines[$lf.FullName] } else { 0 }
                        $allLines = @(Get-Content -LiteralPath $lf.FullName -ErrorAction Stop)
                        if ($allLines.Count -gt $startIdx) {
                            $s96.Add("File: $($lf.Name)")
                            for ($i = $startIdx; $i -lt $allLines.Count; $i++) {
                                $s96.Add($allLines[$i])
                            }
                        }
                    }
                }
            }
            else {
                $s96.Add("Log directory not found: $LogDir")
            }
        }
        catch {
            $s96.Add("AUDIT_LOG_ERROR: $($_.Exception.Message)")
        }

        try {
            if ($null -ne $svcProc -and -not $svcProc.HasExited) {
                Stop-Process -Id $svcProc.Id -Force -ErrorAction Stop
                $svcProc.WaitForExit(3000) | Out-Null
                $s96.Add("StoppedServicePid: $($svcProc.Id)")
            }
        }
        catch {
            $s96.Add("STOP_SERVICE_ERROR: $($_.Exception.Message)")
        }
    }
    else {
        $s96.Add('Skipped rollback and log capture because Section 9.1 halted before starting a service.')
    }

    Add-Section '9.6 Mandatory Rollback, Mode Verification & Log Capture' $s96
}

Add-Line 'Stage 9 elevated test complete.'

[System.IO.File]::WriteAllText($OutputPath, $sb.ToString(), [System.Text.UTF8Encoding]::new($false))
Write-Output "Saved: $OutputPath"
Write-Output 'Stage 9 elevated test complete.'
