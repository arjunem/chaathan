using System.Text.RegularExpressions;

namespace Chaathan.Core;

/// <summary>One entry Windows keeps for a Bluetooth device. A single device usually has
/// several: one for itself and one for each service it offers.</summary>
public sealed record BluetoothNode(string InstanceId, string? Name, bool Connected, int? BatteryPercent);

/// <summary>A paired Bluetooth device. The battery is null when the device doesn't report it.</summary>
public sealed record BluetoothDevice(string Address, string Name, bool Connected, int? BatteryPercent);

/// <summary>Makes devices out of what Windows lists.</summary>
public static partial class Bluetooth
{
    // The device itself: BTHENUM\DEV_<address>\... (classic) or BTHLE\DEV_<address>\... (low energy).
    [GeneratedRegex(@"^BTH(?:ENUM|LE)\\DEV_([0-9A-F]{12})\\", RegexOptions.IgnoreCase)]
    private static partial Regex DeviceId();

    // A classic service such as Hands-Free ends in &<address>_C00000000.
    [GeneratedRegex(@"^BTHENUM\\\{.*&([0-9A-F]{12})_C[0-9A-F]{8}$", RegexOptions.IgnoreCase)]
    private static partial Regex ServiceId();

    /// <summary>
    /// One device per Bluetooth address, ordered by name. The name and connection come from
    /// the device's own entry; the battery may be on that or on one of its services.
    /// </summary>
    public static IReadOnlyList<BluetoothDevice> Combine(IEnumerable<BluetoothNode> nodes)
    {
        var matched = nodes
            .Select(n =>
            {
                var own = DeviceId().Match(n.InstanceId);
                var match = own.Success ? own : ServiceId().Match(n.InstanceId);
                return (Node: n, Own: own.Success,
                    Address: match.Success ? match.Groups[1].Value.ToUpperInvariant() : null);
            })
            .Where(m => m.Address is not null);

        var devices = new List<BluetoothDevice>();
        foreach (var group in matched.GroupBy(m => m.Address!))
        {
            var own = group.Where(m => m.Own).Select(m => m.Node).ToList();
            if (own.Count == 0) continue; // a leftover service of a device that was removed

            var name = own.Select(n => n.Name).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
                       ?? "Unnamed device";
            var battery = group.Select(m => m.Node.BatteryPercent).FirstOrDefault(b => b is >= 0 and <= 100);
            devices.Add(new BluetoothDevice(group.Key, name, own.Any(n => n.Connected), battery));
        }
        return devices.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}

/// <summary>
/// Decides when to say a battery has gone below the limit: once each time it does, not on
/// every reading. A device is reported again after it charges back to the limit or reconnects.
/// </summary>
public sealed class BatteryAlerts
{
    private readonly HashSet<string> _told = [];

    /// <param name="threshold">Percent the battery must be less than; 0 means alerts are off.</param>
    /// <returns>The devices to notify about now.</returns>
    public IReadOnlyList<BluetoothDevice> Check(IReadOnlyList<BluetoothDevice> devices, int threshold)
    {
        if (threshold <= 0)
        {
            Reset();
            return [];
        }

        var connected = devices.Where(d => d.Connected).ToList();
        _told.IntersectWith(connected.Select(d => d.Address));
        _told.ExceptWith(connected.Where(d => d.BatteryPercent >= threshold).Select(d => d.Address));
        return connected.Where(d => d.BatteryPercent < threshold && _told.Add(d.Address)).ToList();
    }

    /// <summary>Forgets what has been said, e.g. after the limit changed.</summary>
    public void Reset() => _told.Clear();
}
