using System.ComponentModel;
using System.Diagnostics;
using OpenLaptopControl.Core.Models;

namespace OpenLaptopControl.Hardware;

/// <summary>
/// Read-only Windows performance counter provider for candidate CPU clock:
/// \Processor Information(_Total)\Processor Frequency * (% Processor Performance / 100).
/// </summary>
public sealed class CpuClockProvider : IDisposable
{
    private readonly Lock _sync = new();
    private PerformanceCounter? _freqCounter;
    private PerformanceCounter? _perfCounter;
    private bool _initialized;
    private bool _disposed;
    private CapabilityStatus? _stickyFailureStatus;
    private string? _stickyFailureMessage;

    public void WarmUp()
    {
        lock (_sync)
        {
            if (_disposed || _initialized || _stickyFailureStatus.HasValue)
            {
                return;
            }

            try
            {
                InitializeLocked();
            }
            catch (UnauthorizedAccessException ex)
            {
                _stickyFailureStatus = CapabilityStatus.RequiresAdmin;
                _stickyFailureMessage = ex.Message;
                DisposeCounters();
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 5)
            {
                _stickyFailureStatus = CapabilityStatus.RequiresAdmin;
                _stickyFailureMessage = ex.Message;
                DisposeCounters();
            }
            catch (Exception ex)
            {
                _stickyFailureStatus = CapabilityStatus.Error;
                _stickyFailureMessage = ex.Message;
                DisposeCounters();
            }
        }
    }

    public CpuClockReading Sample()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_stickyFailureStatus.HasValue)
            {
                return new CpuClockReading(_stickyFailureStatus.Value, null, null, null, _stickyFailureMessage);
            }

            try
            {
                if (!_initialized)
                {
                    InitializeLocked();
                }

                var freqMhz = Math.Round(_freqCounter!.NextValue(), 1);
                var perfPct = Math.Round(_perfCounter!.NextValue(), 2);

                if (freqMhz <= 0 || perfPct <= 0)
                {
                    return new CpuClockReading(
                        CapabilityStatus.Error,
                        freqMhz,
                        perfPct,
                        null,
                        $"Performance counter returned non-positive sample (freq={freqMhz}, perf={perfPct}).");
                }

                var effectiveMhz = Math.Round(freqMhz * (perfPct / 100.0), 1);
                return new CpuClockReading(
                    CapabilityStatus.Supported,
                    freqMhz,
                    perfPct,
                    effectiveMhz,
                    null);
            }
            catch (UnauthorizedAccessException ex)
            {
                _stickyFailureStatus = CapabilityStatus.RequiresAdmin;
                _stickyFailureMessage = ex.Message;
                DisposeCounters();
                return new CpuClockReading(CapabilityStatus.RequiresAdmin, null, null, null, ex.Message);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 5)
            {
                _stickyFailureStatus = CapabilityStatus.RequiresAdmin;
                _stickyFailureMessage = ex.Message;
                DisposeCounters();
                return new CpuClockReading(CapabilityStatus.RequiresAdmin, null, null, null, ex.Message);
            }
            catch (Exception ex)
            {
                _stickyFailureStatus = CapabilityStatus.Error;
                _stickyFailureMessage = ex.Message;
                DisposeCounters();
                return new CpuClockReading(CapabilityStatus.Error, null, null, null, ex.Message);
            }
        }
    }

    private void InitializeLocked()
    {
        _freqCounter = new PerformanceCounter("Processor Information", "Processor Frequency", "_Total", readOnly: true);
        _perfCounter = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total", readOnly: true);

        // Prime rate counter once so the first reported sample is meaningful.
        _ = _freqCounter.NextValue();
        _ = _perfCounter.NextValue();
        Thread.Sleep(100);
        _initialized = true;
    }

    private void DisposeCounters()
    {
        _freqCounter?.Dispose();
        _freqCounter = null;
        _perfCounter?.Dispose();
        _perfCounter = null;
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            DisposeCounters();
        }
    }
}

public sealed record CpuClockReading(
    CapabilityStatus Status,
    double? BaseFrequencyMhz,
    double? ProcessorPerformancePercent,
    double? EffectiveClockMhz,
    string? Error);
