using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

public class BluetoothTests
{
    private const string Headset = @"BTHENUM\DEV_48D845EAAB42\8&39AECF1D&0&BLUETOOTHDEVICE_48D845EAAB42";
    private const string HandsFree =
        @"BTHENUM\{0000111E-0000-1000-8000-00805F9B34FB}_LOCALMFG&005D\8&39AECF1D&0&48D845EAAB42_C00000000";
    private const string Mouse = @"BTHLE\DEV_D4695120FC4D\8&2A361C36&0&D4695120FC4D";

    private static BluetoothDevice D(int? battery, bool connected = true) => new("A", "Buds", connected, battery);

    [Fact]
    public void A_battery_on_a_service_belongs_to_its_device()
    {
        var devices = Bluetooth.Combine(
        [
            new(Headset, "Buds", true, null),
            new(HandsFree, "Buds Hands-Free AG", false, 60),
            new(Mouse, "Mouse", false, 80),
        ]);

        Assert.Equal(
        [
            new BluetoothDevice("48D845EAAB42", "Buds", true, 60),
            new BluetoothDevice("D4695120FC4D", "Mouse", false, 80),
        ], devices);
    }

    [Fact]
    public void Entries_that_are_not_devices_are_left_out()
    {
        var devices = Bluetooth.Combine(
        [
            new(HandsFree, "Left over service", false, 60),
            new(@"BTH\MS_BTHPAN\7&138074E4&1&2", "Personal Area Network", true, null),
        ]);

        Assert.Empty(devices);
    }

    [Fact]
    public void An_alert_needs_a_battery_greater_than_the_limit()
    {
        var alerts = new BatteryAlerts();

        Assert.Empty(alerts.Check([D(80)], 80));
        Assert.Single(alerts.Check([D(81)], 80));
    }

    [Fact]
    public void An_alert_is_sent_once_until_the_battery_drops_back()
    {
        var alerts = new BatteryAlerts();

        Assert.Single(alerts.Check([D(90)], 80));
        Assert.Empty(alerts.Check([D(95)], 80));
        Assert.Empty(alerts.Check([D(null)], 80));
        Assert.Empty(alerts.Check([D(90)], 80));
        Assert.Empty(alerts.Check([D(70)], 80));
        Assert.Single(alerts.Check([D(90)], 80));
    }

    [Fact]
    public void Reconnecting_alerts_again()
    {
        var alerts = new BatteryAlerts();

        Assert.Single(alerts.Check([D(90)], 80));
        Assert.Empty(alerts.Check([D(90, connected: false)], 80));
        Assert.Single(alerts.Check([D(90)], 80));
    }

    [Fact]
    public void No_alerts_when_turned_off()
    {
        Assert.Empty(new BatteryAlerts().Check([D(100)], 0));
    }
}
