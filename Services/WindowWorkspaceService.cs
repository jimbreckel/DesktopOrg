using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using MyReDesk.Models;

namespace MyReDesk.Services;

public static class WindowWorkspaceService
{
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;

    private const int WS_CHILD = 0x40000000;
    private const int WS_VISIBLE = 0x10000000;
    private const int WS_THICKFRAME = 0x00040000;

    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_APPWINDOW = 0x00040000;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private const int GW_OWNER = 4;
    private const int SW_RESTORE = 9;
    private const int SW_MAXIMIZE = 3;

    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_ASYNCWINDOWPOS = 0x4000;

    private const int DWMWA_CLOAKED = 14;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    private static readonly HashSet<string> IgnoredClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Progman",
        "WorkerW",
        "SHELLDLL_DefView",
        "SysListView32",
        "Windows.UI.Core.CoreWindow",
        "ApplicationFrameWindow",
        "XamlExplorerHostIslandWindow",
        "TopLevelWindowForOverflowXamlIsland",
        "NotifyIconOverflowWindow",
        "TaskListThumbnailWnd",
        "DV2ControlHost"
    };

    public static WindowWorkspaceSnapshot CaptureCurrentWindowSnapshot(string? customName = null)
    {
        string sig = DesktopInterop.GetMonitorSignature();
        string summary = DesktopInterop.GetMonitorSummary();
        var placements = new List<SavedWindowPlacement>();

        EnumWindows((hwnd, _) =>
        {
            if (!TryInspectApplicationWindow(hwnd, out string procName, out string title, out string className, out RECT rect, out bool isMax))
                return true;

            placements.Add(new SavedWindowPlacement
            {
                ProcessName = procName,
                WindowTitle = title,
                ClassName = className,
                X = rect.Left,
                Y = rect.Top,
                Width = Math.Max(200, rect.Width),
                Height = Math.Max(150, rect.Height),
                IsMaximized = isMax
            });
            return true;
        }, IntPtr.Zero);

        return new WindowWorkspaceSnapshot
        {
            Name = string.IsNullOrWhiteSpace(customName) ? $"App Workspace ({summary})" : customName.Trim(),
            SavedAt = DateTime.Now,
            MonitorSignature = sig,
            MonitorSummary = summary,
            AutoRestoreOnMonitorMatch = true,
            Windows = placements
        };
    }

    public static int RestoreWindowSnapshot(WindowWorkspaceSnapshot snapshot)
    {
        if (snapshot?.Windows == null || snapshot.Windows.Count == 0)
            return 0;

        var liveWindows = new List<(IntPtr Hwnd, string ProcessName, string Title, string ClassName)>();
        EnumWindows((hwnd, lParam) =>
        {
            if (TryInspectApplicationWindow(hwnd, out string procName, out string title, out string className, out _, out _))
            {
                liveWindows.Add((hwnd, procName, title, className));
            }
            return true;
        }, IntPtr.Zero);

        if (liveWindows.Count == 0) return 0;

        var monitors = DesktopInterop.GetMonitors();
        var usedHandles = new HashSet<IntPtr>();
        int restored = 0;

        foreach (var saved in snapshot.Windows)
        {
            // Pass 1: exact process + exact title
            var match = liveWindows.FirstOrDefault(w =>
                !usedHandles.Contains(w.Hwnd) &&
                string.Equals(w.ProcessName, saved.ProcessName, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(w.Title, saved.WindowTitle, StringComparison.OrdinalIgnoreCase));

            // Pass 2: same process + same class
            if (match.Hwnd == IntPtr.Zero)
            {
                match = liveWindows.FirstOrDefault(w =>
                    !usedHandles.Contains(w.Hwnd) &&
                    string.Equals(w.ProcessName, saved.ProcessName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(w.ClassName, saved.ClassName, StringComparison.OrdinalIgnoreCase));
            }

            if (match.Hwnd == IntPtr.Zero) continue;
            usedHandles.Add(match.Hwnd);

            // Clamp target position inside the nearest connected monitor's WorkArea (never covering Taskbar!)
            var targetMon = FindBestMonitorForRect(saved.X, saved.Y, saved.Width, saved.Height, monitors);
            int workX = targetMon.WorkWidth > 0 ? targetMon.WorkX : targetMon.X;
            int workY = targetMon.WorkHeight > 0 ? targetMon.WorkY : targetMon.Y;
            int workW = targetMon.WorkWidth > 0 ? targetMon.WorkWidth : targetMon.Width;
            int workH = targetMon.WorkHeight > 0 ? targetMon.WorkHeight : Math.Max(400, targetMon.Height - 48);

            if (saved.IsMaximized)
            {
                // Move onto target monitor first, then maximize on that monitor
                ShowWindow(match.Hwnd, SW_RESTORE);
                SetWindowPos(match.Hwnd, IntPtr.Zero, workX + 40, workY + 40, Math.Min(900, workW - 80), Math.Min(650, workH - 80), SWP_NOZORDER | SWP_NOACTIVATE);
                ShowWindow(match.Hwnd, SW_MAXIMIZE);
            }
            else
            {
                if (IsZoomed(match.Hwnd))
                {
                    ShowWindow(match.Hwnd, SW_RESTORE);
                }

                int w = Math.Clamp(saved.Width, 240, workW);
                int h = Math.Clamp(saved.Height, 160, workH);
                int x = Math.Clamp(saved.X, workX, Math.Max(workX, workX + workW - w));
                int y = Math.Clamp(saved.Y, workY, Math.Max(workY, workY + workH - h));

                SetWindowPos(match.Hwnd, IntPtr.Zero, x, y, w, h, SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);
            }

            restored++;
        }

        return restored;
    }

    private static bool TryInspectApplicationWindow(
        IntPtr hwnd,
        out string processName,
        out string title,
        out string className,
        out RECT rect,
        out bool isMaximized)
    {
        processName = string.Empty;
        title = string.Empty;
        className = string.Empty;
        rect = default;
        isMaximized = false;

        if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd))
            return false;

        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return false;

        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid == (uint)Environment.ProcessId)
            return false;

        int style = GetWindowLong(hwnd, GWL_STYLE);
        int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);

        if ((style & WS_CHILD) != 0 || (style & WS_VISIBLE) == 0 || (style & WS_THICKFRAME) == 0)
            return false;
        if ((exStyle & WS_EX_TOOLWINDOW) != 0 || (exStyle & WS_EX_NOACTIVATE) != 0)
            return false;
        if (GetWindow(hwnd, GW_OWNER) != IntPtr.Zero && (exStyle & WS_EX_APPWINDOW) == 0)
            return false;

        var clsSb = new StringBuilder(128);
        GetClassName(hwnd, clsSb, clsSb.Capacity);
        className = clsSb.ToString();
        if (IgnoredClasses.Contains(className))
            return false;

        var titleSb = new StringBuilder(256);
        GetWindowText(hwnd, titleSb, titleSb.Capacity);
        title = titleSb.ToString().Trim();
        if (string.IsNullOrWhiteSpace(title))
            return false;

        try
        {
            using var proc = Process.GetProcessById((int)pid);
            processName = proc.ProcessName;
            if (string.Equals(processName, "explorer", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(className, "CabinetWClass", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        catch
        {
            return false;
        }

        if (!GetWindowRect(hwnd, out rect) || rect.Width < 120 || rect.Height < 80)
            return false;

        isMaximized = IsZoomed(hwnd);
        return true;
    }

    private static MonitorInfo FindBestMonitorForRect(int x, int y, int w, int h, List<MonitorInfo> monitors)
    {
        int cx = x + w / 2;
        int cy = y + h / 2;
        foreach (var m in monitors)
        {
            if (cx >= m.X && cx < m.X + m.Width && cy >= m.Y && cy < m.Y + m.Height)
                return m;
        }
        return monitors.FirstOrDefault(m => m.IsPrimary)
               ?? monitors.FirstOrDefault()
               ?? new MonitorInfo { X = 0, Y = 0, Width = 1920, Height = 1080, WorkX = 0, WorkY = 0, WorkWidth = 1920, WorkHeight = 1032 };
    }
}
