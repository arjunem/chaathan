using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Chaathan.Core;

namespace Chaathan.App;

/// <summary>Lists the connected Bluetooth devices with their battery and status, and keeps
/// the list current while it is open.</summary>
public partial class BluetoothWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly AppSettings _settings;
    private IReadOnlyList<BluetoothDevice> _devices = [];
    private bool _reading;

    public BluetoothWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        _timer.Tick += async (_, _) => await RefreshAsync();
        Loaded += async (_, _) =>
        {
            _timer.Start();
            await RefreshAsync();
        };
        Closed += (_, _) => _timer.Stop();
        ShowAlertSetting();
    }

    /// <summary>Redraws after the alert limit changes in Settings.</summary>
    public void ShowAlertSetting()
    {
        AlertText.Text = _settings.BatteryAlertPercent > 0
            ? $"Notifies when a battery is below {_settings.BatteryAlertPercent}%."
            : "Battery alert is off. Turn it on in the dashboard: Settings, Reminders.";
        if (_devices.Count > 0) Render();
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async Task RefreshAsync()
    {
        if (_reading) return;
        _reading = true;
        try
        {
            _devices = (await Task.Run(BluetoothReader.Read)).Where(d => d.Connected).ToList();
            Render();
        }
        catch (Exception ex)
        {
            DeviceList.Children.Clear();
            StatusText.Text = "Can't read the Bluetooth devices.";
            StatusText.Visibility = Visibility.Visible;
            App.Log("Bluetooth failed: " + ex);
        }
        finally
        {
            _reading = false;
        }
    }

    private void Render()
    {
        StatusText.Text = "No Bluetooth devices are connected.";
        StatusText.Visibility = _devices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DeviceList.Children.Clear();
        foreach (var device in _devices)
            DeviceList.Children.Add(Row(device));
    }

    private FrameworkElement Row(BluetoothDevice device)
    {
        var limit = _settings.BatteryAlertPercent;
        var belowLimit = limit > 0 && device.BatteryPercent < limit;

        var top = new DockPanel();
        var percent = new TextBlock
        {
            Text = device.BatteryPercent is { } p ? $"{p}%" : "–",
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(8, 0, 0, 0),
        };
        DockPanel.SetDock(percent, Dock.Right);
        top.Children.Add(percent);
        top.Children.Add(new TextBlock
        {
            Text = device.Name,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var status = new TextBlock
        {
            Text = device.BatteryPercent is null ? "Connected  ·  battery not reported"
                : belowLimit ? $"Connected  ·  low, below {limit}%"
                : "Connected",
            FontSize = 11,
        };
        status.SetResourceReference(TextBlock.ForegroundProperty, "FaintInk");

        var row = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        row.Children.Add(top);
        row.Children.Add(status);
        if (device.BatteryPercent is { } level)
        {
            var bar = new ProgressBar { Height = 6, Maximum = 100, Value = level, Margin = new Thickness(0, 3, 0, 0) };
            row.Children.Add(bar);
        }
        return row;
    }
}
