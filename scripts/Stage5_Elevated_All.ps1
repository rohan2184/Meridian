$ErrorActionPreference = 'Continue'
$run = New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot "../artifacts/$(Get-Date -Format yyyyMMdd-HHmmss-fff)")
$OutputPath = Join-Path $run.FullName 'STAGE5_ELEVATED_ALL.md'
$HardwareProbeExe = Join-Path (Split-Path -Parent $PSScriptRoot) 'HardwareProbe\bin\Debug\net10.0\HardwareProbe.exe'
$ServiceExe = Join-Path (Split-Path -Parent $PSScriptRoot) 'OpenLaptopControl\OpenLaptopControl.Service\bin\Debug\net10.0-windows\OpenLaptopControl.Service.exe'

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

Add-Line '# Stage 5 Elevated Discovery Output (`83JE` / `LOQ 15IRX10`)'
Add-Line ''
Add-Line ("GeneratedUtc: " + [DateTime]::UtcNow.ToString('O'))
Add-Line ''

# 1. IsAdmin
Add-Section '1. IsAdmin' {
    $principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    $isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    "IsAdmin: $isAdmin"
    "User: $([Security.Principal.WindowsIdentity]::GetCurrent().Name)"
}

# 2. nvidia-smi -q
Add-Section '2. nvidia-smi -q' {
    & nvidia-smi -q
}

# 3. LENOVO_FEATURE_STATUS_DATA, LENOVO_FAN_MAX_SPEED_DATA, BatteryStaticData
Add-Section '3. LENOVO_FEATURE_STATUS_DATA, LENOVO_FAN_MAX_SPEED_DATA, BatteryStaticData' {
    foreach ($cls in @('LENOVO_FEATURE_STATUS_DATA', 'LENOVO_FAN_MAX_SPEED_DATA', 'BatteryStaticData')) {
        "=== $cls ==="
        try {
            $items = Get-CimInstance -Namespace 'root\WMI' -ClassName $cls -ErrorAction Stop
            if ($null -eq $items) {
                '(0 instances)'
            } else {
                $items | Format-List * | Out-String -Width 240
            }
        } catch {
            "ERROR: $($_.Exception.Message)"
        }
    }
}

# 4. LENOVO_CAPABILITY_DATA_00 and _01 (ALL rows, dec + hex IDs)
Add-Section '4. LENOVO_CAPABILITY_DATA_00 and LENOVO_CAPABILITY_DATA_01 (Full Dump)' {
    Write-Output '=== LENOVO_CAPABILITY_DATA_00 ==='
    try {
        $c00 = @(Get-CimInstance -Namespace 'root\WMI' -ClassName 'LENOVO_CAPABILITY_DATA_00' -ErrorAction Stop)
        Write-Output "Count: $($c00.Count)"
        $c00 | Select-Object `
            @{Name='ID_Dec'; Expression={$_.IDs}}, `
            @{Name='ID_Hex'; Expression={'0x{0:X8}' -f [uint32]$_.IDs}}, `
            Capability, DefaultValue, Active, InstanceName |
            Format-Table -AutoSize | Out-String -Width 240
    } catch {
        "ERROR: $($_.Exception.Message)"
    }

    Write-Output '=== LENOVO_CAPABILITY_DATA_01 ==='
    try {
        $c01 = @(Get-CimInstance -Namespace 'root\WMI' -ClassName 'LENOVO_CAPABILITY_DATA_01' -ErrorAction Stop)
        Write-Output "Count: $($c01.Count)"
        $c01 | Select-Object `
            @{Name='ID_Dec'; Expression={$_.IDs}}, `
            @{Name='ID_Hex'; Expression={'0x{0:X8}' -f [uint32]$_.IDs}}, `
            Capability, DefaultValue, MinValue, MaxValue, Step, Active, InstanceName |
            Format-Table -AutoSize | Out-String -Width 240
    } catch {
        "ERROR: $($_.Exception.Message)"
    }
}

# 5. Win32_DeviceGuard (HVCI / Memory Integrity)
Add-Section '5. Win32_DeviceGuard (HVCI / Memory Integrity)' {
    Get-CimInstance -Namespace 'root\Microsoft\Windows\DeviceGuard' -ClassName 'Win32_DeviceGuard' -ErrorAction Stop |
        Format-List * | Out-String -Width 240
}

# 6. MSAcpi_ThermalZoneTemperature, Win32_Fan, Win32_TemperatureProbe
Add-Section '6. MSAcpi_ThermalZoneTemperature, Win32_Fan, Win32_TemperatureProbe' {
    Write-Output '=== root\WMI: MSAcpi_ThermalZoneTemperature ==='
    try {
        $tz = @(Get-CimInstance -Namespace 'root\WMI' -ClassName 'MSAcpi_ThermalZoneTemperature' -ErrorAction Stop)
        if ($tz.Count -eq 0) {
            '(0 instances)'
        } else {
            $tz | Select-Object InstanceName, Active, CurrentTemperature, `
                @{Name='TempCelsius'; Expression={[Math]::Round(($_.CurrentTemperature - 2732) / 10.0, 1)}}, `
                CriticalTripPoint, PassiveTripPoint | Format-Table -AutoSize | Out-String -Width 240
            $tz | Format-List * | Out-String -Width 240
        }
    } catch {
        "ERROR: $($_.Exception.Message)"
    }

    foreach ($w32 in @('Win32_Fan', 'Win32_TemperatureProbe')) {
        Write-Output "=== root\CIMV2: $w32 ==="
        try {
            $res = @(Get-CimInstance -ClassName $w32 -ErrorAction Stop)
            if ($res.Count -eq 0) {
                '(0 instances)'
            } else {
                $res | Format-List * | Out-String -Width 240
            }
        } catch {
            "ERROR: $($_.Exception.Message)"
        }
    }
}

# 7. Performance Counters
Add-Section '7. Performance Counters (Thermal Zone & Processor)' {
    $counterPaths = @(
        '\Thermal Zone Information(*)\Temperature',
        '\Processor Information(_Total)\% Processor Performance',
        '\Processor Information(_Total)\Processor Frequency'
    )
    foreach ($cp in $counterPaths) {
        Write-Output "=== $cp ==="
        try {
            $samples = Get-Counter -Counter $cp -ErrorAction Stop
            $samples.CounterSamples | Select-Object Path, InstanceName, CookedValue |
                Format-Table -AutoSize | Out-String -Width 240
        } catch {
            "ERROR: $($_.Exception.Message)"
        }
    }
}

# 8. HardwareProbe energydrv-read (ONCE)
Add-Section '8. HardwareProbe energydrv-read (Single Read IOCTL 0x831020F8)' {
    if (Test-Path -LiteralPath $HardwareProbeExe) {
        & $HardwareProbeExe 'energydrv-read'
    } else {
        "ERROR: HardwareProbe.exe not found at $HardwareProbeExe"
    }
}

# 9. Headless Service Pipe Test
Add-Section '9. Headless Elevated Service Named Pipe Test (GetAll)' {
    if (-not (Test-Path -LiteralPath $ServiceExe)) {
        "ERROR: OpenLaptopControl.Service.exe not found at $ServiceExe"
    } else {
        $svcProc = $null
        $pipeClient = $null
        try {
            $svcProc = Start-Process -FilePath $ServiceExe -WindowStyle Hidden -PassThru -ErrorAction Stop
            Start-Sleep -Seconds 3

            $pipeClient = [System.IO.Pipes.NamedPipeClientStream]::new('.', 'OpenLaptopControl.Ipc', [System.IO.Pipes.PipeDirection]::InOut)
            $pipeClient.Connect(5000)

            $utf8NoBom = [System.Text.UTF8Encoding]::new($false)
            $writer = [System.IO.StreamWriter]::new($pipeClient, $utf8NoBom, 1024, $true)
            $writer.AutoFlush = $true
            $reader = [System.IO.StreamReader]::new($pipeClient, $utf8NoBom, $false, 4096, $true)

            $writer.WriteLine('{"command":"GetAll"}')
            $response = $reader.ReadLine()
            $writer.Dispose()
            $reader.Dispose()

            "ServicePid: $($svcProc.Id)"
            "Response:"
            $response
        } finally {
            if ($null -ne $pipeClient) {
                $pipeClient.Dispose()
            }
            if ($null -ne $svcProc -and -not $svcProc.HasExited) {
                Stop-Process -Id $svcProc.Id -Force -ErrorAction SilentlyContinue
                Write-Output "StoppedServicePid: $($svcProc.Id)"
            }
        }
    }
}

# 10. Completion marker
Add-Line 'Elevated script complete.'

[System.IO.File]::WriteAllText($OutputPath, $sb.ToString(), [System.Text.UTF8Encoding]::new($false))
Write-Output "Saved: $OutputPath"
Write-Output 'Elevated script complete.'
