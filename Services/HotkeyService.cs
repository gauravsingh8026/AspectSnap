using System.Windows;
using System.Windows.Interop;

namespace AspectSnap.Services;

public sealed class HotkeyService : IDisposable
{
    public const int CaptureHotkeyId = 9001;
    public const int ToggleVisibilityHotkeyId = 9002;

    public static IReadOnlyList<string> AvailableCaptureHotkeys { get; } =
    [
        "Ctrl+Alt+A",
        "Ctrl+Alt+C",
        "Alt+Shift+A",
        "F9",
        "Ctrl+Shift+F9",
        "Off"
    ];

    public static IReadOnlyList<string> AvailableToggleHotkeys { get; } =
    [
        "Ctrl+Alt+H",
        "Alt+Shift+H",
        "F8",
        "F10",
        "Ctrl+Shift+F8",
        "Off"
    ];

    private HwndSource? _hwndSource;
    private IntPtr _hwnd;
    private bool _disposed;

    public event Action? CaptureRequested;
    public event Action? ToggleVisibilityRequested;

    public bool CaptureRegistered { get; private set; }
    public bool ToggleRegistered { get; private set; }
    public string ActiveCaptureHotkey { get; private set; } = "Ctrl+Alt+A";
    public string ActiveToggleHotkey { get; private set; } = "Ctrl+Alt+H";

    public void Attach(Window window, string captureHotkeyPreset, string toggleHotkeyPreset)
    {
        var helper = new WindowInteropHelper(window);
        _hwnd = helper.EnsureHandle();
        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);

        ApplyHotkeys(captureHotkeyPreset, toggleHotkeyPreset);
    }

    public void ApplyHotkeys(string capturePreset, string togglePreset)
    {
        UnregisterAll();

        ActiveCaptureHotkey = AvailableCaptureHotkeys.Contains(capturePreset) ? capturePreset : "Ctrl+Alt+A";
        ActiveToggleHotkey = AvailableToggleHotkeys.Contains(togglePreset) ? togglePreset : "Ctrl+Alt+H";

        if (_hwnd == IntPtr.Zero) return;

        if (ActiveCaptureHotkey != "Off" && TryGetHotkeySpec(ActiveCaptureHotkey, out uint capMods, out uint capVk))
        {
            CaptureRegistered = Win32Interop.RegisterHotKey(
                _hwnd,
                CaptureHotkeyId,
                capMods | Win32Interop.MOD_NOREPEAT,
                capVk);
        }

        if (ActiveToggleHotkey != "Off" && TryGetHotkeySpec(ActiveToggleHotkey, out uint togMods, out uint togVk))
        {
            ToggleRegistered = Win32Interop.RegisterHotKey(
                _hwnd,
                ToggleVisibilityHotkeyId,
                togMods | Win32Interop.MOD_NOREPEAT,
                togVk);
        }
    }

    private static bool TryGetHotkeySpec(string preset, out uint modifiers, out uint virtualKey)
    {
        switch (preset)
        {
            case "Ctrl+Alt+A":
                modifiers = Win32Interop.MOD_CONTROL | Win32Interop.MOD_ALT;
                virtualKey = 0x41; // 'A'
                return true;
            case "Ctrl+Alt+C":
                modifiers = Win32Interop.MOD_CONTROL | Win32Interop.MOD_ALT;
                virtualKey = 0x43; // 'C'
                return true;
            case "Alt+Shift+A":
                modifiers = Win32Interop.MOD_ALT | Win32Interop.MOD_SHIFT;
                virtualKey = 0x41; // 'A'
                return true;
            case "F9":
                modifiers = 0;
                virtualKey = 0x78; // VK_F9
                return true;
            case "Ctrl+Shift+F9":
                modifiers = Win32Interop.MOD_CONTROL | Win32Interop.MOD_SHIFT;
                virtualKey = 0x78; // VK_F9
                return true;
            case "Ctrl+Alt+H":
                modifiers = Win32Interop.MOD_CONTROL | Win32Interop.MOD_ALT;
                virtualKey = 0x48; // 'H'
                return true;
            case "Alt+Shift+H":
                modifiers = Win32Interop.MOD_ALT | Win32Interop.MOD_SHIFT;
                virtualKey = 0x48; // 'H'
                return true;
            case "F8":
                modifiers = 0;
                virtualKey = 0x77; // VK_F8
                return true;
            case "F10":
                modifiers = 0;
                virtualKey = 0x79; // VK_F10
                return true;
            case "Ctrl+Shift+F8":
                modifiers = Win32Interop.MOD_CONTROL | Win32Interop.MOD_SHIFT;
                virtualKey = 0x77; // VK_F8
                return true;
            default:
                modifiers = 0;
                virtualKey = 0;
                return false;
        }
    }

    private void UnregisterAll()
    {
        if (_hwnd != IntPtr.Zero)
        {
            if (CaptureRegistered) Win32Interop.UnregisterHotKey(_hwnd, CaptureHotkeyId);
            if (ToggleRegistered) Win32Interop.UnregisterHotKey(_hwnd, ToggleVisibilityHotkeyId);
        }
        CaptureRegistered = false;
        ToggleRegistered = false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Interop.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (id == CaptureHotkeyId)
            {
                CaptureRequested?.Invoke();
                handled = true;
            }
            else if (id == ToggleVisibilityHotkeyId)
            {
                ToggleVisibilityRequested?.Invoke();
                handled = true;
            }
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        UnregisterAll();

        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;
        _hwnd = IntPtr.Zero;
    }
}
