using System.Runtime.InteropServices;
using System.Windows.Interop;
using Chaathan.Core;

namespace Chaathan.App;

/// <summary>A shortcut that works from any app, on a hidden message-only window.</summary>
internal sealed class GlobalHotkey : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;
    private const int Id = 0xC4A7;

    private readonly HwndSource _window;
    private readonly Action _pressed;
    private bool _registered;

    private GlobalHotkey(Action pressed)
    {
        _pressed = pressed;
        _window = new HwndSource(new HwndSourceParameters("Chaathan hotkey")
        {
            ParentWindow = new nint(-3), // HWND_MESSAGE: never shown
            Width = 0,
            Height = 0,
            WindowStyle = 0,
        });
        _window.AddHook(Hook);
    }

    /// <summary>Takes the hotkey, or returns null (and says why) when it is malformed or another app has it.</summary>
    public static GlobalHotkey? TryRegister(string? text, Action pressed, out string? problem)
    {
        problem = null;
        if (Hotkey.Parse(text) is not { } hotkey)
        {
            problem = $"\"{text}\" isn't a hotkey Chaathan can use";
            return null;
        }
        var result = new GlobalHotkey(pressed);
        var modifiers = (uint)hotkey.Modifiers | ModNoRepeat; // Alt=1, Ctrl=2, Shift=4, Win=8, as Windows numbers them
        if (!RegisterHotKey(result._window.Handle, Id, modifiers, VirtualKey(hotkey.Key)))
        {
            problem = $"{hotkey} is taken by another app";
            result.Dispose();
            return null;
        }
        result._registered = true;
        return result;
    }

    public void Dispose()
    {
        if (_registered) UnregisterHotKey(_window.Handle, Id);
        _registered = false;
        _window.RemoveHook(Hook);
        _window.Dispose();
    }

    private nint Hook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam == Id)
        {
            handled = true;
            _pressed();
        }
        return 0;
    }

    private static uint VirtualKey(string key) =>
        key.Length == 1 ? key[0] : (uint)(0x70 + int.Parse(key[1..]) - 1); // A-Z and 0-9 are their ASCII codes; F1 is 0x70

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint hWnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(nint hWnd, int id);
}
