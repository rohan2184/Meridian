$ErrorActionPreference = 'Continue'
$run = New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot "../artifacts/$(Get-Date -Format yyyyMMdd-HHmmss-fff)")
$OutputPath = Join-Path $run.FullName 'STAGE6_ELEVATED_ALL.md'
$ServiceExe = Join-Path (Split-Path -Parent $PSScriptRoot) 'OpenLaptopControl\OpenLaptopControl.Service\bin\Debug\net10.0-windows\OpenLaptopControl.Service.exe'

function Invoke-ReadOnly($obj, [string]$method, [hashtable]$MethodArgs = @{}) {
    if ($method -notmatch '^(Get|IsSupport)') { throw "BLOCKED: only Get*/IsSupport* methods allowed: $method" }
    if ($MethodArgs.Count -gt 0) {
        Invoke-CimMethod -InputObject $obj -MethodName $method -Arguments $MethodArgs -ErrorAction Stop
    } else {
        Invoke-CimMethod -InputObject $obj -MethodName $method -ErrorAction Stop
    }
}

$sb = [System.Text.StringBuilder]::new()
function Add-Line([string]$line = '') {
    [void]$sb.AppendLine($line)
}
function Add-Section([string]$title, [scriptblock]$action) {
    Add-Line "## $title"
    Add-Line ''
    Add-Line '```text'
    try {
        $result = & $action 2>&1 | Out-String -Width 240
        if ([string]::IsNullOrWhiteSpace($result)) {
            Add-Line '(no output)'
        } else {
            Add-Line $result.TrimEnd("`r", "`n")
        }
    } catch {
        Add-Line ("ERROR: " + $_.Exception.Message)
    }
    Add-Line '```'
    Add-Line ''
}

Add-Line '# Stage 6 Elevated Discovery Output (`83JE` / `LOQ 15IRX10`)'
Add-Line ''
Add-Line ("GeneratedUtc: " + [DateTime]::UtcNow.ToString('O'))
Add-Line ''

# 1. IsAdmin and timestamp
Add-Section '1. IsAdmin and Timestamp' {
    $principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    $isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    "IsAdmin: $isAdmin"
    "TimestampUtc: $([DateTime]::UtcNow.ToString('O'))"
    "TimestampLocal: $([DateTimeOffset]::Now.ToString('O'))"
}

# 2. LENOVO_OTHER_METHOD.GetFeatureValue (allowlist only, no retries)
Add-Section '2. LENOVO_OTHER_METHOD.GetFeatureValue (Allowlisted IDs)' {
    $otherInstances = @(Get-CimInstance -Namespace 'root\WMI' -ClassName 'LENOVO_OTHER_METHOD' -ErrorAction Stop)
    "LENOVO_OTHER_METHOD instance count: $($otherInstances.Count)"

    if ($otherInstances.Count -gt 0) {
        $otherObj = $otherInstances[0]
        "InstanceName: $($otherObj.InstanceName)"

        $singleIds = @(
            [uint32]0x00070000,
            [uint32]0x04020000,
            [uint32]0x05010000,
            [uint32]0x05040000
        )

        foreach ($id in $singleIds) {
            $hexId = '0x{0:X8}' -f $id
            try {
                $res = Invoke-ReadOnly $otherObj 'GetFeatureValue' @{ IDs = [uint32]$id }
                if ($null -ne $res.value) {
                    $v = [uint32]$res.value
                    "ID=$hexId | ValueDec=$v | ValueHex=0x$($v.ToString('X8'))"
                } else {
                    "ID=$hexId | RawResult=$($res | Out-String -Width 200)"
                }
            } catch {
                "ID=$hexId | ERROR: $($_.Exception.Message)"
            }
        }

        $fanIds = @(
            [uint32]0x04030001,
            [uint32]0x04030002
        )

        for ($sample = 1; $sample -le 3; $sample++) {
            "--- Fan speed sample $sample of 3 ($([DateTime]::UtcNow.ToString('O'))) ---"
            foreach ($id in $fanIds) {
                $hexId = '0x{0:X8}' -f $id
                try {
                    $res = Invoke-ReadOnly $otherObj 'GetFeatureValue' @{ IDs = [uint32]$id }
                    if ($null -ne $res.value) {
                        $v = [uint32]$res.value
                        "ID=$hexId | Sample=$sample | ValueDec=$v | ValueHex=0x$($v.ToString('X8'))"
                    } else {
                        "ID=$hexId | Sample=$sample | RawResult=$($res | Out-String -Width 200)"
                    }
                } catch {
                    "ID=$hexId | Sample=$sample | ERROR: $($_.Exception.Message)"
                }
            }
            if ($sample -lt 3) {
                Start-Sleep -Seconds 3
            }
        }
    }
}

# 3. GAMEZONE_DATA getters
Add-Section '3. LENOVO_GAMEZONE_DATA Getters' {
    $gzInstances = @(Get-CimInstance -Namespace 'root\WMI' -ClassName 'LENOVO_GAMEZONE_DATA' -ErrorAction Stop)
    "LENOVO_GAMEZONE_DATA instance count: $($gzInstances.Count)"

    if ($gzInstances.Count -gt 0) {
        $gzObj = $gzInstances[0]
        $methods = @(
            'GetSmartFanMode',
            'GetThermalMode',
            'GetSmartFanSetting',
            'GetPowerChargeMode',
            'GetIGPUModeStatus',
            'GetCPUTemp',
            'GetGPUTemp'
        )
        foreach ($m in $methods) {
            try {
                $res = Invoke-ReadOnly $gzObj $m
                if ($null -ne $res.Data) {
                    "$m = $($res.Data)"
                } else {
                    "$m = $($res | Out-String -Width 200)"
                }
            } catch {
                "$m = ERROR: $($_.Exception.Message)"
            }
        }
    }
}

# 4. Q9 evidence
Add-Section '4. Q9 Evidence (NVIDIA Driver, Display PnP, Active Power Scheme)' {
    Write-Output '=== nvidia-smi -L ==='
    try {
        & nvidia-smi -L
    } catch {
        "ERROR: $($_.Exception.Message)"
    }

    Write-Output '=== Get-PnpDevice -Class Display ==='
    try {
        Get-PnpDevice -Class Display -ErrorAction Stop |
            Format-List FriendlyName, Status, Problem, InstanceId | Out-String -Width 240
    } catch {
        "ERROR: $($_.Exception.Message)"
    }

    Write-Output '=== Win32_PnPSignedDriver (NVIDIA) ==='
    try {
        Get-CimInstance -ClassName 'Win32_PnPSignedDriver' -ErrorAction Stop |
            Where-Object { $_.DeviceName -like '*NVIDIA*' -or $_.Manufacturer -like '*NVIDIA*' } |
            Select-Object DeviceName, DriverVersion, DriverDate |
            Format-Table -AutoSize | Out-String -Width 240
    } catch {
        "ERROR: $($_.Exception.Message)"
    }

    Write-Output '=== powercfg /getactivescheme ==='
    try {
        & powercfg /getactivescheme
    } catch {
        "ERROR: $($_.Exception.Message)"
    }
}

# 5. Q6 evidence (read-only)
Add-Section '5. Q6 Evidence (HVCI Registry, Kernel Drivers, CodeIntegrity Events)' {
    Write-Output '=== HVCI Registry Enabled ==='
    $hvciPath = 'HKLM:\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity'
    try {
        $item = Get-ItemProperty -LiteralPath $hvciPath -Name 'Enabled' -ErrorAction Stop
        "Path: $hvciPath"
        "Enabled: $($item.Enabled)"
    } catch {
        "ERROR: $($_.Exception.Message)"
    }

    Write-Output '=== Win32_SystemDriver (PawnIO|WinRing|Ols|LibreHardwareMonitor) ==='
    try {
        $drivers = @(Get-CimInstance -ClassName 'Win32_SystemDriver' -ErrorAction Stop |
            Where-Object { $_.Name -match 'PawnIO|WinRing|Ols|LibreHardwareMonitor' -or $_.DisplayName -match 'PawnIO|WinRing|Ols|LibreHardwareMonitor' -or $_.PathName -match 'PawnIO|WinRing|Ols|LibreHardwareMonitor' })
        if ($drivers.Count -eq 0) {
            '(0 matching Win32_SystemDriver rows)'
        } else {
            $drivers | Select-Object Name, DisplayName, State, Status, StartMode, PathName |
                Format-List * | Out-String -Width 240
        }
    } catch {
        "ERROR: $($_.Exception.Message)"
    }

    Write-Output '=== Microsoft-Windows-CodeIntegrity/Operational (Last 30 Events) ==='
    try {
        $events = @(Get-WinEvent -LogName 'Microsoft-Windows-CodeIntegrity/Operational' -MaxEvents 30 -ErrorAction Stop)
        if ($events.Count -eq 0) {
            '(0 events)'
        } else {
            foreach ($ev in $events) {
                $msg = if ($null -ne $ev.Message) { ($ev.Message -replace '\r?\n', ' ') } else { '' }
                if ($msg.Length -gt 200) { $msg = $msg.Substring(0, 200) }
                "Id=$($ev.Id) | TimeCreated=$($ev.TimeCreated.ToString('O')) | Msg=$msg"
            }
        }
    } catch {
        "ERROR: $($_.Exception.Message)"
    }
}

# 6. Headless service test with the NEW build
Add-Section '6. Headless Elevated Service Named Pipe Test (GetAll, Rejection, Malformed)' {
    if (-not (Test-Path -LiteralPath $ServiceExe)) {
        "ERROR: OpenLaptopControl.Service.exe not found at $ServiceExe"
    } else {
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
                $reader = [System.IO.StreamReader]::new($pipeClient, $utf8NoBom, $false, 4096, $true)

                $writer.WriteLine($payload)
                $resp = $reader.ReadLine()
                $writer.Dispose()
                $reader.Dispose()
                return $resp
            } finally {
                if ($null -ne $pipeClient) {
                    $pipeClient.Dispose()
                }
            }
        }

        $svcProc = $null
        try {
            $svcProc = Start-Process -FilePath $ServiceExe -WindowStyle Hidden -PassThru -ErrorAction Stop
            Start-Sleep -Seconds 3

            "ServicePid: $($svcProc.Id)"

            "--- Request 1: GetAll ---"
            try { Send-IpcLine '{"command":"GetAll"}' } catch { "ERROR: $($_.Exception.Message)" }

            "--- Request 2: SetSmartFanMode (expect rejection) ---"
            try { Send-IpcLine '{"command":"SetSmartFanMode"}' } catch { "ERROR: $($_.Exception.Message)" }

            "--- Request 3: Malformed string (expect rejection) ---"
            try { Send-IpcLine 'not-valid-json' } catch { "ERROR: $($_.Exception.Message)" }
        } finally {
            if ($null -ne $svcProc -and -not $svcProc.HasExited) {
                Stop-Process -Id $svcProc.Id -Force -ErrorAction SilentlyContinue
                "StoppedServicePid: $($svcProc.Id)"
            }
        }
    }
}

# 7. Final line
Add-Line 'Elevated script complete.'

[System.IO.File]::WriteAllText($OutputPath, $sb.ToString(), [System.Text.UTF8Encoding]::new($false))
Write-Output "Saved: $OutputPath"
Write-Output 'Elevated script complete.'
