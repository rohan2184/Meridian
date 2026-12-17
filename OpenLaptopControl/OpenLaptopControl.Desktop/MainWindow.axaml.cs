using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace OpenLaptopControl.Desktop;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly string _preferencesPath;
    private bool _applying;
    private readonly DispatcherTimer _pollTimer;

    public MainWindow() : this(new MainViewModel(), Preferences.FilePath) { }

    public MainWindow(MainViewModel viewModel, string preferencesPath)
    {
        _preferencesPath = preferencesPath;
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = _viewModel;
        Apply(Preferences.Load(_preferencesPath), save: false);
        LightSwitch.IsCheckedChanged += Personalize;
        DensitySwitch.IsCheckedChanged += Personalize;
        UnitSwitch.IsCheckedChanged += Personalize;
        ShowPage("Overview");
        SizeChanged += (_, e) =>
        {
            MetricCards.Columns = e.NewSize.Width < 1080 ? 2 : 4;
            HeroCards.Columns = LowerCards.Columns = e.NewSize.Width < 930 ? 1 : 2;
        };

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

    private void Navigate(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string page }) ShowPage(page);
    }

    private void ShowPage(string name)
    {
        PageTitle.Text = name;
        foreach (var page in new[] { OverviewPage, PowerPage, BatteryPage, SensorsPage, SettingsPage })
            page.IsVisible = page.Name == name + "Page";
        foreach (var button in Navigation.Children.OfType<Button>())
            button.Classes.Set("chosen", Equals(button.Tag, name));
        ContentScroll.Offset = default;
    }

    private void OnPreset(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string preset })
            Apply(new Preferences(preset == "Paper", preset == "Compact", UnitSwitch.IsChecked == true));
    }

    private void Personalize(object? sender, RoutedEventArgs e)
    {
        if (!_applying)
            Apply(new Preferences(LightSwitch.IsChecked == true, DensitySwitch.IsChecked == true, UnitSwitch.IsChecked == true));
    }

    private void Apply(Preferences value, bool save = true)
    {
        _applying = true;
        LightSwitch.IsChecked = value.Light;
        DensitySwitch.IsChecked = value.Compact;
        UnitSwitch.IsChecked = value.Fahrenheit;
        _applying = false;

        StudioPreset.Classes.Set("chosen", !value.Light && !value.Compact);
        PaperPreset.Classes.Set("chosen", value.Light && !value.Compact);
        CompactPreset.Classes.Set("chosen", !value.Light && value.Compact);

        RequestedThemeVariant = value.Light ? ThemeVariant.Light : ThemeVariant.Dark;
        void Color(string key, string dark, string light) =>
            Resources[key] = Brush.Parse(value.Light ? light : dark);
        Color("CanvasBrush", "#090909", "#F5F5F5");
        Color("Surface", "#171717", "#FFFFFF");
        Color("Line", "#383838", "#D9D9D9");
        Color("Ink", "#FAFAFA", "#111111");
        Color("Secondary", "#BDBDBD", "#525252");
        Color("Outline", "#8C8C8C", "#737373");
        Color("Selected", "#FFFFFF", "#000000");
        Color("Reverse", "#000000", "#FFFFFF");
        Color("WarnInk", "#FFC15C", "#804000");
        Color("ErrorInk", "#FF8585", "#A31320");
        Resources["Inset"] = new Thickness(value.Compact ? 11 : 19);
        Resources["Radius"] = new CornerRadius(value.Compact ? 7 : 16);
        Resources["HeroSize"] = value.Compact ? 28d : 38d;
        Resources["MetricSize"] = value.Compact ? 19d : 23d;
        Resources["RowPadding"] = new Thickness(0, value.Compact ? 4 : 10);
        _viewModel.SetTemperatureUnit(value.Fahrenheit);
        if (!save) return;
        try
        {
            value.Save(_preferencesPath);
            SaveStatus.Classes.Set("warning", false);
            SaveStatus.Text = "Saved on this device.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SaveStatus.Classes.Set("warning", true);
            SaveStatus.Text = "Applied for this session only. Settings could not be saved.";
        }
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
