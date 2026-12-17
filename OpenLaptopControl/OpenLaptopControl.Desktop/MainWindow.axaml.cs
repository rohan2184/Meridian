using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace OpenLaptopControl.Desktop;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();
    private readonly DispatcherTimer _pollTimer;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;

        _pollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _pollTimer.Tick += async (_, _) => await _viewModel.PollAsync();

        Opened += async (_, _) =>
        {
            _pollTimer.Start();
            await _viewModel.PollAsync();
        };
        Activated += async (_, _) => await _viewModel.PollAsync();

        Closed += (_, _) => _pollTimer.Stop();
    }

    private async void OnQuietClicked(object? sender, RoutedEventArgs e) =>
        await _viewModel.SetPowerModeAsync(1);

    private async void OnBalanceClicked(object? sender, RoutedEventArgs e) =>
        await _viewModel.SetPowerModeAsync(2);

    private async void OnPerformanceClicked(object? sender, RoutedEventArgs e) =>
        await _viewModel.SetPowerModeAsync(3);

    private async void OnConservationOnClicked(object? sender, RoutedEventArgs e) =>
        await _viewModel.SetConservationModeAsync(true);

    private async void OnConservationOffClicked(object? sender, RoutedEventArgs e) =>
        await _viewModel.SetConservationModeAsync(false);
}
