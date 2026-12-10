using System.Runtime.InteropServices;
using Chaathan.Core;

namespace Chaathan.App;

/// <summary>
/// Reads the paired Bluetooth devices from Windows' device tree, which is where the Settings
/// app gets the battery level. Nothing is sent to the devices themselves.
/// </summary>
internal static class BluetoothReader
{
    private static readonly PropertyKey FriendlyName = new("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
    private static readonly PropertyKey DisplayName = new("b725f130-47ef-101a-a5f1-02608c9eebac", 10);
    private static readonly PropertyKey IsConnected = new("83da6326-97a6-4088-9453-a1923f573b29", 15);
    private static readonly PropertyKey BatteryLevel = new("104ea319-6ee2-4701-bd47-8ddbf425bbe5", 2);

    public static IReadOnlyList<BluetoothDevice> Read()
    {
        var nodes = new List<BluetoothNode>();
        foreach (var enumerator in new[] { "BTHENUM", "BTHLE" })
        {
            foreach (var id in DeviceIds(enumerator))
            {
                if (CM_Locate_DevNodeW(out var node, id, 0) != Success) continue; // gone meanwhile
                nodes.Add(new BluetoothNode(
                    id,
                    ReadString(node, FriendlyName) ?? ReadString(node, DisplayName),
                    Property(node, IsConnected) is [not 0, ..],
                    Property(node, BatteryLevel) is [var percent, ..] ? percent : null));
            }
        }
        return Bluetooth.Combine(nodes);
    }

    private static string[] DeviceIds(string enumerator)
    {
        const uint ByEnumerator = 0x1, PresentOnly = 0x100;
        while (true)
        {
            Check(CM_Get_Device_ID_List_SizeW(out var length, enumerator, ByEnumerator | PresentOnly));
            var buffer = new char[length];
            var result = CM_Get_Device_ID_ListW(enumerator, buffer, length, ByEnumerator | PresentOnly);
            if (result == BufferSmall) continue; // a device appeared between the two calls
            Check(result);
            return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        }
    }

    private static string? ReadString(uint node, PropertyKey key) =>
        Property(node, key) is { } bytes
            ? System.Text.Encoding.Unicode.GetString(bytes).TrimEnd('\0')
            : null;

    /// <summary>The property's raw bytes, or null when the entry doesn't have it.</summary>
    private static byte[]? Property(uint node, PropertyKey key)
    {
        var size = 0u;
        if (CM_Get_DevNode_PropertyW(node, in key, out _, null, ref size, 0) != BufferSmall || size == 0)
            return null;
        var buffer = new byte[size];
        return CM_Get_DevNode_PropertyW(node, in key, out _, buffer, ref size, 0) == Success ? buffer : null;
    }

    private static void Check(uint result)
    {
        if (result != Success)
            throw new InvalidOperationException($"Could not list Bluetooth devices (error {result}).");
    }

    // ---- Win32 ---------------------------------------------------------------------------

    private const uint Success = 0, BufferSmall = 0x1A;

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct PropertyKey(string format, uint id)
    {
        public readonly Guid Format = new(format);
        public readonly uint Id = id;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_ID_List_SizeW(out uint length, string filter, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_ID_ListW(string filter, [Out] char[] buffer, uint length, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Locate_DevNodeW(out uint node, string deviceId, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_DevNode_PropertyW(uint node, in PropertyKey key, out uint type,
        [Out] byte[]? buffer, ref uint size, uint flags);
}
