using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace MyReDesk.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int HOTKEY_ID_SPOTLIGHT = 9001;
    private const int HOTKEY_ID_CENTER_SWAP = 9002;

    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_NOREPEAT = 0x4000;

    private const uint VK_SPACE = 0x20;
    private const uint VK_S = 0x53;

    private static readonly IntPtr HWND_MESSAGE = new(-3);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly DeskManagerService _service;
    private HwndSource? _messageSource;
    private bool _spotlightRegistered;
    private bool _centerSwapRegistered;

    public event Action? SpotlightHotkeyPressed;
    public event Action? CenterSwapHotkeyPressed;

    public GlobalHotkeyService(DeskManagerService service)
    {
        _service = service;
        EnsureMessageWindow();
        SyncHotkeys();
    }

    private void EnsureMessageWindow()
    {
        if (_messageSource != null) return;

        var parameters = new HwndSourceParameters("DesktopOrgGlobalHotkeys")
        {
            ParentWindow = HWND_MESSAGE,
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _messageSource = new HwndSource(parameters);
        _messageSource.AddHook(WndProc);
    }

    public void SyncHotkeys()
    {
        EnsureMessageWindow();
        if (_messageSource == null || _messageSource.Handle == IntPtr.Zero) return;

        IntPtr hwnd = _messageSource.Handle;

        if (_spotlightRegistered)
        {
            UnregisterHotKey(hwnd, HOTKEY_ID_SPOTLIGHT);
            _spotlightRegistered = false;
        }
        if (_centerSwapRegistered)
        {
            UnregisterHotKey(hwnd, HOTKEY_ID_CENTER_SWAP);
            _centerSwapRegistered = false;
        }

        if (_service.State.Enhancements.EnableGlobalSearchHotkey)
        {
            var (mods, vk) = ParseHotkeySpec(_service.State.Enhancements.GlobalSearchHotkeySpec, MOD_CONTROL | MOD_ALT, VK_SPACE);
            _spotlightRegistered = RegisterHotKey(hwnd, HOTKEY_ID_SPOTLIGHT, mods | MOD_NOREPEAT, vk);
        }

        if (_service.State.Perspective.Enabled && _service.State.Perspective.EnableCenterSwapHotkey)
        {
            var (mods, vk) = ParseHotkeySpec(_service.State.Perspective.CenterSwapHotkeySpec, MOD_CONTROL | MOD_ALT, VK_S);
            _centerSwapRegistered = RegisterHotKey(hwnd, HOTKEY_ID_CENTER_SWAP, mods | MOD_NOREPEAT, vk);
        }
    }

    private static (uint Modifiers, uint Vk) ParseHotkeySpec(string? spec, uint defaultMods, uint defaultVk)
    {
        if (string.IsNullOrWhiteSpace(spec))
            return (defaultMods, defaultVk);

        uint mods = 0;
        uint vk = defaultVk;

        foreach (var rawPart in spec.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (rawPart.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || rawPart.Equals("Control", StringComparison.OrdinalIgnoreCase))
                mods |= MOD_CONTROL;
            else if (rawPart.Equals("Alt", StringComparison.OrdinalIgnoreCase))
                mods |= MOD_ALT;
            else if (rawPart.Equals("Shift", StringComparison.OrdinalIgnoreCase))
                mods |= MOD_SHIFT;
            else if (rawPart.Equals("Space", StringComparison.OrdinalIgnoreCase))
                vk = VK_SPACE;
            else if (rawPart.Length == 1 && char.IsLetterOrDigit(rawPart[0]))
                vk = (uint)char.ToUpperInvariant(rawPart[0]);
        }

        if (mods == 0) mods = defaultMods;
        return (mods, vk);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (id == HOTKEY_ID_SPOTLIGHT)
            {
                handled = true;
                SpotlightHotkeyPressed?.Invoke();
            }
            else if (id == HOTKEY_ID_CENTER_SWAP)
            {
                handled = true;
                CenterSwapHotkeyPressed?.Invoke();
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_messageSource != null && _messageSource.Handle != IntPtr.Zero)
        {
            if (_spotlightRegistered) UnregisterHotKey(_messageSource.Handle, HOTKEY_ID_SPOTLIGHT);
            if (_centerSwapRegistered) UnregisterHotKey(_messageSource.Handle, HOTKEY_ID_CENTER_SWAP);
            _messageSource.Dispose();
            _messageSource = null;
        }
    }
}
