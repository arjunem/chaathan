using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Chaathan.App;

/// <summary>
/// Asks Windows which apps have the microphone open right now, through the audio session list
/// (the same one the volume mixer shows). Chaathan's own voice listening is left out.
/// It reads nothing that is said: only which processes hold a recording stream.
/// </summary>
internal static class MicrophoneUsers
{
    /// <summary>Process names (without ".exe") with an active recording stream. Empty if
    /// Windows can't say, so a failure never keeps Chaathan away for good.</summary>
    public static IReadOnlyList<string> Read()
    {
        var names = new List<string>();
        var self = Environment.ProcessId;
        object? enumerator = null;
        try
        {
            enumerator = Activator.CreateInstance(Type.GetTypeFromCLSID(MMDeviceEnumeratorClsid, throwOnError: true)!);
            var devices = (IMMDeviceEnumerator)enumerator!;
            Check(devices.EnumAudioEndpoints(DataFlowCapture, DeviceStateActive, out var collection));
            Check(collection.GetCount(out var count));
            for (uint i = 0; i < count; i++)
            {
                if (collection.Item(i, out var device) != 0) continue;
                var iid = typeof(IAudioSessionManager2).GUID;
                if (device.Activate(ref iid, ClsCtxAll, 0, out var managerObject) != 0) continue;
                var manager = (IAudioSessionManager2)managerObject;
                if (manager.GetSessionEnumerator(out var sessions) != 0) continue;
                if (sessions.GetCount(out var sessionCount) != 0) continue;
                for (var s = 0; s < sessionCount; s++)
                {
                    if (sessions.GetSession(s, out var control) != 0) continue;
                    if (control.GetState(out var state) != 0 || state != AudioSessionStateActive) continue;
                    if (control is not IAudioSessionControl2 control2) continue;
                    if (control2.GetProcessId(out var pid) != 0 || pid == 0 || pid == self) continue;
                    if (NameOf((int)pid) is { } name && !names.Contains(name, StringComparer.OrdinalIgnoreCase))
                        names.Add(name);
                }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException)
        {
            // No audio service, or no recording device: nobody is on the microphone.
        }
        finally
        {
            if (enumerator is not null) Marshal.FinalReleaseComObject(enumerator);
        }
        return names;
    }

    private static string? NameOf(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return null; // it has just closed
        }
    }

    private static void Check(int hr)
    {
        if (hr != 0) Marshal.ThrowExceptionForHR(hr);
    }

    // ---- Windows Core Audio (mmdeviceapi.h, audiopolicy.h) ---------------------------------

    private static readonly Guid MMDeviceEnumeratorClsid = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private const int DataFlowCapture = 1;     // eCapture
    private const uint DeviceStateActive = 1;  // DEVICE_STATE_ACTIVE
    private const int ClsCtxAll = 0x17;        // CLSCTX_ALL
    private const int AudioSessionStateActive = 1;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint stateMask, out IMMDeviceCollection devices);
        // GetDefaultAudioEndpoint, GetDevice and the notification methods follow; not used.
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, nint activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        // IAudioSessionManager
        [PreserveSig] int GetAudioSessionControl(nint sessionGuid, uint flags, out nint control);
        [PreserveSig] int GetSimpleAudioVolume(nint sessionGuid, uint flags, out nint volume);
        // IAudioSessionManager2
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, out IAudioSessionControl session);
    }

    [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl
    {
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        // IAudioSessionControl
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
        [PreserveSig] int GetGroupingParam(out Guid grouping);
        [PreserveSig] int SetGroupingParam(ref Guid grouping, ref Guid context);
        [PreserveSig] int RegisterAudioSessionNotification(nint client);
        [PreserveSig] int UnregisterAudioSessionNotification(nint client);
        // IAudioSessionControl2
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetProcessId(out uint pid);
    }
}
