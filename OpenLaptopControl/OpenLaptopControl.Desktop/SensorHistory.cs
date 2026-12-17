using OpenLaptopControl.Core.Models;

namespace OpenLaptopControl.Desktop;

public sealed record SensorRow(string Name, string Current, string Minimum, string Maximum,
    string Source, IReadOnlyList<double> Trend);

public sealed class SensorHistory
{
    private readonly Dictionary<(string, string), Queue<(DateTimeOffset Time, double Value)>> _history = new();

    public void Clear() => _history.Clear();

    public IReadOnlyList<SensorRow> Update(TelemetrySnapshot t, bool fahrenheit)
    {
        var rows = new List<SensorRow>();
        var now = t.TimestampUtc;
        void Add(string name, double? value, string unit, string source)
        {
            var key = (name, source);
            if (!_history.TryGetValue(key, out var samples))
                _history[key] = samples = new();

            if (value is not double raw || !double.IsFinite(raw))
            {
                samples.Clear();
                rows.Add(new(name, "—", "—", "—", source, []));
                return;
            }

            if (samples.Count > 0 && (now - samples.Last().Time).TotalSeconds is > 6 or < 0)
                samples.Clear();
            while (samples.Count > 0 && (now - samples.Peek().Time).TotalSeconds > 60)
                samples.Dequeue();
            if (samples.Count == 0 || samples.Last().Time != now)
                samples.Enqueue((now, raw));
            while (samples.Count > 120) samples.Dequeue();

            string Format(double v) => unit switch
            {
                "°C" when fahrenheit => $"{v * 1.8 + 32:F1} °F",
                "RPM" or "MHz" => $"{v:F0} {unit}",
                _ => $"{v:F1} {unit}"
            };
            var values = samples.Select(x => x.Value).ToArray();
            rows.Add(new(name, Format(raw), Format(values.Min()), Format(values.Max()), source, values));
        }

        Add("CPU temperature", t.Cpu.WmiTempCelsius ?? t.Cpu.PackageTempCelsius, "°C",
            t.Cpu.WmiTempCelsius.HasValue ? "WMI" : "LHM");
        Add("CPU load", t.Cpu.TotalLoadPercent, "%", "LHM");
        Add("CPU clock", t.Cpu.EffectiveClockMhz, "MHz", "Windows");
        Add("CPU package", t.Cpu.PackagePowerWatts, "W", "LHM");
        Add("GPU temperature", t.Gpu.DiscreteWmiTempCelsius ?? t.Gpu.DiscreteTempCelsius, "°C",
            t.Gpu.DiscreteWmiTempCelsius.HasValue ? "WMI" : "LHM");
        Add("Discrete GPU load", t.Gpu.DiscreteLoadPercent, "%", "LHM");
        Add("Integrated GPU load", t.Gpu.IntegratedLoadPercent, "%", "LHM");
        Add("Memory used", t.Memory.PhysicalLoadPercent, "%", "LHM");
        Add("CPU fan", t.CpuFanRpm, "RPM", "Lenovo");
        Add("GPU fan", t.GpuFanRpm, "RPM", "Lenovo");
        Add("Battery level", t.Battery.ChargeLevelPercent, "%", "LHM");
        Add("Battery rate", t.Battery.RateWatts, "W", "LHM");
        Add("Storage", t.Storage.CompositeTempCelsius, "°C", "LHM");
        return rows;
    }
}
