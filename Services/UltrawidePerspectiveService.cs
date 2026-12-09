using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Threading;
using MyReDesk.Models;
using MyReDesk.Views;

namespace MyReDesk.Services;

/// <summary>
/// Provides live Ultrawide Side Perspectives: as an eligible application window is dragged
/// into the Left or Right perspective wing of an ultrawide monitor, it smoothly scales down
/// toward the outer edge, and smoothly restores back to 100% original size when moved back
/// toward the center focus zone. The Windows Taskbar and shell UI are strictly excluded and
/// all geometry respects each monitor's WorkArea.
/// </summary>
public sealed class UltrawidePerspectiveService : IDisposable
{
    #region Win32 Constants & P/Invoke

    private const uint EVENT_SYSTEM_MOVESIZESTART = 0x000A;
    private const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;

    private const int WS_CHILD = 0x40000000;
    private const int WS_VISIBLE = 0x10000000;
    private const int WS_THICKFRAME = 0x00040000;

    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_APPWINDOW = 0x00040000;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_ASYNCWINDOWPOS = 0x4000;

    private const uint GA_ROOT = 2;
    private const int GW_OWNER = 4;
    private const int VK_LBUTTON = 0x01;

    private const int MinWindowWidthPx = 300;
    private const int MinWindowHeightPx = 200;
    private const int BezelHysteresisPx = 42;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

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

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int X,
        int Y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    #endregion

    private sealed class TrackedWindowInfo
    {
        public IntPtr Hwnd { get; init; }
        public int BaseWidth { get; set; }
        public int BaseHeight { get; set; }
        public int LastAppliedWidth { get; set; }
        public int LastAppliedHeight { get; set; }
        public double LastAppliedScale { get; set; } = 1.0;
        public bool IsInLeftWing { get; set; }
        public bool IsInRightWing { get; set; }
        public string MonitorDeviceName { get; set; } = string.Empty;
        public DateTime LastUpdatedUtc { get; set; } = DateTime.UtcNow;
        public bool IsCurrentlyScaled => LastAppliedScale < 0.99;
    }

    private static readonly HashSet<string> ExcludedShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Progman",
        "WorkerW",
        "SHELLDLL_DefView",
        "SysListView32",
        "DV2ControlHost",
        "Windows.UI.Core.CoreWindow",
        "XamlExplorerHostIslandWindow",
        "TopLevelWindowForOverflowXamlIsland",
        "NotifyIconOverflowWindow",
        "TaskListThumbnailWnd",
        "MSTaskSwWClass",
        "MSTaskListWClass",
        "TrayNotifyWnd",
        "ReBarWindow32",
        "Shell_InputSwitchTopLevelWindow",
        "MultitaskingViewFrame",
        "ForegroundStaging"
    };

    private readonly DeskManagerService _service;
    private readonly WinEventDelegate _winEventCallback;
    private readonly DispatcherTimer _dragTrackTimer;
    private readonly Dictionary<IntPtr, TrackedWindowInfo> _trackedWindows = new();

    private IntPtr _hookHandle;
    private IntPtr _activeDragHwnd;
    private RECT _dragInitialRect;
    private POINT _dragInitialCursor;
    private double _dragGrabRatioX = 0.5;
    private bool _dragStartedMaximized;
    private bool _dragIsManualBorderResize;
    private bool _dragHasEvaluatedMode;
    private bool _dragDidIssueResize;
    private MonitorInfo? _activePerspectiveMon;

    private PerspectiveGuideWindow? _leftGuideWin;
    private PerspectiveGuideWindow? _rightGuideWin;

    public event Action? ScaledWindowsChanged;

    public UltrawidePerspectiveService(DeskManagerService service)
    {
        _service = service;
        _winEventCallback = OnWinEvent;

        _dragTrackTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _dragTrackTimer.Tick += OnDragTrackTick;

        SyncHookState();
    }

    public int ScaledWindowCount
    {
        get
        {
            PruneClosedWindows();
            return _trackedWindows.Values.Count(w => w.IsCurrentlyScaled);
        }
    }

    public void SyncHookState()
    {
        if (_service.State.Perspective.Enabled)
        {
            EnsureHookInstalled();
        }
        else
        {
            EndActiveDragSession(applyDropFinalize: false);
            UninstallHook();
            RestoreAllScaledWindows();
        }
    }

    public List<MonitorInfo> GetActivePerspectiveMonitors(List<MonitorInfo>? allMonitors = null)
    {
        allMonitors ??= DesktopInterop.GetMonitors();
        var cfg = _service.State.Perspective;

        if (string.Equals(cfg.MonitorMode, "SpecificMonitor", StringComparison.OrdinalIgnoreCase))
        {
            MonitorInfo? match = null;
            if (!string.IsNullOrWhiteSpace(cfg.TargetMonitorStableId))
            {
                match = allMonitors.FirstOrDefault(m =>
                    string.Equals(m.StableId, cfg.TargetMonitorStableId, StringComparison.OrdinalIgnoreCase));
            }
            match ??= allMonitors.FirstOrDefault(m =>
                !string.IsNullOrWhiteSpace(cfg.TargetMonitorDeviceName) &&
                string.Equals(m.DeviceName, cfg.TargetMonitorDeviceName, StringComparison.OrdinalIgnoreCase));
            match ??= allMonitors.FirstOrDefault(m => IsUltrawideMonitor(m))
                      ?? allMonitors.FirstOrDefault(m => m.IsPrimary);

            return match != null ? new List<MonitorInfo> { match } : new List<MonitorInfo>();
        }

        // Default: Auto-detect ultrawide monitors ONLY (aspect ratio >= 1.98, e.g. 21:9 3440x1440, 32:9 5120x1440).
        // When undocked on a standard 16:9 / 16:10 display, returns empty (automatic standby) unless user selects SpecificMonitor.
        return allMonitors.Where(IsUltrawideMonitor).ToList();
    }

    public static bool IsUltrawideMonitor(MonitorInfo mon)
    {
        if (mon.Height <= 0) return false;
        double aspect = (double)mon.Width / mon.Height;
        return aspect >= 1.98;
    }

    public int RestoreAllScaledWindows()
    {
        PruneClosedWindows();
        int restored = 0;
        var monitors = DesktopInterop.GetMonitors();

        foreach (var tracked in _trackedWindows.Values.ToList())
        {
            if (!tracked.IsCurrentlyScaled) continue;
            if (!IsWindow(tracked.Hwnd) || IsIconic(tracked.Hwnd) || IsZoomed(tracked.Hwnd))
            {
                tracked.LastAppliedScale = 1.0;
                continue;
            }

            if (GetWindowRect(tracked.Hwnd, out RECT cur))
            {
                var mon = FindMonitorContainingPoint(cur.Left + cur.Width / 2, cur.Top + 24, monitors);
                var (workX, workY, workW, workH) = GetMonitorSafeWorkArea(mon);

                int targetW = Math.Min(tracked.BaseWidth, workW);
                int targetH = Math.Min(tracked.BaseHeight, workH);
                int targetX = Math.Clamp(cur.Left, workX, Math.Max(workX, workX + workW - targetW));
                int targetY = Math.Clamp(cur.Top, workY, Math.Max(workY, workY + workH - targetH));

                SetWindowPos(
                    tracked.Hwnd,
                    IntPtr.Zero,
                    targetX,
                    targetY,
                    targetW,
                    targetH,
                    SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);

                tracked.LastAppliedScale = 1.0;
                tracked.LastAppliedWidth = targetW;
                tracked.LastAppliedHeight = targetH;
                restored++;
            }
        }

        ScaledWindowsChanged?.Invoke();
        return restored;
    }

    private void EnsureHookInstalled()
    {
        if (_hookHandle != IntPtr.Zero) return;
        _hookHandle = SetWinEventHook(
            EVENT_SYSTEM_MOVESIZESTART,
            EVENT_SYSTEM_MOVESIZEEND,
            IntPtr.Zero,
            _winEventCallback,
            0,
            0,
            WINEVENT_OUTOFCONTEXT);
    }

    private void UninstallHook()
    {
        if (_hookHandle != IntPtr.Zero)
        {
            UnhookWinEvent(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (idObject != 0 || idChild != 0 || hwnd == IntPtr.Zero)
            return;

        if (!_service.State.Perspective.Enabled)
            return;

        if (eventType == EVENT_SYSTEM_MOVESIZESTART)
        {
            BeginDragSession(hwnd);
        }
        else if (eventType == EVENT_SYSTEM_MOVESIZEEND)
        {
            if (hwnd == _activeDragHwnd)
            {
                EndActiveDragSession(applyDropFinalize: true);
            }
        }
    }

    private void BeginDragSession(IntPtr hwnd)
    {
        IntPtr rootHwnd = GetAncestor(hwnd, GA_ROOT);
        if (rootHwnd == IntPtr.Zero) rootHwnd = hwnd;

        if (!IsEligibleApplicationWindow(rootHwnd))
            return;

        if (!GetWindowRect(rootHwnd, out RECT rect) || !GetCursorPos(out POINT cursor))
            return;

        _activeDragHwnd = rootHwnd;
        _dragInitialRect = rect;
        _dragInitialCursor = cursor;
        _dragStartedMaximized = IsZoomed(rootHwnd);
        _dragHasEvaluatedMode = false;
        _dragDidIssueResize = false;
        _activePerspectiveMon = null;

        // Detect obvious border/corner resize grab right at mouse-down
        _dragIsManualBorderResize = !_dragStartedMaximized && IsCursorOnResizeBorder(cursor, rect);

        if (rect.Width > 0)
        {
            _dragGrabRatioX = Math.Clamp((double)(cursor.X - rect.Left) / rect.Width, 0.05, 0.95);
        }
        else
        {
            _dragGrabRatioX = 0.5;
        }

        if (!_dragStartedMaximized && !_dragIsManualBorderResize)
        {
            EnsureBaseSizeRecorded(rootHwnd, rect);
        }

        _dragTrackTimer.Start();
    }

    private void OnDragTrackTick(object? sender, EventArgs e)
    {
        if (_activeDragHwnd == IntPtr.Zero || !_service.State.Perspective.Enabled)
        {
            EndActiveDragSession(applyDropFinalize: false);
            return;
        }

        if (!IsWindow(_activeDragHwnd) || !IsWindowVisible(_activeDragHwnd) || IsIconic(_activeDragHwnd))
        {
            EndActiveDragSession(applyDropFinalize: false);
            return;
        }

        // Safety guard in case an app swallows EVENT_SYSTEM_MOVESIZEEND
        bool leftMouseDown = (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
        if (!leftMouseDown)
        {
            EndActiveDragSession(applyDropFinalize: true);
            return;
        }

        if (!GetWindowRect(_activeDragHwnd, out RECT curRect) || !GetCursorPos(out POINT cursor))
            return;

        // If the window started maximized, wait until dragging un-maximizes it before capturing its restored base size
        if (_dragStartedMaximized)
        {
            if (IsZoomed(_activeDragHwnd))
            {
                HideGuideWindows();
                return;
            }

            _dragStartedMaximized = false;
            _dragInitialRect = curRect;
            if (curRect.Width > 0)
            {
                _dragGrabRatioX = Math.Clamp((double)(cursor.X - curRect.Left) / curRect.Width, 0.05, 0.95);
            }
            // If this window was previously scaled by Side Perspectives before being maximized, keep its true 100% BaseWidth/BaseHeight!
            bool alreadyTrackedScaled = _trackedWindows.TryGetValue(_activeDragHwnd, out var prev) && prev.IsCurrentlyScaled;
            EnsureBaseSizeRecorded(_activeDragHwnd, curRect, forceOverwriteBase: !alreadyTrackedScaled);
        }

        // Distinguish window MOVE vs manual border RESIZE on the first frame of movement
        if (!_dragHasEvaluatedMode && !_dragDidIssueResize)
        {
            int dX = Math.Abs(curRect.Left - _dragInitialRect.Left);
            int dY = Math.Abs(curRect.Top - _dragInitialRect.Top);
            int dW = Math.Abs(curRect.Width - _dragInitialRect.Width);
            int dH = Math.Abs(curRect.Height - _dragInitialRect.Height);

            if (dW > 2 || dH > 2)
            {
                // Width or height changed before DesktopOrg resized anything -> user is manually resizing a border!
                if (dX == 0 && dY == 0 || (dW > dX + 2) || (dH > dY + 2))
                {
                    _dragIsManualBorderResize = true;
                }
                _dragHasEvaluatedMode = true;
            }
            else if (dX > 3 || dY > 3)
            {
                _dragHasEvaluatedMode = true;
            }
        }

        if (_dragIsManualBorderResize)
        {
            HideGuideWindows();
            return;
        }

        if (!_trackedWindows.TryGetValue(_activeDragHwnd, out var tracked))
        {
            tracked = EnsureBaseSizeRecorded(_activeDragHwnd, curRect);
        }

        var allMonitors = DesktopInterop.GetMonitors();
        var perspectiveMonitors = GetActivePerspectiveMonitors(allMonitors);
        var activePMon = ResolvePerspectiveMonitorForCursor(cursor, perspectiveMonitors);

        double targetScale = 1.0;
        bool inLeftWing = false;
        bool inRightWing = false;

        if (activePMon != null)
        {
            _activePerspectiveMon = activePMon;
            (targetScale, inLeftWing, inRightWing) = ComputePerspectiveScaleForCursor(cursor.X, activePMon);
            UpdateGuideWindows(activePMon, targetScale, inLeftWing, inRightWing);
        }
        else
        {
            _activePerspectiveMon = null;
            HideGuideWindows();
        }

        var hostMon = activePMon ?? FindMonitorContainingPoint(cursor.X, cursor.Y, allMonitors);
        var (_, _, workW, workH) = GetMonitorSafeWorkArea(hostMon);

        int targetW = Math.Clamp((int)Math.Round(tracked.BaseWidth * targetScale), MinWindowWidthPx, workW);
        int targetH = Math.Clamp((int)Math.Round(tracked.BaseHeight * targetScale), MinWindowHeightPx, workH);

        if (Math.Abs(curRect.Width - targetW) >= 3 || Math.Abs(curRect.Height - targetH) >= 3)
        {
            _dragDidIssueResize = true;
            SetWindowPos(
                _activeDragHwnd,
                IntPtr.Zero,
                0,
                0,
                targetW,
                targetH,
                SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);

            tracked.LastAppliedWidth = targetW;
            tracked.LastAppliedHeight = targetH;
            tracked.LastAppliedScale = targetScale;
        }
        else
        {
            tracked.LastAppliedScale = targetScale;
        }
    }

    private void EndActiveDragSession(bool applyDropFinalize)
    {
        _dragTrackTimer.Stop();
        HideGuideWindows();

        IntPtr hwnd = _activeDragHwnd;
        var pMon = _activePerspectiveMon;
        bool wasManualResize = _dragIsManualBorderResize;
        double grabRatioX = _dragGrabRatioX;

        _activeDragHwnd = IntPtr.Zero;
        _activePerspectiveMon = null;
        _dragIsManualBorderResize = false;

        if (!applyDropFinalize || hwnd == IntPtr.Zero || !IsWindow(hwnd))
            return;

        if (!GetWindowRect(hwnd, out RECT endRect))
            return;

        // If user manually resized the window border, learn their new preferred base dimensions!
        if (wasManualResize)
        {
            if (_trackedWindows.TryGetValue(hwnd, out var existing) && existing.LastAppliedScale < 0.99)
            {
                existing.BaseWidth = Math.Max(MinWindowWidthPx, (int)Math.Round(endRect.Width / existing.LastAppliedScale));
                existing.BaseHeight = Math.Max(MinWindowHeightPx, (int)Math.Round(endRect.Height / existing.LastAppliedScale));
                existing.LastAppliedWidth = endRect.Width;
                existing.LastAppliedHeight = endRect.Height;
            }
            else
            {
                _trackedWindows[hwnd] = new TrackedWindowInfo
                {
                    Hwnd = hwnd,
                    BaseWidth = Math.Max(MinWindowWidthPx, endRect.Width),
                    BaseHeight = Math.Max(MinWindowHeightPx, endRect.Height),
                    LastAppliedWidth = endRect.Width,
                    LastAppliedHeight = endRect.Height,
                    LastAppliedScale = 1.0
                };
            }
            return;
        }

        if (!_trackedWindows.TryGetValue(hwnd, out var tracked))
            return;

        if (pMon != null && GetCursorPos(out POINT dropCursor))
        {
            // Never interfere if the user dragged to the top edge of the monitor to Aero-Snap Maximize to full screen!
            bool droppedAtTopMaximizeEdge = dropCursor.Y <= pMon.Y + 14;
            var (dropScale, inLeft, inRight) = ComputePerspectiveScaleForCursor(dropCursor.X, pMon);
            if (!droppedAtTopMaximizeEdge && (inLeft || inRight) && dropScale < 0.985 && !IsZoomed(hwnd))
            {
                var (workX, workY, workW, workH) = GetMonitorSafeWorkArea(pMon);
                int finalW = Math.Clamp((int)Math.Round(tracked.BaseWidth * dropScale), MinWindowWidthPx, workW);
                int finalH = Math.Clamp((int)Math.Round(tracked.BaseHeight * dropScale), MinWindowHeightPx, workH);

                int finalX = endRect.Left;
                int finalY = endRect.Top;

                // Keep the shrunk window anchored near the drop cursor if shrinking pulled its right edge away from the cursor
                if (dropCursor.X < finalX || dropCursor.X > finalX + finalW)
                {
                    finalX = dropCursor.X - (int)Math.Round(grabRatioX * finalW);
                }

                if (_service.State.Perspective.ClampToWorkAreaOnDrop)
                {
                    // Never allow the dropped window to cover the Windows Taskbar or bleed off the ultrawide bezel
                    finalX = Math.Clamp(finalX, workX + 4, Math.Max(workX + 4, workX + workW - finalW - 4));
                    finalY = Math.Clamp(finalY, workY + 2, Math.Max(workY + 2, workY + workH - finalH - 2));
                }

                SetWindowPos(
                    hwnd,
                    IntPtr.Zero,
                    finalX,
                    finalY,
                    finalW,
                    finalH,
                    SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);

                tracked.LastAppliedWidth = finalW;
                tracked.LastAppliedHeight = finalH;
                tracked.LastAppliedScale = dropScale;
                tracked.IsInLeftWing = inLeft;
                tracked.IsInRightWing = inRight;
                tracked.MonitorDeviceName = pMon.DeviceName;
                tracked.LastUpdatedUtc = DateTime.UtcNow;

                if (_service.State.Perspective.AutoStackSideWingWindows)
                {
                    StackWingWindowsVertically(pMon, inLeft);
                }
                else
                {
                    // Re-enforce 65ms later in case Windows 11 Edge-Snap briefly stretched the window to half-screen height on mouse-up
                    _ = ReEnforcePerspectiveDropAfterSnapAsync(hwnd, finalX, finalY, finalW, finalH, workH);
                }
            }
            else if (!inLeft && !inRight)
            {
                tracked.IsInLeftWing = false;
                tracked.IsInRightWing = false;
                tracked.LastUpdatedUtc = DateTime.UtcNow;
            }
        }

        ScaledWindowsChanged?.Invoke();
    }

    private void StackWingWindowsVertically(MonitorInfo mon, bool leftWing)
    {
        PruneClosedWindows();
        var wingWindows = _trackedWindows.Values
            .Where(w => w.IsCurrentlyScaled &&
                        (leftWing ? w.IsInLeftWing : w.IsInRightWing) &&
                        string.Equals(w.MonitorDeviceName, mon.DeviceName, StringComparison.OrdinalIgnoreCase) &&
                        IsWindow(w.Hwnd) && IsWindowVisible(w.Hwnd) && !IsIconic(w.Hwnd) && !IsZoomed(w.Hwnd))
            .Select(w =>
            {
                GetWindowRect(w.Hwnd, out RECT r);
                return (Tracked: w, Rect: r);
            })
            .OrderBy(x => x.Rect.Top)
            .ToList();

        if (wingWindows.Count < 2)
        {
            if (wingWindows.Count == 1)
            {
                var single = wingWindows[0];
                var (_, _, _, wh) = GetMonitorSafeWorkArea(mon);
                _ = ReEnforcePerspectiveDropAfterSnapAsync(single.Tracked.Hwnd, single.Rect.Left, single.Rect.Top, single.Tracked.LastAppliedWidth, single.Tracked.LastAppliedHeight, wh);
            }
            return;
        }

        var (workX, workY, workW, workH) = GetMonitorSafeWorkArea(mon);
        const int gapPx = 6;
        int count = wingWindows.Count;
        int slotHeight = Math.Max(MinWindowHeightPx, (workH - gapPx * (count + 1)) / count);

        for (int i = 0; i < count; i++)
        {
            var entry = wingWindows[i];
            int targetW = Math.Clamp(entry.Tracked.LastAppliedWidth, MinWindowWidthPx, workW);
            int targetH = Math.Clamp(Math.Min(entry.Tracked.LastAppliedHeight, slotHeight), MinWindowHeightPx, slotHeight);
            int targetY = workY + gapPx + i * (slotHeight + gapPx);
            int targetX = leftWing
                ? Math.Clamp(entry.Rect.Left, workX + 4, Math.Max(workX + 4, workX + workW / 2 - targetW))
                : Math.Clamp(entry.Rect.Left, workX + workW / 2, Math.Max(workX + 4, workX + workW - targetW - 4));

            SetWindowPos(
                entry.Tracked.Hwnd,
                IntPtr.Zero,
                targetX,
                targetY,
                targetW,
                targetH,
                SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);

            entry.Tracked.LastAppliedHeight = targetH;
            _ = ReEnforcePerspectiveDropAfterSnapAsync(entry.Tracked.Hwnd, targetX, targetY, targetW, targetH, workH);
        }
    }

    /// <summary>
    /// Enhancement 1: Promotes the active (or most recent) scaled Side Wing window to 100% size
    /// in the Center Focus Zone, and parks the current Center window into its vacated Side Wing slot!
    /// </summary>
    public bool SwapActiveWingWindowWithCenter()
    {
        PruneClosedWindows();
        var scaledCandidates = _trackedWindows.Values
            .Where(w => w.IsCurrentlyScaled && IsWindow(w.Hwnd) && IsWindowVisible(w.Hwnd) && !IsIconic(w.Hwnd))
            .OrderByDescending(w => w.LastUpdatedUtc)
            .ToList();

        if (scaledCandidates.Count == 0)
            return false;

        IntPtr fg = GetForegroundWindow();
        var wingWin = scaledCandidates.FirstOrDefault(w => w.Hwnd == fg) ?? scaledCandidates[0];
        if (!GetWindowRect(wingWin.Hwnd, out RECT wingRect))
            return false;

        var allMonitors = DesktopInterop.GetMonitors();
        var pMonitors = GetActivePerspectiveMonitors(allMonitors);
        var mon = allMonitors.FirstOrDefault(m => string.Equals(m.DeviceName, wingWin.MonitorDeviceName, StringComparison.OrdinalIgnoreCase))
                  ?? pMonitors.FirstOrDefault()
                  ?? FindMonitorContainingPoint(wingRect.Left + wingRect.Width / 2, wingRect.Top + 24, allMonitors);

        var (workX, workY, workW, workH) = GetMonitorSafeWorkArea(mon);
        double wingScale = wingWin.LastAppliedScale;
        bool wasLeft = wingWin.IsInLeftWing;

        // Check if foreground window is a different eligible unscaled window in the Center Focus Zone of the same monitor
        if (fg != IntPtr.Zero && fg != wingWin.Hwnd && IsEligibleApplicationWindow(fg) && !IsZoomed(fg) && GetWindowRect(fg, out RECT fgRect))
        {
            int fgCenterX = fgRect.Left + fgRect.Width / 2;
            double zoneFrac = Math.Clamp(_service.State.Perspective.SideZoneWidthPercent, 10, 48) / 100.0;
            int zonePx = (int)(workW * zoneFrac);
            if (fgCenterX >= workX + zonePx && fgCenterX <= workX + workW - zonePx)
            {
                var centerTracked = EnsureBaseSizeRecorded(fg, fgRect);
                int parkW = Math.Clamp((int)Math.Round(centerTracked.BaseWidth * wingScale), MinWindowWidthPx, workW);
                int parkH = Math.Clamp((int)Math.Round(centerTracked.BaseHeight * wingScale), MinWindowHeightPx, workH);
                int parkX = wasLeft ? workX + 8 : Math.Max(workX + 8, workX + workW - parkW - 8);
                int parkY = Math.Clamp(wingRect.Top, workY + 4, Math.Max(workY + 4, workY + workH - parkH - 4));

                SetWindowPos(fg, IntPtr.Zero, parkX, parkY, parkW, parkH, SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);
                centerTracked.LastAppliedWidth = parkW;
                centerTracked.LastAppliedHeight = parkH;
                centerTracked.LastAppliedScale = wingScale;
                centerTracked.IsInLeftWing = wasLeft;
                centerTracked.IsInRightWing = !wasLeft;
                centerTracked.MonitorDeviceName = mon.DeviceName;
                centerTracked.LastUpdatedUtc = DateTime.UtcNow;
            }
        }

        // Promote wingWin to 100% size centered in the monitor's WorkArea
        int promoteW = Math.Min(wingWin.BaseWidth, workW - 24);
        int promoteH = Math.Min(wingWin.BaseHeight, workH - 24);
        int promoteX = workX + (workW - promoteW) / 2;
        int promoteY = workY + (workH - promoteH) / 2;

        SetWindowPos(wingWin.Hwnd, IntPtr.Zero, promoteX, promoteY, promoteW, promoteH, SWP_NOZORDER | SWP_ASYNCWINDOWPOS);
        SetForegroundWindow(wingWin.Hwnd);

        wingWin.LastAppliedWidth = promoteW;
        wingWin.LastAppliedHeight = promoteH;
        wingWin.LastAppliedScale = 1.0;
        wingWin.IsInLeftWing = false;
        wingWin.IsInRightWing = false;
        wingWin.LastUpdatedUtc = DateTime.UtcNow;

        ScaledWindowsChanged?.Invoke();
        return true;
    }

    private static async Task ReEnforcePerspectiveDropAfterSnapAsync(
        IntPtr hwnd,
        int expectedX,
        int expectedY,
        int expectedW,
        int expectedH,
        int monitorWorkH)
    {
        await Task.Delay(65);
        if (!IsWindow(hwnd) || IsIconic(hwnd) || IsZoomed(hwnd))
            return;

        if (GetWindowRect(hwnd, out RECT afterRect))
        {
            // If Windows Aero Snap stretched height to ~100% of WorkHeight right after mouse release at the left/right bezel, restore perspective rect
            bool aeroEdgeSnapped = afterRect.Height >= monitorWorkH - 24 && expectedH < monitorWorkH - 60;
            if (aeroEdgeSnapped || Math.Abs(afterRect.Width - expectedW) > 20)
            {
                SetWindowPos(
                    hwnd,
                    IntPtr.Zero,
                    expectedX,
                    expectedY,
                    expectedW,
                    expectedH,
                    SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);
            }
        }
    }

    private (double Scale, bool InLeftWing, bool InRightWing) ComputePerspectiveScaleForCursor(int cursorX, MonitorInfo mon)
    {
        var cfg = _service.State.Perspective;
        double zoneFrac = Math.Clamp(cfg.SideZoneWidthPercent, 10, 48) / 100.0;
        double minScale = Math.Clamp(cfg.MinScalePercent, 20, 90) / 100.0;

        var (workX, _, workW, _) = GetMonitorSafeWorkArea(mon);
        double zoneWidthPx = Math.Max(120.0, workW * zoneFrac);

        double leftHorizonX = workX + zoneWidthPx;
        double rightHorizonX = workX + workW - zoneWidthPx;

        double t = 0.0;
        bool inLeft = false;
        bool inRight = false;

        if (cursorX < leftHorizonX)
        {
            inLeft = true;
            t = Math.Clamp((leftHorizonX - cursorX) / zoneWidthPx, 0.0, 1.0);
        }
        else if (cursorX > rightHorizonX)
        {
            inRight = true;
            t = Math.Clamp((cursorX - rightHorizonX) / zoneWidthPx, 0.0, 1.0);
        }

        if (t <= 0.0)
            return (1.0, false, false);

        double curvedT = cfg.CurveMode switch
        {
            "Linear" => t,
            "SteepEdge" => t * t,
            _ => t * t * (3.0 - 2.0 * t) // Smoothstep (Ease-In-Out)
        };

        double scale = 1.0 - curvedT * (1.0 - minScale);
        return (Math.Clamp(scale, minScale, 1.0), inLeft, inRight);
    }

    private MonitorInfo? ResolvePerspectiveMonitorForCursor(POINT cursor, List<MonitorInfo> perspectiveMonitors)
    {
        if (perspectiveMonitors.Count == 0) return null;

        // Exact bounds match first
        foreach (var mon in perspectiveMonitors)
        {
            if (cursor.X >= mon.X && cursor.X < mon.X + mon.Width &&
                cursor.Y >= mon.Y && cursor.Y < mon.Y + mon.Height)
            {
                return mon;
            }
        }

        // Bezel hysteresis when already dragging on a perspective monitor so pushing right to the edge holds MinScale smoothly
        if (_activePerspectiveMon != null &&
            perspectiveMonitors.Any(m => string.Equals(m.DeviceName, _activePerspectiveMon.DeviceName, StringComparison.OrdinalIgnoreCase)))
        {
            var m = _activePerspectiveMon;
            if (cursor.X >= m.X - BezelHysteresisPx && cursor.X <= m.X + m.Width + BezelHysteresisPx &&
                cursor.Y >= m.Y - BezelHysteresisPx && cursor.Y <= m.Y + m.Height + BezelHysteresisPx)
            {
                return m;
            }
        }

        return null;
    }

    private void UpdateGuideWindows(MonitorInfo mon, double currentScale, bool inLeftWing, bool inRightWing)
    {
        var cfg = _service.State.Perspective;
        if (!cfg.ShowGuidesWhileDragging)
        {
            HideGuideWindows();
            return;
        }

        // Strictly use WorkArea so guides NEVER cover or overlap the Windows Taskbar!
        var (workX, workY, workW, workH) = GetMonitorSafeWorkArea(mon);
        int zoneWidthPx = Math.Max(120, (int)Math.Round(workW * (Math.Clamp(cfg.SideZoneWidthPercent, 10, 48) / 100.0)));
        int scalePct = (int)Math.Round(currentScale * 100.0);
        int minPct = Math.Clamp(cfg.MinScalePercent, 20, 90);

        _leftGuideWin ??= new PerspectiveGuideWindow(isLeftWing: true);
        _rightGuideWin ??= new PerspectiveGuideWindow(isLeftWing: false);

        _leftGuideWin.ShowAtPhysicalWorkBounds(
            workX,
            workY,
            zoneWidthPx,
            workH,
            isActiveWing: inLeftWing,
            currentScalePercent: scalePct,
            minScalePercent: minPct);

        _rightGuideWin.ShowAtPhysicalWorkBounds(
            workX + workW - zoneWidthPx,
            workY,
            zoneWidthPx,
            workH,
            isActiveWing: inRightWing,
            currentScalePercent: scalePct,
            minScalePercent: minPct);
    }

    private void HideGuideWindows()
    {
        if (_leftGuideWin is { IsVisible: true })
            _leftGuideWin.Hide();
        if (_rightGuideWin is { IsVisible: true })
            _rightGuideWin.Hide();
    }

    private TrackedWindowInfo EnsureBaseSizeRecorded(IntPtr hwnd, RECT currentRect, bool forceOverwriteBase = false)
    {
        int curW = Math.Max(MinWindowWidthPx, currentRect.Width);
        int curH = Math.Max(MinWindowHeightPx, currentRect.Height);

        if (!forceOverwriteBase && _trackedWindows.TryGetValue(hwnd, out var existing))
        {
            if (existing.IsCurrentlyScaled)
            {
                // Check if user resized the window outside of a drag (e.g. programmatically)
                if (Math.Abs(curW - existing.LastAppliedWidth) > 36 ||
                    Math.Abs(curH - existing.LastAppliedHeight) > 36)
                {
                    existing.BaseWidth = Math.Max(MinWindowWidthPx, (int)Math.Round(curW / existing.LastAppliedScale));
                    existing.BaseHeight = Math.Max(MinWindowHeightPx, (int)Math.Round(curH / existing.LastAppliedScale));
                    existing.LastAppliedWidth = curW;
                    existing.LastAppliedHeight = curH;
                }
            }
            else
            {
                existing.BaseWidth = curW;
                existing.BaseHeight = curH;
                existing.LastAppliedWidth = curW;
                existing.LastAppliedHeight = curH;
                existing.LastAppliedScale = 1.0;
            }
            return existing;
        }

        var created = new TrackedWindowInfo
        {
            Hwnd = hwnd,
            BaseWidth = curW,
            BaseHeight = curH,
            LastAppliedWidth = curW,
            LastAppliedHeight = curH,
            LastAppliedScale = 1.0
        };
        _trackedWindows[hwnd] = created;
        return created;
    }

    private static bool IsEligibleApplicationWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || !IsWindowVisible(hwnd) || IsIconic(hwnd))
            return false;

        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0)
            return false;

        if (pid == (uint)Environment.ProcessId)
        {
            // Inside our own process, only allow MainWindow (never touch Gray Box or Perspective Guide overlays)
            var mainWin = System.Windows.Application.Current?.MainWindow;
            IntPtr mainHwnd = mainWin != null ? new System.Windows.Interop.WindowInteropHelper(mainWin).Handle : IntPtr.Zero;
            if (mainHwnd == IntPtr.Zero || hwnd != mainHwnd)
                return false;
        }

        int style = GetWindowLong(hwnd, GWL_STYLE);
        int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);

        // Must be a top-level resizable window (not a child window, not a tool/noactivate overlay)
        if ((style & WS_CHILD) != 0 || (style & WS_VISIBLE) == 0 || (style & WS_THICKFRAME) == 0)
            return false;

        if ((exStyle & WS_EX_TOOLWINDOW) != 0 || (exStyle & WS_EX_NOACTIVATE) != 0)
            return false;

        // Owned secondary dialogs without WS_EX_APPWINDOW are skipped
        if (GetWindow(hwnd, GW_OWNER) != IntPtr.Zero && (exStyle & WS_EX_APPWINDOW) == 0)
            return false;

        var classSb = new StringBuilder(128);
        GetClassName(hwnd, classSb, classSb.Capacity);
        string className = classSb.ToString();

        // Strictly never touch Windows Taskbar, Desktop, Start Menu, System Tray, or Shell islands
        if (ExcludedShellClasses.Contains(className))
            return false;

        // Extra Taskbar/Shell protection: if owned by explorer.exe, ONLY allow CabinetWClass (File Explorer folder windows)
        try
        {
            using var proc = Process.GetProcessById((int)pid);
            if (string.Equals(proc.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(className, "CabinetWClass", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        catch
        {
            // Ignore process query errors
        }

        return true;
    }

    private static bool IsCursorOnResizeBorder(POINT cursor, RECT rect)
    {
        const int borderGripPx = 10;
        const int topResizeGripPx = 5;

        bool nearLeft = Math.Abs(cursor.X - rect.Left) <= borderGripPx;
        bool nearRight = Math.Abs(cursor.X - rect.Right) <= borderGripPx;
        bool nearBottom = Math.Abs(cursor.Y - rect.Bottom) <= borderGripPx;
        bool nearTopEdge = Math.Abs(cursor.Y - rect.Top) <= topResizeGripPx;

        return nearLeft || nearRight || nearBottom || nearTopEdge;
    }

    private static (int WorkX, int WorkY, int WorkW, int WorkH) GetMonitorSafeWorkArea(MonitorInfo mon)
    {
        int wx = mon.WorkWidth > 0 ? mon.WorkX : mon.X;
        int wy = mon.WorkHeight > 0 ? mon.WorkY : mon.Y;
        int ww = mon.WorkWidth > 0 ? mon.WorkWidth : mon.Width;
        int wh = mon.WorkHeight > 0 ? mon.WorkHeight : Math.Max(400, mon.Height - 48);
        return (wx, wy, ww, wh);
    }

    private static MonitorInfo FindMonitorContainingPoint(int x, int y, List<MonitorInfo> monitors)
    {
        foreach (var m in monitors)
        {
            if (x >= m.X && x < m.X + m.Width && y >= m.Y && y < m.Y + m.Height)
                return m;
        }
        return monitors.FirstOrDefault(m => m.IsPrimary)
               ?? monitors.FirstOrDefault()
               ?? new MonitorInfo { X = 0, Y = 0, Width = 1920, Height = 1080, WorkX = 0, WorkY = 0, WorkWidth = 1920, WorkHeight = 1032 };
    }

    private void PruneClosedWindows()
    {
        var dead = _trackedWindows.Keys.Where(h => !IsWindow(h)).ToList();
        foreach (var h in dead)
            _trackedWindows.Remove(h);
    }

    public void Dispose()
    {
        EndActiveDragSession(applyDropFinalize: false);
        UninstallHook();
        RestoreAllScaledWindows();

        _leftGuideWin?.Close();
        _rightGuideWin?.Close();
        _leftGuideWin = null;
        _rightGuideWin = null;
    }
}
