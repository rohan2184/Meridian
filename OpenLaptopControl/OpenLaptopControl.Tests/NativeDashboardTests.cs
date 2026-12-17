using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using OpenLaptopControl.Core.Ipc;
using OpenLaptopControl.Core.Models;
using OpenLaptopControl.Desktop;

namespace OpenLaptopControl.Tests;

public sealed class NativeDashboardTests
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    private sealed class SampleBroker : IIpcClient
    {
        public int Writes;
        private readonly Random _random = new(721);

        public Task<IpcResponse?> QueryAllAsync(CancellationToken ct)
        {
            return Task.FromResult<IpcResponse?>(new()
            {
                Success = true, WritesAllowed = true,
                Telemetry = new()
                {
                    CurrentPowerMode = PowerMode.Balance, IsServiceElevated = true,
                    ActiveWindowsPowerPlan = "Balanced",
                    Cpu = new() { WmiTempCelsius = 50 + _random.Next(7), TotalLoadPercent = _random.Next(20, 32), EffectiveClockMhz = 3220 },
                    Gpu = new() { DiscreteTempCelsius = 44 + _random.Next(5), DiscreteLoadPercent = _random.Next(9, 15) },
                    CpuFanRpm = 2150 + _random.Next(4) * 40, GpuFanRpm = 1940,
                    Battery = new() { ChargeLevelPercent = 78, PowerOnline = true, ConservationModeEnabled = true },
                    Memory = new() { PhysicalLoadPercent = 44 + _random.Next(3), PhysicalUsedGb = 7.4 },
                    Storage = new() { Name = "NVMe", CompositeTempCelsius = 39, FreeSpaceGb = 199, LifePercent = 97 }
                }
            });
        }

        public Task<IpcResponse?> SetSmartFanModeAsync(int mode, CancellationToken ct)
        {
            Writes++;
            throw new InvalidOperationException();
        }
        public Task<IpcResponse?> SetConservationModeAsync(bool value, CancellationToken ct) => SetSmartFanModeAsync(0, ct);
    }

    [Fact]
    public async Task NativeWindow_NavigatesAndRestoresPersonalizationWithoutWritingHardware()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(NativeDashboardTests));
        var file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            await session.Dispatch(async () =>
            {
                var broker = new SampleBroker();
                var vm = new MainViewModel(broker);
                var window = new MainWindow(vm, file);
                void Click(string name) => window.FindControl<Button>(name)!
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                void Capture(string name)
                {
                    using var frame = window.CaptureRenderedFrame();
                    Assert.NotNull(frame);
                    var folder = Environment.GetEnvironmentVariable("MERIDIAN_TEST_IMAGES");
                    if (folder != null) frame.Save(Path.Combine(folder, name + ".png"), PngBitmapEncoderOptions.Default);
                }

                window.Show();
                for (int i = 0; i < 12; i++) await vm.PollAsync();
                Assert.Equal(13, vm.Sensors.Count);
                Capture("Overview");
                window.FindControl<Button>("OverviewNav")!.Focus();
                window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
                window.KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.None);
                Assert.True(window.FindControl<Button>("PowerNav")!.IsFocused);
                window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
                window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
                Assert.True(window.FindControl<StackPanel>("PowerPage")!.IsVisible);
                foreach (var page in new[] { "Power", "Battery", "Sensors", "Settings" })
                {
                    Click(page + "Nav");
                    Assert.True(window.FindControl<StackPanel>(page + "Page")!.IsVisible);
                    Assert.False(window.FindControl<StackPanel>("OverviewPage")!.IsVisible);
                    Capture(page);
                }
                Click("CompactPreset");
                Assert.True(Preferences.Load(file).Compact);
                Click("SensorsNav");
                Capture("Compact");
                Click("SettingsNav");
                Click("StudioPreset");
                Assert.Equal(new Preferences(), Preferences.Load(file));
                Click("PaperPreset");
                window.FindControl<CheckBox>("UnitSwitch")!.IsChecked = true;
                Assert.Contains("°F", vm.CpuValue);
                Assert.Equal(ThemeVariant.Light, window.RequestedThemeVariant);
                Capture("Paper");
                Click("OverviewNav");
                window.Width = 780;
                window.Height = 580;
                Capture("Narrow");
                Assert.Equal(2, window.FindControl<Avalonia.Controls.Primitives.UniformGrid>("MetricCards")!.Columns);
                window.Close();

                var second = new MainWindow(new MainViewModel(broker), file) { Width = 780, Height = 580 };
                second.Show();
                Assert.True(second.FindControl<CheckBox>("UnitSwitch")!.IsChecked);
                Assert.Equal(ThemeVariant.Light, second.RequestedThemeVariant);
                foreach (var scale in new[] { 1d, 1.5, 2d })
                {
                    second.SetRenderScaling(scale);
                    using var small = second.CaptureRenderedFrame();
                    Assert.NotNull(small);
                    Assert.Equal(scale, second.RenderScaling);
                    Assert.True(second.FindControl<StackPanel>("OverviewPage")!.Bounds.Width > 0);
                }
                second.Close();
                Assert.Equal(0, broker.Writes);
                return true;
            }, CancellationToken.None);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void InvalidSettings_FallBackToDefaults()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{");
            Assert.Equal(new Preferences(), Preferences.Load(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void History_ExpiresOldReadingsAndDistinguishesZeroFromUnknown()
    {
        var history = new SensorHistory();
        var start = DateTimeOffset.UtcNow;
        SensorRow Read(int seconds, double? temp, bool fahrenheit = false) => history.Update(new()
        {
            TimestampUtc = start.AddSeconds(seconds),
            Cpu = new() { WmiTempCelsius = temp }
        }, fahrenheit).First();
        Read(0, 0);
        for (int i = 2; i <= 60; i += 2) Read(i, 40);
        var last = Read(60, 40, true);
        Assert.Equal(31, last.Trend.Count);
        Assert.StartsWith("32", last.Minimum);
        Assert.StartsWith("104", last.Maximum);
        Assert.StartsWith("40", Read(62, 50).Minimum);
        Assert.Equal("—", Read(64, null).Current);
        Assert.Single(Read(80, 35).Trend);
    }
}
