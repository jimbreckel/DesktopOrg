using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using MyReDesk.Models;
using MyReDesk.Services;
using MyReDesk.Views;
using Forms = System.Windows.Forms;

namespace MyReDesk;

public partial class App : System.Windows.Application
{
    public static bool IsExitingApplication { get; private set; }

    private const string SingleInstanceMutexName = "Local\\DesktopOrg_SingleInstance_Mutex_v2";
    private const string ShowWindowEventName = "Local\\DesktopOrg_ShowWindow_Event_v2";
    private const string PopupMenuEventName = "Local\\DesktopOrg_PopupMenu_Event_v2";

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _showWindowEvent;
    private EventWaitHandle? _popupMenuEvent;
    private Forms.Form? _popupHostForm;
    private Forms.ContextMenuStrip? _activePopupMenu;
    private DeskManagerService _service = null!;
    private DesktopNativeHook? _desktopHook;
    private UltrawidePerspectiveService? _perspectiveService;
    private GlobalHotkeyService? _hotkeyService;
    private SpotlightSearchWindow? _spotlightWindow;
    private MainWindow _mainWindow = null!;
    private Forms.NotifyIcon? _trayIcon;
    private readonly Dictionary<string, DeskZoneWindow> _zoneWindows = new();
    private LaptopDrawerBarWindow? _laptopDrawerWindow;
    private System.Windows.Threading.DispatcherTimer? _keepAliveOverlayTimer;
    private System.Windows.Threading.DispatcherTimer? _displaySettleTimer;
    private string _lastVirtualDesktopId = string.Empty;
    private bool _isCheckingForUpdate;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string popupSpecFile = System.IO.Path.Combine(DeskManagerService.AppDataFolder, "popup_request.txt");

        // 1. Handle "--launch <target>" or "--popup <spec>" invoked from the Windows Desktop Right-Click Context Menu
        string? requestedPopupSpec = null;
        for (int i = 0; i < e.Args.Length; i++)
        {
            if (string.Equals(e.Args[i], "--launch", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                string launchTarget = string.Join(" ", e.Args.Skip(i + 1));
                DesktopInterop.LaunchTarget(launchTarget);
                Shutdown();
                return;
            }
            if (string.Equals(e.Args[i], "--popup", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                requestedPopupSpec = e.Args[i + 1];
            }
        }

        string triggerFile = System.IO.Path.Combine(DeskManagerService.AppDataFolder, "organize_now.trigger");
        string togglePerspectiveFile = System.IO.Path.Combine(DeskManagerService.AppDataFolder, "toggle_perspective.trigger");
        bool isOrganizeArg = e.Args.Any(a =>
            a.Equals("--organize", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--apply", StringComparison.OrdinalIgnoreCase));
        bool isTogglePerspectiveArg = e.Args.Any(a =>
            a.Equals("--toggle-perspective", StringComparison.OrdinalIgnoreCase));

        string currentExePath = Environment.ProcessPath ?? string.Empty;
        string currentExeName = System.IO.Path.GetFileNameWithoutExtension(currentExePath);
        bool isFromUpdater = e.Args.Any(a => a.Equals("--from-updater", StringComparison.OrdinalIgnoreCase));
        bool isTrayInstall = e.Args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
        bool isInstallMode = e.Args.Any(a => a.Equals("--install", StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(currentExeName) &&
             (currentExeName.Contains("Setup", StringComparison.OrdinalIgnoreCase) ||
              currentExeName.Contains("Install", StringComparison.OrdinalIgnoreCase)) &&
             !string.Equals(System.IO.Path.GetFullPath(currentExePath), System.IO.Path.GetFullPath(DeskManagerService.InstalledExePath), StringComparison.OrdinalIgnoreCase));

        if (isInstallMode)
        {
            try
            {
                int currentPid = Environment.ProcessId;
                foreach (var proc in System.Diagnostics.Process.GetProcessesByName("DesktopOrg")
                             .Concat(System.Diagnostics.Process.GetProcessesByName("MyReDesk")))
                {
                    if (proc.Id != currentPid)
                    {
                        try
                        {
                            if (!proc.WaitForExit(1200))
                            {
                                proc.Kill();
                                proc.WaitForExit(1500);
                            }
                        }
                        catch
                        {
                            // Ignore
                        }
                    }
                }

                var installerService = new DeskManagerService();
                if (!isFromUpdater)
                {
                    installerService.State.RunAtWindowsStartup = true;
                    installerService.State.UseDesktopContextMenu = true;
                }
                if (installerService.InstallToLocalPrograms(out _))
                {
                    if (!isFromUpdater)
                    {
                        installerService.SetRunAtStartup(true);
                        DesktopNativeHook.SetDesktopContextMenuEnabled(true, installerService);
                    }
                    string relaunchArgs = isFromUpdater
                        ? (isTrayInstall ? "--tray --updated" : "--updated")
                        : string.Empty;
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = DeskManagerService.InstalledExePath,
                        Arguments = relaunchArgs,
                        WorkingDirectory = DeskManagerService.InstalledProgramFolder,
                        UseShellExecute = true
                    });
                    Shutdown();
                    return;
                }
            }
            catch
            {
                // Fall through to normal launch if self-install encounters an error
            }
        }

        _singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out bool isNewInstance);
        if (!isNewInstance)
        {
            if (!string.IsNullOrWhiteSpace(requestedPopupSpec))
            {
                try
                {
                    System.IO.Directory.CreateDirectory(DeskManagerService.AppDataFolder);
                    System.IO.File.WriteAllText(popupSpecFile, requestedPopupSpec);
                    using var popEvt = EventWaitHandle.OpenExisting(PopupMenuEventName);
                    popEvt.Set();
                }
                catch
                {
                    // Ignore
                }
                Shutdown();
                return;
            }

            if (isTogglePerspectiveArg)
            {
                try
                {
                    System.IO.Directory.CreateDirectory(DeskManagerService.AppDataFolder);
                    System.IO.File.WriteAllText(togglePerspectiveFile, DateTime.Now.ToString("O"));
                }
                catch
                {
                    // Ignore
                }
                Shutdown();
                return;
            }

            if (isOrganizeArg)
            {
                try
                {
                    System.IO.Directory.CreateDirectory(DeskManagerService.AppDataFolder);
                    System.IO.File.WriteAllText(triggerFile, DateTime.Now.ToString("O"));
                }
                catch
                {
                    // Ignore
                }
                Shutdown();
                return;
            }

            // Signal the already-running instance to show its main window (e.g. when launched from Desktop Right-Click Menu)
            try
            {
                using var evt = EventWaitHandle.OpenExisting(ShowWindowEventName);
                evt.Set();
            }
            catch
            {
                // Ignore
            }
            Shutdown();
            return;
        }

        _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName);
        _popupMenuEvent = new EventWaitHandle(false, EventResetMode.AutoReset, PopupMenuEventName);
        StartShowWindowSignalListener(popupSpecFile);

        _service = new DeskManagerService();
        _service.AreasChanged += SyncOverlayWindows;
        _service.StateChanged += OnServiceStateChanged;

        // Apply Small Screen / Laptop Mode icon sizing on startup if undocked on a single small display
        bool startupIconSizeChanged = _service.SyncSmallScreenEnvironmentPolicies();
        if (startupIconSizeChanged)
        {
            _service.ApplyAndSaveChange();
        }
        else
        {
            // Refresh monitor caches with the fixed coordinate origins so menus and preview dots are immediately 100% accurate
            _service.RefreshMonitorCachesFromCurrentDesktop();
            _service.SaveState();
        }

        if (_service.State.UseDesktopContextMenu)
        {
            DesktopNativeHook.SetDesktopContextMenuEnabled(true, _service);
        }

        _desktopHook = new DesktopNativeHook(_service);
        _desktopHook.DesktopIconsVisibilityToggled += () =>
        {
            _laptopDrawerWindow?.RefreshDrawerContents();
            RebuildTrayContextMenu();
        };
        if (startupIconSizeChanged)
        {
            _desktopHook.CaptureBaselineIconPositions();
        }
        _perspectiveService = new UltrawidePerspectiveService(_service);

        _spotlightWindow = new SpotlightSearchWindow(_service);
        _hotkeyService = new GlobalHotkeyService(_service);
        _hotkeyService.SpotlightHotkeyPressed += () => Dispatcher.Invoke(OpenSpotlightSearch);
        _hotkeyService.CenterSwapHotkeyPressed += () => Dispatcher.Invoke(() =>
        {
            if (_perspectiveService != null && _perspectiveService.SwapActiveWingWindowWithCenter())
            {
                _mainWindow?.PopulateAllUi();
                RebuildTrayContextMenu();
            }
        });

        FaviconService.FaviconsUpdated += () => Dispatcher.InvokeAsync(RebuildTrayContextMenu);
        if (_service.State.Enhancements.EnableWebLinkFavicons)
        {
            var domains = _service.State.MonitorCaches.Values
                .SelectMany(c => c.WebLinks)
                .Concat(_service.State.CustomAreas.SelectMany(a => a.CachedItems.Where(i => i.IsWebLink)))
                .Select(i => i.WebDomain);
            FaviconService.PrefetchDomainsInBackground(domains);
        }

        _mainWindow = new MainWindow(_service, _perspectiveService);
        MainWindow = _mainWindow;

        _lastVirtualDesktopId = DesktopInterop.GetCurrentVirtualDesktopId();
        InitializeTrayIcon();
        SyncOverlayWindows();

        // Keep desktop gray box overlays visible on the desktop even if the user presses Win+D (Show Desktop),
        // and watch for Windows 10/11 Virtual Desktop switches so Virtual Desktop-scoped Gray Boxes swap immediately.
        _keepAliveOverlayTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _keepAliveOverlayTimer.Tick += (_, _) =>
        {
            string curVd = DesktopInterop.GetCurrentVirtualDesktopId();
            if (!string.Equals(curVd, _lastVirtualDesktopId, StringComparison.OrdinalIgnoreCase))
            {
                _lastVirtualDesktopId = curVd;
                SyncOverlayWindows();
                RebuildTrayContextMenu();
            }

            if (_service.State.AreZonesLocked)
            {
                foreach (var win in _zoneWindows.Values)
                {
                    win.EnsureVisibleOnDesktop();
                }
            }
            _laptopDrawerWindow?.EnsureVisibleOnDesktop();

            if (System.IO.File.Exists(togglePerspectiveFile))
            {
                try { System.IO.File.Delete(togglePerspectiveFile); } catch { }
                _service.State.Perspective.Enabled = !_service.State.Perspective.Enabled;
                _service.SaveState();
                _perspectiveService?.SyncHookState();
                _mainWindow.PopulateAllUi();
            }

            if (System.IO.File.Exists(triggerFile))
            {
                try { System.IO.File.Delete(triggerFile); } catch { }
                _desktopHook?.NotifyInternalArrangementStarted();
                try
                {
                    _service.ApplyAndSaveChange();
                    _mainWindow.RefreshDesktopIconsCache();
                    _mainWindow.PopulateAllUi();
                }
                finally
                {
                    _desktopHook?.NotifyInternalArrangementCompleted();
                }
            }
        };
        _keepAliveOverlayTimer.Start();

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;

        _displaySettleTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1500)
        };
        _displaySettleTimer.Tick += (_, _) =>
        {
            _displaySettleTimer.Stop();
            if (_desktopHook != null) _desktopHook.IsPausedForSessionOrDisplay = true;
            try
            {
                _service.CalibrateDesktopGrid();
                _service.TryAutoRestoreForCurrentMonitors();
                SyncOverlayWindows();
                _mainWindow.RefreshDesktopIconsCache();
                _mainWindow.PopulateAllUi();
            }
            finally
            {
                if (_desktopHook != null)
                {
                    _desktopHook.CaptureBaselineIconPositions();
                    _desktopHook.IsPausedForSessionOrDisplay = false;
                }
            }
        };

        if (isTogglePerspectiveArg)
        {
            _service.State.Perspective.Enabled = !_service.State.Perspective.Enabled;
            _service.SaveState();
            _perspectiveService?.SyncHookState();
            _mainWindow.PopulateAllUi();
        }

        if (isOrganizeArg || System.IO.File.Exists(triggerFile))
        {
            try { if (System.IO.File.Exists(triggerFile)) System.IO.File.Delete(triggerFile); } catch { }
            _desktopHook?.NotifyInternalArrangementStarted();
            try
            {
                _service.ApplyAndSaveChange();
                _mainWindow.RefreshDesktopIconsCache();
                _mainWindow.PopulateAllUi();
            }
            finally
            {
                _desktopHook?.NotifyInternalArrangementCompleted();
            }
        }

        bool startInTray = e.Args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase))
                           || !string.IsNullOrWhiteSpace(requestedPopupSpec)
                           || _service.State.StartMinimizedToTray;
        bool wasJustUpdated = e.Args.Any(a => a.Equals("--updated", StringComparison.OrdinalIgnoreCase));

        if (!startInTray)
        {
            _mainWindow.Show();
        }

        if (!string.IsNullOrWhiteSpace(requestedPopupSpec))
        {
            Dispatcher.InvokeAsync(() => ShowPopupMenuAtCursor(requestedPopupSpec));
        }

        UpdateService.CleanupStagingFiles();

        if (wasJustUpdated)
        {
            string verText = $"v{UpdateService.GetCurrentVersionText()}";
            _mainWindow.SetStatusMessage($"Updated to DesktopOrg {verText}!");
            _trayIcon?.ShowBalloonTip(3500, "DesktopOrg Updated", $"DesktopOrg has been updated to {verText}.", Forms.ToolTipIcon.Info);
        }
        else if (!string.Equals(_service.State.StartupUpdateMode, "Disabled", StringComparison.OrdinalIgnoreCase))
        {
            _ = RunStartupUpdateCheckAfterDelayAsync();
        }
    }

    private async Task RunStartupUpdateCheckAfterDelayAsync()
    {
        await Task.Delay(2500);
        if (!IsExitingApplication)
        {
            await CheckAndInstallUpdatesAsync(manualUserInitiated: false);
        }
    }

    public async Task CheckAndInstallUpdatesAsync(bool manualUserInitiated)
    {
        if (_isCheckingForUpdate || IsExitingApplication) return;
        _isCheckingForUpdate = true;

        try
        {
            if (manualUserInitiated)
            {
                Dispatcher.Invoke(() => _mainWindow.SetStatusMessage("Checking GitHub Releases for DesktopOrg updates..."));
            }

            var check = await UpdateService.CheckForUpdateAsync();
            if (!check.Succeeded)
            {
                if (manualUserInitiated)
                {
                    Dispatcher.Invoke(() =>
                    {
                        _mainWindow.SetStatusMessage($"Update check failed: {check.ErrorMessage}");
                        MessageBox.Show(
                            $"Could not check GitHub Releases for updates:\n\n{check.ErrorMessage}",
                            "DesktopOrg Update Check",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    });
                }
                return;
            }

            if (!check.IsUpdateAvailable)
            {
                if (manualUserInitiated)
                {
                    Dispatcher.Invoke(() =>
                    {
                        string msg = $"DesktopOrg {check.CurrentVersion} is already up to date (latest release: {check.LatestTag}).";
                        _mainWindow.SetStatusMessage(msg);
                        MessageBox.Show(msg, "DesktopOrg Up to Date", MessageBoxButton.OK, MessageBoxImage.Information);
                    });
                }
                return;
            }

            bool shouldInstall = true;
            string mode = _service.State.StartupUpdateMode;

            if (!manualUserInitiated && string.Equals(mode, "NotifyOnly", StringComparison.OrdinalIgnoreCase))
            {
                shouldInstall = Dispatcher.Invoke(() =>
                {
                    var ans = MessageBox.Show(
                        $"A newer version of DesktopOrg ({check.LatestTag}) is available on GitHub Releases (current: {check.CurrentVersion}).\n\nWould you like to download and install it now?",
                        "DesktopOrg Update Available",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Information);
                    return ans == MessageBoxResult.Yes;
                });
            }
            else if (manualUserInitiated)
            {
                shouldInstall = Dispatcher.Invoke(() =>
                {
                    var ans = MessageBox.Show(
                        $"A newer DesktopOrg release ({check.LatestTag}) is available on GitHub!\n\nCurrent version: {check.CurrentVersion}\nLatest release: {check.ReleaseTitle}\n\nDownload and install now?",
                        "Install DesktopOrg Update",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Information);
                    return ans == MessageBoxResult.Yes;
                });
            }

            if (!shouldInstall)
            {
                Dispatcher.Invoke(() => _mainWindow.SetStatusMessage($"Update {check.LatestTag} is available on GitHub Releases."));
                return;
            }

            Dispatcher.Invoke(() =>
            {
                _mainWindow.SetStatusMessage($"Downloading DesktopOrg {check.LatestTag} update...");
                _trayIcon?.ShowBalloonTip(3000, "Updating DesktopOrg", $"Downloading DesktopOrg {check.LatestTag} from GitHub Releases...", Forms.ToolTipIcon.Info);
            });

            var progress = new Progress<int>(pct =>
            {
                Dispatcher.InvokeAsync(() =>
                    _mainWindow.SetStatusMessage($"Downloading DesktopOrg {check.LatestTag}... ({pct}%)"));
            });

            var (dlOk, stagedExePath, dlErr) = await UpdateService.DownloadUpdateAsync(check, progress);
            if (!dlOk)
            {
                Dispatcher.Invoke(() =>
                {
                    _mainWindow.SetStatusMessage($"Update download failed: {dlErr}");
                    if (manualUserInitiated)
                    {
                        MessageBox.Show($"Failed to download update:\n\n{dlErr}", "DesktopOrg Update Failed", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                });
                return;
            }

            Dispatcher.Invoke(() =>
            {
                bool keepInTray = !_mainWindow.IsVisible;
                _mainWindow.SetStatusMessage($"Installing DesktopOrg {check.LatestTag} and restarting...");
                if (UpdateService.LaunchStagedInstaller(stagedExePath, keepInTray))
                {
                    ExitApplication();
                }
            });
        }
        finally
        {
            _isCheckingForUpdate = false;
        }
    }

    private void StartShowWindowSignalListener(string popupSpecFile)
    {
        Task.Run(() =>
        {
            var handles = new WaitHandle[] { _showWindowEvent!, _popupMenuEvent! };
            while (!IsExitingApplication)
            {
                int signaled = WaitHandle.WaitAny(handles, 1000);
                if (IsExitingApplication) break;

                if (signaled == 0)
                {
                    ShowMainWindow();
                }
                else if (signaled == 1)
                {
                    string spec = "all";
                    try
                    {
                        if (System.IO.File.Exists(popupSpecFile))
                        {
                            spec = System.IO.File.ReadAllText(popupSpecFile).Trim();
                        }
                    }
                    catch
                    {
                        // Ignore
                    }
                    Dispatcher.InvokeAsync(() => ShowPopupMenuAtCursor(spec));
                }
            }
        });
    }

    private void ShowPopupMenuAtCursor(string spec)
    {
        try
        {
            _activePopupMenu?.Dispose();
            var popup = new Forms.ContextMenuStrip();

            string targetDevice = string.Empty;
            string groupType = "All";
            string boxId = string.Empty;

            foreach (var part in spec.Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.StartsWith("mon:", StringComparison.OrdinalIgnoreCase))
                    targetDevice = part.Substring(4).Trim();
                else if (part.StartsWith("group:", StringComparison.OrdinalIgnoreCase))
                    groupType = part.Substring(6).Trim();
                else if (part.StartsWith("box:", StringComparison.OrdinalIgnoreCase))
                    boxId = part.Substring(4).Trim();
            }

            var allMonitors = _service.GetAllMonitorsIncludingCachedOffline();
            var mon = allMonitors.FirstOrDefault(m => string.Equals(m.DeviceName, targetDevice, StringComparison.OrdinalIgnoreCase))
                      ?? allMonitors.FirstOrDefault(m => m.IsPrimary)
                      ?? allMonitors.FirstOrDefault();

            if (mon != null)
            {
                _service.State.MonitorCaches.TryGetValue(mon.DeviceName, out var cache);
                var appShortcuts = cache?.AppShortcuts ?? new List<DesktopIconItem>();
                var foldersAndFiles = cache?.FoldersAndFiles ?? new List<DesktopIconItem>();
                var webLinks = cache?.WebLinks ?? new List<DesktopIconItem>();
                var areasOnMon = _service.State.CustomAreas
                    .Where(a => string.Equals(a.MonitorDeviceName, mon.DeviceName, StringComparison.OrdinalIgnoreCase) ||
                                (mon.IsPrimary && string.IsNullOrWhiteSpace(a.MonitorDeviceName)))
                    .ToList();

                if (!string.IsNullOrWhiteSpace(boxId))
                {
                    var area = areasOnMon.FirstOrDefault(a => string.Equals(a.Id, boxId, StringComparison.OrdinalIgnoreCase))
                               ?? _service.State.CustomAreas.FirstOrDefault(a => string.Equals(a.Id, boxId, StringComparison.OrdinalIgnoreCase));
                    if (area != null)
                    {
                        var header = new Forms.ToolStripMenuItem($"{mon.FriendlyName} — Gray Box: {area.Title} ({area.CachedItems.Count})")
                        {
                            Font = new Font(popup.Font, System.Drawing.FontStyle.Bold),
                            Enabled = false
                        };
                        popup.Items.Add(header);
                        popup.Items.Add(new Forms.ToolStripSeparator());
                        PopulateContextMenuRootItems(popup, area.CachedItems, groupByDomain: false);
                    }
                }
                else if (string.Equals(groupType, "AppShortcuts", StringComparison.OrdinalIgnoreCase))
                {
                    var header = new Forms.ToolStripMenuItem($"{mon.FriendlyName} — App Shortcuts ({appShortcuts.Count})")
                    {
                        Font = new Font(popup.Font, System.Drawing.FontStyle.Bold),
                        Enabled = false
                    };
                    popup.Items.Add(header);
                    popup.Items.Add(new Forms.ToolStripSeparator());
                    PopulateContextMenuRootItems(popup, appShortcuts, groupByDomain: false);
                }
                else if (string.Equals(groupType, "FoldersAndFiles", StringComparison.OrdinalIgnoreCase))
                {
                    var header = new Forms.ToolStripMenuItem($"{mon.FriendlyName} — Folders & Local Files ({foldersAndFiles.Count})")
                    {
                        Font = new Font(popup.Font, System.Drawing.FontStyle.Bold),
                        Enabled = false
                    };
                    popup.Items.Add(header);
                    popup.Items.Add(new Forms.ToolStripSeparator());
                    PopulateContextMenuRootItems(popup, foldersAndFiles, groupByDomain: false);
                }
                else if (string.Equals(groupType, "WebLinks", StringComparison.OrdinalIgnoreCase))
                {
                    var header = new Forms.ToolStripMenuItem($"{mon.FriendlyName} — Internet Shortcuts (.url) ({webLinks.Count})")
                    {
                        Font = new Font(popup.Font, System.Drawing.FontStyle.Bold),
                        Enabled = false
                    };
                    popup.Items.Add(header);
                    popup.Items.Add(new Forms.ToolStripSeparator());
                    PopulateContextMenuRootItems(popup, webLinks, groupByDomain: true);
                }
                else if (string.Equals(groupType, "GrayBoxes", StringComparison.OrdinalIgnoreCase))
                {
                    var header = new Forms.ToolStripMenuItem($"{mon.FriendlyName} — Gray Boxes ({areasOnMon.Count})")
                    {
                        Font = new Font(popup.Font, System.Drawing.FontStyle.Bold),
                        Enabled = false
                    };
                    popup.Items.Add(header);
                    popup.Items.Add(new Forms.ToolStripSeparator());
                    if (areasOnMon.Count == 0)
                    {
                        popup.Items.Add(new Forms.ToolStripMenuItem("(No Gray Boxes on this monitor)") { Enabled = false });
                    }
                    else
                    {
                        foreach (var area in areasOnMon)
                        {
                            var boxSubMenu = new Forms.ToolStripMenuItem($"Gray Box: {area.Title} ({area.CachedItems.Count})");
                            PopulateTrayDesktopItemSubmenu(boxSubMenu, area.CachedItems, groupByDomain: false);
                            popup.Items.Add(boxSubMenu);
                        }
                    }
                }
                else
                {
                    var header = new Forms.ToolStripMenuItem(mon.FriendlyName)
                    {
                        Font = new Font(popup.Font, System.Drawing.FontStyle.Bold),
                        Enabled = false
                    };
                    popup.Items.Add(header);
                    popup.Items.Add(new Forms.ToolStripSeparator());
                    PopulateMonitorDropDownItems(popup.Items, mon, appShortcuts, foldersAndFiles, webLinks, areasOnMon);
                }
            }

            if (_popupHostForm == null || _popupHostForm.IsDisposed)
            {
                _popupHostForm = new Forms.Form
                {
                    FormBorderStyle = Forms.FormBorderStyle.None,
                    ShowInTaskbar = false,
                    StartPosition = Forms.FormStartPosition.Manual,
                    Location = new System.Drawing.Point(-30000, -30000),
                    Size = new System.Drawing.Size(1, 1),
                    Opacity = 0
                };
                _popupHostForm.Show();
            }

            _activePopupMenu = popup;
            var cursorPos = Forms.Cursor.Position;
            SetForegroundWindow(_popupHostForm.Handle);
            popup.Show(cursorPos);
        }
        catch
        {
            // Ignore popup errors
        }
    }

    private void PopulateContextMenuRootItems(
        Forms.ContextMenuStrip popup,
        List<DesktopIconItem> items,
        bool groupByDomain)
    {
        if (items == null || items.Count == 0)
        {
            popup.Items.Add(new Forms.ToolStripMenuItem("(Empty)") { Enabled = false });
            return;
        }

        if (groupByDomain && items.Count > 5)
        {
            var domainGroups = items
                .GroupBy(i => string.IsNullOrWhiteSpace(i.WebDomain) ? "other" : i.WebDomain.ToLowerInvariant(), StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var dg in domainGroups)
            {
                var domMenu = new Forms.ToolStripMenuItem($"{dg.Key} ({dg.Count()})");
                foreach (var linkItem in dg.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
                {
                    domMenu.DropDownItems.Add(CreateLaunchableTrayItem(linkItem));
                }
                popup.Items.Add(domMenu);
            }

            popup.Items.Add(new Forms.ToolStripSeparator());
            var allLinksMenu = new Forms.ToolStripMenuItem($"All Internet Shortcuts (A-Z) ({items.Count})");
            foreach (var linkItem in items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
            {
                allLinksMenu.DropDownItems.Add(CreateLaunchableTrayItem(linkItem));
            }
            popup.Items.Add(allLinksMenu);
            return;
        }

        foreach (var item in items)
        {
            popup.Items.Add(CreateLaunchableTrayItem(item));
        }
    }

    private void PopulateMonitorDropDownItems(
        Forms.ToolStripItemCollection targetCollection,
        MonitorInfo mon,
        List<DesktopIconItem> appShortcuts,
        List<DesktopIconItem> foldersAndFiles,
        List<DesktopIconItem> webLinks,
        List<CustomAreaConfig> areasOnMon)
    {
        // 1. Desktop Groups directly under the Monitor
        var appShortcutsMenu = new Forms.ToolStripMenuItem($"App Shortcuts ({appShortcuts.Count})");
        PopulateTrayDesktopItemSubmenu(appShortcutsMenu, appShortcuts, groupByDomain: false);
        targetCollection.Add(appShortcutsMenu);

        var foldersFilesMenu = new Forms.ToolStripMenuItem($"Folders & Local Files ({foldersAndFiles.Count})");
        PopulateTrayDesktopItemSubmenu(foldersFilesMenu, foldersAndFiles, groupByDomain: false);
        targetCollection.Add(foldersFilesMenu);

        var webLinksMenu = new Forms.ToolStripMenuItem($"Internet Shortcuts (.url) ({webLinks.Count})");
        PopulateTrayDesktopItemSubmenu(webLinksMenu, webLinks, groupByDomain: true);
        targetCollection.Add(webLinksMenu);

        // 2. Each Gray Box on this Monitor
        targetCollection.Add(new Forms.ToolStripSeparator());
        if (areasOnMon.Count == 0)
        {
            var emptyBoxItem = new Forms.ToolStripMenuItem("(No Gray Boxes on this monitor)") { Enabled = false };
            targetCollection.Add(emptyBoxItem);
        }
        else
        {
            foreach (var area in areasOnMon)
            {
                string vdTag = !string.IsNullOrWhiteSpace(area.VirtualDesktopId) && area.VirtualDesktopId != "*"
                    ? $" [{area.VirtualDesktopName}]"
                    : "";
                var boxSubMenu = new Forms.ToolStripMenuItem($"Gray Box: {area.Title} ({area.CachedItems.Count}){vdTag}");
                PopulateTrayDesktopItemSubmenu(boxSubMenu, area.CachedItems, groupByDomain: false);

                boxSubMenu.DropDownItems.Add(new Forms.ToolStripSeparator());
                var visItem = new Forms.ToolStripMenuItem(area.IsVisible ? "✓ Show This Gray Box" : "Show This Gray Box");
                visItem.Click += (_, _) =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        area.IsVisible = !area.IsVisible;
                        _service.SaveState();
                        SyncOverlayWindows();
                        RebuildTrayContextMenu();
                    });
                };
                boxSubMenu.DropDownItems.Add(visItem);

                targetCollection.Add(boxSubMenu);
            }
        }

        // Quick shortcut to open settings pre-selected to this monitor
        if (mon.IsConnected)
        {
            targetCollection.Add(new Forms.ToolStripSeparator());
            var configMonItem = new Forms.ToolStripMenuItem("Configure This Monitor in DesktopOrg...", null, (_, _) =>
            {
                Dispatcher.Invoke(() =>
                {
                    _service.State.TargetMonitorDeviceName = mon.DeviceName;
                    _service.State.TargetMonitorStableId = mon.StableId;
                    _service.CalibrateDesktopGrid();
                    _service.SaveState();
                    ShowMainWindow();
                });
            });
            targetCollection.Add(configMonItem);
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (_desktopHook != null)
            {
                _desktopHook.IsPausedForSessionOrDisplay = true;
            }
            _displaySettleTimer?.Stop();
            _displaySettleTimer?.Start();
        });
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (e.Reason == SessionSwitchReason.SessionLock)
            {
                if (_desktopHook != null)
                {
                    _desktopHook.IsPausedForSessionOrDisplay = true;
                }
                _displaySettleTimer?.Stop();
            }
            else if (e.Reason == SessionSwitchReason.SessionUnlock)
            {
                if (_desktopHook != null)
                {
                    _desktopHook.IsPausedForSessionOrDisplay = true;
                }
                _displaySettleTimer?.Stop();
                _displaySettleTimer?.Start();
            }
        });
    }

    #region Live Desktop Gray Area Windows Sync

    public void OpenSpotlightSearch()
    {
        Dispatcher.Invoke(() =>
        {
            _spotlightWindow ??= new SpotlightSearchWindow(_service);
            _spotlightWindow.ToggleOrOpenSpotlight();
        });
    }

    public void SyncGlobalHotkeys()
    {
        _hotkeyService?.SyncHotkeys();
    }

    public bool TriggerPerspectiveCenterSwap()
    {
        return _perspectiveService != null && _perspectiveService.SwapActiveWingWindowWithCenter();
    }

    private void OnServiceStateChanged()
    {
        _hotkeyService?.SyncHotkeys();
        SyncLaptopDrawerWindow();
        RebuildTrayContextMenu();
    }

    private void SyncLaptopDrawerWindow()
    {
        Dispatcher.Invoke(() =>
        {
            bool shouldShowDrawer = _service.IsSmallScreenEnvironment() && _service.State.SmallScreen.ShowRollUpDrawers;
            if (!shouldShowDrawer)
            {
                if (_laptopDrawerWindow != null)
                {
                    _laptopDrawerWindow.Close();
                    _laptopDrawerWindow = null;
                }
                return;
            }

            if (_laptopDrawerWindow == null)
            {
                _laptopDrawerWindow = new LaptopDrawerBarWindow(_service);
                _laptopDrawerWindow.IconsVisibilityChanged += RebuildTrayContextMenu;
                _laptopDrawerWindow.Show();
            }
            else
            {
                _laptopDrawerWindow.PositionTopRightOnMonitor();
                _laptopDrawerWindow.RefreshDrawerContents();
            }
        });
    }

    private void SyncOverlayWindows()
    {
        SyncLaptopDrawerWindow();
        Dispatcher.Invoke(() =>
        {
            string mode = _service.State.AreaBackgroundMode;
            bool isLocked = _service.State.AreZonesLocked;

            bool showOverlays = mode is "Overlay" or "Both" ||
                                (mode == "EditOnly" && !isLocked);

            if (!showOverlays)
            {
                foreach (var win in _zoneWindows.Values.ToList())
                {
                    win.Close();
                }
                _zoneWindows.Clear();
                return;
            }

            var connectedMonitors = DesktopInterop.GetMonitors();
            string currentVd = DesktopInterop.GetCurrentVirtualDesktopId();

            var visibleAreas = _service.State.CustomAreas
                .Where(a => _service.IsAreaActiveOnCurrentDisplayAndDesktop(a, connectedMonitors, currentVd))
                .ToList();
            var activeIds = visibleAreas.Select(a => a.Id).ToHashSet();

            // Close removed, hidden, disconnected-monitor, or inactive-Virtual-Desktop areas
            foreach (var kvp in _zoneWindows.Where(k => !activeIds.Contains(k.Key)).ToList())
            {
                kvp.Value.Close();
                _zoneWindows.Remove(kvp.Key);
            }

            // Create or update active areas
            foreach (var area in visibleAreas)
            {
                if (_zoneWindows.TryGetValue(area.Id, out var existingWin))
                {
                    existingWin.UpdateFromConfig(area, isLocked);
                }
                else
                {
                    var newWin = new DeskZoneWindow(area, _service);
                    _zoneWindows[area.Id] = newWin;
                    newWin.Show();
                    newWin.UpdateFromConfig(area, isLocked);
                }
            }
        });
    }

    #endregion

    #region System Tray Icon & Context Menu

    private void InitializeTrayIcon()
    {
        _trayIcon = new Forms.NotifyIcon
        {
            Icon = CreateDesktopOrgTrayIcon(),
            Text = "DesktopOrg — Desktop Icon & Gray Box Organizer",
            Visible = true
        };

        _trayIcon.DoubleClick += (_, _) => ShowMainWindow();
        RebuildTrayContextMenu();
    }

    private void RebuildTrayContextMenu()
    {
        if (_trayIcon == null) return;

        var menu = new Forms.ContextMenuStrip();

        var openItem = new Forms.ToolStripMenuItem("Open DesktopOrg Settings", null, (_, _) => ShowMainWindow())
        {
            Font = new Font(menu.Font, System.Drawing.FontStyle.Bold)
        };
        menu.Items.Add(openItem);

        var applyItem = new Forms.ToolStripMenuItem("Apply & Organize Desktop Now", null, (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                _desktopHook?.NotifyInternalArrangementStarted();
                try
                {
                    int moved = _service.ApplyAndSaveChange();
                    _trayIcon.ShowBalloonTip(2000, "DesktopOrg", $"Organized {moved} desktop icons.", Forms.ToolTipIcon.Info);
                }
                finally
                {
                    _desktopHook?.NotifyInternalArrangementCompleted();
                }
            });
        });
        menu.Items.Add(applyItem);

        string spotlightHk = _service.State.Enhancements.EnableGlobalSearchHotkey
            ? $" ({_service.State.Enhancements.GlobalSearchHotkeySpec})"
            : string.Empty;
        var spotlightItem = new Forms.ToolStripMenuItem($"🔍 Instant Search Spotlight{spotlightHk}", null, (_, _) => OpenSpotlightSearch());
        menu.Items.Add(spotlightItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        // Hierarchical Monitor -> Desktop Groups (App Shortcuts, Folders & Local Files, Internet Shortcuts) & Gray Boxes Menu
        var allMonitors = _service.GetAllMonitorsIncludingCachedOffline()
            .OrderByDescending(m => m.IsPrimary)
            .ThenBy(m => m.MonitorNumber)
            .ToList();

        foreach (var mon in allMonitors)
        {
            var monMenu = new Forms.ToolStripMenuItem(mon.FriendlyName);
            if (mon.IsPrimary)
            {
                monMenu.Font = new Font(menu.Font, System.Drawing.FontStyle.Bold);
            }

            _service.State.MonitorCaches.TryGetValue(mon.DeviceName, out var cache);
            var appShortcuts = cache?.AppShortcuts ?? new List<DesktopIconItem>();
            var foldersAndFiles = cache?.FoldersAndFiles ?? new List<DesktopIconItem>();
            var webLinks = cache?.WebLinks ?? new List<DesktopIconItem>();
            var areasOnMon = _service.State.CustomAreas
                .Where(a => string.Equals(a.MonitorDeviceName, mon.DeviceName, StringComparison.OrdinalIgnoreCase) ||
                            (mon.IsPrimary && string.IsNullOrWhiteSpace(a.MonitorDeviceName)))
                .ToList();

            PopulateMonitorDropDownItems(monMenu.DropDownItems, mon, appShortcuts, foldersAndFiles, webLinks, areasOnMon);
            menu.Items.Add(monMenu);
        }

        // Folder Portals Submenu
        if (_service.State.Enhancements.EnableFolderPortals)
        {
            _service.EnsureDefaultFolderPortals();
            var enabledPortals = _service.State.Enhancements.FolderPortals.Where(p => p.Enabled).ToList();
            if (enabledPortals.Count > 0)
            {
                var portalsRoot = new Forms.ToolStripMenuItem($"Folder Portals ({enabledPortals.Count})");
                foreach (var portal in enabledPortals)
                {
                    var pItems = _service.GetPortalItems(portal);
                    var pMenu = new Forms.ToolStripMenuItem($"{portal.Title} ({pItems.Count})");
                    PopulateTrayDesktopItemSubmenu(pMenu, pItems, groupByDomain: false);
                    pMenu.DropDownItems.Add(new Forms.ToolStripSeparator());
                    var openDirItem = new Forms.ToolStripMenuItem("Open Folder in File Explorer", null, (_, _) =>
                    {
                        if (!string.IsNullOrWhiteSpace(portal.FolderPath))
                            DesktopInterop.LaunchTarget(portal.FolderPath);
                    });
                    pMenu.DropDownItems.Add(openDirItem);
                    portalsRoot.DropDownItems.Add(pMenu);
                }
                menu.Items.Add(portalsRoot);
            }
        }

        menu.Items.Add(new Forms.ToolStripSeparator());

        bool locked = _service.State.AreZonesLocked;
        var lockItem = new Forms.ToolStripMenuItem(
            locked ? "Unlock Gray Areas on Desktop (Drag/Resize)" : "✓ Lock Gray Areas on Desktop (Click-Through)",
            null,
            (_, _) =>
            {
                Dispatcher.Invoke(() =>
                {
                    _service.State.AreZonesLocked = !_service.State.AreZonesLocked;
                    _service.SaveState();
                    SyncOverlayWindows();
                });
            });
        menu.Items.Add(lockItem);

        // Areas Background Mode submenu
        var bgMenu = new Forms.ToolStripMenuItem("Areas Background Setting");
        var modes = new (string Tag, string Title)[]
        {
            ("Overlay", "Show Background for All (Desktop Hook Layer)"),
            ("Wallpaper", "Show Background for All (Wallpaper Behind Icons)"),
            ("Both", "Show Background for All (Both)"),
            ("EditOnly", "Show Background Only When Editing"),
            ("Hidden", "Hide All Area Backgrounds")
        };
        foreach (var m in modes)
        {
            var mItem = new Forms.ToolStripMenuItem(m.Title)
            {
                Checked = string.Equals(_service.State.AreaBackgroundMode, m.Tag, StringComparison.OrdinalIgnoreCase)
            };
            mItem.Click += (_, _) =>
            {
                Dispatcher.Invoke(() =>
                {
                    _service.State.AreaBackgroundMode = m.Tag;
                    _service.SaveState();
                    _service.ApplyAreaBackgrounds();
                    _mainWindow.PopulateAllUi();
                });
            };
            bgMenu.DropDownItems.Add(mItem);
        }
        menu.Items.Add(bgMenu);

        // Toggle Desktop Icons Visibility
        bool iconsVisible = DesktopInterop.AreDesktopIconsVisible();
        var toggleIconsItem = new Forms.ToolStripMenuItem(
            iconsVisible ? "Hide All Desktop Icons" : "Show All Desktop Icons",
            null,
            (_, _) =>
            {
                DesktopInterop.SetDesktopIconsVisible(!DesktopInterop.AreDesktopIconsVisible());
                RebuildTrayContextMenu();
            });
        menu.Items.Add(toggleIconsItem);

        // Toggle Ultrawide Side Perspectives
        var perspectiveToggleItem = new Forms.ToolStripMenuItem("Enable Ultrawide Side Perspectives")
        {
            Checked = _service.State.Perspective.Enabled
        };
        perspectiveToggleItem.Click += (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                _service.State.Perspective.Enabled = !_service.State.Perspective.Enabled;
                _service.SaveState();
                _perspectiveService?.SyncHookState();
                _mainWindow.PopulateAllUi();
            });
        };
        menu.Items.Add(perspectiveToggleItem);

        if (_service.State.Perspective.Enabled)
        {
            string swapHk = _service.State.Perspective.EnableCenterSwapHotkey
                ? $" ({_service.State.Perspective.CenterSwapHotkeySpec})"
                : string.Empty;
            var centerSwapItem = new Forms.ToolStripMenuItem(
                $"Swap Wing Window ↔ Center{swapHk}",
                null,
                (_, _) =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        if (_perspectiveService != null && _perspectiveService.SwapActiveWingWindowWithCenter())
                        {
                            _mainWindow.PopulateAllUi();
                            RebuildTrayContextMenu();
                        }
                    });
                });
            menu.Items.Add(centerSwapItem);
        }

        if (_perspectiveService != null && _perspectiveService.ScaledWindowCount > 0)
        {
            var restoreScaledItem = new Forms.ToolStripMenuItem(
                $"Restore Scaled Perspective Windows ({_perspectiveService.ScaledWindowCount})",
                null,
                (_, _) =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        _perspectiveService.RestoreAllScaledWindows();
                        _mainWindow.PopulateAllUi();
                        RebuildTrayContextMenu();
                    });
                });
            menu.Items.Add(restoreScaledItem);
        }

        // Small Screen / Laptop Mode Quick Submenu
        var smallScreenMenu = new Forms.ToolStripMenuItem(
            _service.IsSmallScreenEnvironment() ? "Laptop / Small Screen Mode (Active)" : "Laptop / Small Screen Mode");

        var ss = _service.State.SmallScreen;
        var ssAutoSmallItem = new Forms.ToolStripMenuItem("1a. Native Icons: Auto-Shrink to 32px")
        {
            Checked = !ss.AutoHideNativeIconsWithDrawers && ss.AutoSmallIcons
        };
        ssAutoSmallItem.Click += (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                _service.State.SmallScreen.AutoSmallIcons = true;
                _service.State.SmallScreen.AutoHideNativeIconsWithDrawers = false;
                if (_service.SyncSmallScreenEnvironmentPolicies())
                {
                    _service.ApplyAndSaveChange();
                }
                _service.SaveState();
                _mainWindow.RefreshDesktopIconsCache();
                _mainWindow.PopulateAllUi();
            });
        };
        smallScreenMenu.DropDownItems.Add(ssAutoSmallItem);

        var ssAutoHideIconsItem = new Forms.ToolStripMenuItem("1b. Native Icons: Auto-Hide on Laptop")
        {
            Checked = ss.AutoHideNativeIconsWithDrawers
        };
        ssAutoHideIconsItem.Click += (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                _service.State.SmallScreen.AutoSmallIcons = false;
                _service.State.SmallScreen.AutoHideNativeIconsWithDrawers = true;
                if (_service.SyncSmallScreenEnvironmentPolicies())
                {
                    _service.ApplyAndSaveChange();
                }
                _service.SaveState();
                _mainWindow.RefreshDesktopIconsCache();
                _mainWindow.PopulateAllUi();
            });
        };
        smallScreenMenu.DropDownItems.Add(ssAutoHideIconsItem);

        var ssKeepSizeItem = new Forms.ToolStripMenuItem("1c. Native Icons: Keep Docked Size")
        {
            Checked = !ss.AutoHideNativeIconsWithDrawers && !ss.AutoSmallIcons
        };
        ssKeepSizeItem.Click += (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                _service.State.SmallScreen.AutoSmallIcons = false;
                _service.State.SmallScreen.AutoHideNativeIconsWithDrawers = false;
                if (_service.SyncSmallScreenEnvironmentPolicies())
                {
                    _service.ApplyAndSaveChange();
                }
                _service.SaveState();
                _mainWindow.RefreshDesktopIconsCache();
                _mainWindow.PopulateAllUi();
            });
        };
        smallScreenMenu.DropDownItems.Add(ssKeepSizeItem);

        smallScreenMenu.DropDownItems.Add(new Forms.ToolStripSeparator());

        var ssDrawersItem = new Forms.ToolStripMenuItem("2. Roll-Up Desktop Drawers (Top-Right)")
        {
            Checked = _service.State.SmallScreen.ShowRollUpDrawers
        };
        ssDrawersItem.Click += (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                _service.State.SmallScreen.ShowRollUpDrawers = !_service.State.SmallScreen.ShowRollUpDrawers;
                _service.SyncSmallScreenEnvironmentPolicies();
                _service.SaveState();
                _mainWindow.PopulateAllUi();
            });
        };
        smallScreenMenu.DropDownItems.Add(ssDrawersItem);

        var ssDblClickItem = new Forms.ToolStripMenuItem("3. Double-Click Empty Desktop to Hide/Show Icons")
        {
            Checked = _service.State.SmallScreen.DoubleClickDesktopToToggleIcons
        };
        ssDblClickItem.Click += (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                _service.State.SmallScreen.DoubleClickDesktopToToggleIcons = !_service.State.SmallScreen.DoubleClickDesktopToToggleIcons;
                _service.SaveState();
                _mainWindow.PopulateAllUi();
            });
        };
        smallScreenMenu.DropDownItems.Add(ssDblClickItem);

        var ssAutoStackItem = new Forms.ToolStripMenuItem("4. Auto-Group Repeated Files (e.g. sync_log*)")
        {
            Checked = _service.State.SmallScreen.AutoStackRepeatedFiles
        };
        ssAutoStackItem.Click += (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                _service.State.SmallScreen.AutoStackRepeatedFiles = !_service.State.SmallScreen.AutoStackRepeatedFiles;
                _service.SaveState();
                _mainWindow.PopulateAllUi();
            });
        };
        smallScreenMenu.DropDownItems.Add(ssAutoStackItem);

        menu.Items.Add(smallScreenMenu);

        menu.Items.Add(new Forms.ToolStripSeparator());

        // Profiles submenu
        var profilesMenu = new Forms.ToolStripMenuItem("Switch Profile");
        foreach (var prof in _service.State.Profiles)
        {
            var pItem = new Forms.ToolStripMenuItem(prof.Name)
            {
                Checked = prof.Id == _service.State.ActiveProfileId
            };
            pItem.Click += (_, _) =>
            {
                Dispatcher.Invoke(() =>
                {
                    _service.SwitchProfile(prof);
                    _mainWindow.RefreshDesktopIconsCache();
                    _mainWindow.PopulateAllUi();
                });
            };
            profilesMenu.DropDownItems.Add(pItem);
        }
        menu.Items.Add(profilesMenu);

        // Restore Saved Layout submenu
        var layoutsMenu = new Forms.ToolStripMenuItem("Restore Saved Layout (By Monitor Setup)");
        foreach (var layout in _service.State.Layouts.Take(12))
        {
            var lItem = new Forms.ToolStripMenuItem($"{layout.Name} — {layout.MonitorSummary} ({layout.Icons.Count} icons)");
            lItem.Click += (_, _) =>
            {
                Dispatcher.Invoke(() =>
                {
                    _service.RestoreLayout(layout, restoreAreasToo: true);
                    _mainWindow.RefreshDesktopIconsCache();
                    _mainWindow.PopulateAllUi();
                });
            };
            layoutsMenu.DropDownItems.Add(lItem);
        }
        menu.Items.Add(layoutsMenu);

        // Multi-Monitor App Window Workspaces Submenu
        if (_service.State.Enhancements.EnableWindowLayoutSnapshots)
        {
            var winWorkspacesMenu = new Forms.ToolStripMenuItem($"App Window Workspaces ({_service.State.Enhancements.WindowSnapshots.Count})");
            var saveWinSnapItem = new Forms.ToolStripMenuItem("Save Current Open App Windows Layout", null, (_, _) =>
            {
                Dispatcher.Invoke(() =>
                {
                    var snap = _service.SaveCurrentWindowWorkspaceSnapshot();
                    _mainWindow.PopulateAllUi();
                    RebuildTrayContextMenu();
                    _trayIcon.ShowBalloonTip(2200, "Window Workspace Saved", $"Saved {snap.Windows.Count} open windows for {snap.MonitorSummary}.", Forms.ToolTipIcon.Info);
                });
            });
            winWorkspacesMenu.DropDownItems.Add(saveWinSnapItem);

            var autoRestoreWinItem = new Forms.ToolStripMenuItem("Auto-Restore App Windows When Docking Monitors")
            {
                Checked = _service.State.Enhancements.AutoRestoreWindowsOnDock
            };
            autoRestoreWinItem.Click += (_, _) =>
            {
                Dispatcher.Invoke(() =>
                {
                    _service.State.Enhancements.AutoRestoreWindowsOnDock = !_service.State.Enhancements.AutoRestoreWindowsOnDock;
                    _service.SaveState();
                    _mainWindow.PopulateAllUi();
                    RebuildTrayContextMenu();
                });
            };
            winWorkspacesMenu.DropDownItems.Add(autoRestoreWinItem);

            if (_service.State.Enhancements.WindowSnapshots.Count > 0)
            {
                winWorkspacesMenu.DropDownItems.Add(new Forms.ToolStripSeparator());
                foreach (var wSnap in _service.State.Enhancements.WindowSnapshots.Take(10))
                {
                    var wsItem = new Forms.ToolStripMenuItem($"{wSnap.Name} — {wSnap.MonitorSummary} ({wSnap.Windows.Count} apps)");
                    wsItem.Click += (_, _) =>
                    {
                        Dispatcher.Invoke(() =>
                        {
                            int restored = WindowWorkspaceService.RestoreWindowSnapshot(wSnap);
                            _trayIcon.ShowBalloonTip(2000, "Window Workspace Restored", $"Restored {restored} matching open windows.", Forms.ToolTipIcon.Info);
                        });
                    };
                    winWorkspacesMenu.DropDownItems.Add(wsItem);
                }
            }

            menu.Items.Add(winWorkspacesMenu);
        }

        var undoItem = new Forms.ToolStripMenuItem("Undo Last Change", null, (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                _service.RestoreUndoSnapshot();
                _mainWindow.RefreshDesktopIconsCache();
                _mainWindow.PopulateAllUi();
            });
        });
        menu.Items.Add(undoItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        var checkUpdateItem = new Forms.ToolStripMenuItem($"Check for Updates... (v{UpdateService.GetCurrentVersionText()})");
        checkUpdateItem.Click += (_, _) =>
        {
            Dispatcher.InvokeAsync(async () => await CheckAndInstallUpdatesAsync(manualUserInitiated: true));
        };
        menu.Items.Add(checkUpdateItem);

        var startupItem = new Forms.ToolStripMenuItem("Start Automatically When Computer Starts")
        {
            Checked = _service.IsRunAtStartupEnabled()
        };
        startupItem.Click += (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                bool nextState = !_service.IsRunAtStartupEnabled();
                _service.SetRunAtStartup(nextState);
                RebuildTrayContextMenu();
            });
        };
        menu.Items.Add(startupItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        var exitItem = new Forms.ToolStripMenuItem("Exit DesktopOrg", null, (_, _) => ExitApplication());
        menu.Items.Add(exitItem);

        _trayIcon.ContextMenuStrip = menu;
    }

    private void PopulateTrayDesktopItemSubmenu(
        Forms.ToolStripMenuItem parentMenu,
        List<DesktopIconItem> items,
        bool groupByDomain)
    {
        if (items == null || items.Count == 0)
        {
            parentMenu.DropDownItems.Add(new Forms.ToolStripMenuItem("(Empty)") { Enabled = false });
            return;
        }

        if (groupByDomain && items.Count > 5)
        {
            var domainGroups = items
                .GroupBy(i => string.IsNullOrWhiteSpace(i.WebDomain) ? "other" : i.WebDomain.ToLowerInvariant(), StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var dg in domainGroups)
            {
                var domMenu = new Forms.ToolStripMenuItem($"{dg.Key} ({dg.Count()})");
                foreach (var linkItem in dg.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
                {
                    domMenu.DropDownItems.Add(CreateLaunchableTrayItem(linkItem));
                }
                parentMenu.DropDownItems.Add(domMenu);
            }

            parentMenu.DropDownItems.Add(new Forms.ToolStripSeparator());
            var allLinksMenu = new Forms.ToolStripMenuItem($"All Web Links (A-Z) ({items.Count})");
            foreach (var linkItem in items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
            {
                allLinksMenu.DropDownItems.Add(CreateLaunchableTrayItem(linkItem));
            }
            parentMenu.DropDownItems.Add(allLinksMenu);
            return;
        }

        foreach (var item in items)
        {
            parentMenu.DropDownItems.Add(CreateLaunchableTrayItem(item));
        }
    }

    private Forms.ToolStripMenuItem CreateLaunchableTrayItem(DesktopIconItem item)
    {
        string label = item.IsWebLink && !string.IsNullOrWhiteSpace(item.WebDomain)
            ? $"{item.Name}  [{item.WebDomain}]"
            : item.Name;

        Bitmap? iconBmp = null;
        if (item.IsWebLink &&
            _service.State.Enhancements.EnableWebLinkFavicons &&
            !string.IsNullOrWhiteSpace(item.WebDomain))
        {
            iconBmp = FaviconService.TryGetCachedFaviconBitmap(item.WebDomain);
        }
        iconBmp ??= DesktopInterop.ExtractIconBitmapSafe(item);

        var menuItem = new Forms.ToolStripMenuItem(label)
        {
            Image = iconBmp,
            ToolTipText = item.IsWebLink && !string.IsNullOrWhiteSpace(item.TargetUrl)
                ? item.TargetUrl
                : (item.FilePath ?? item.ParsingName)
        };
        menuItem.Click += (_, _) => DesktopInterop.LaunchDesktopItem(item);
        return menuItem;
    }

    private void ShowMainWindow()
    {
        Dispatcher.Invoke(() =>
        {
            if (!_mainWindow.IsVisible)
            {
                _mainWindow.Show();
            }
            if (_mainWindow.WindowState == WindowState.Minimized)
            {
                _mainWindow.WindowState = WindowState.Normal;
            }
            _mainWindow.Activate();
            _mainWindow.RefreshDesktopIconsCache();
            _mainWindow.PopulateAllUi();
        });
    }

    private void ExitApplication()
    {
        IsExitingApplication = true;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        _displaySettleTimer?.Stop();
        _hotkeyService?.Dispose();
        _perspectiveService?.Dispose();
        _desktopHook?.Dispose();

        if (_spotlightWindow != null)
        {
            _spotlightWindow.Close();
            _spotlightWindow = null;
        }

        foreach (var win in _zoneWindows.Values.ToList())
        {
            win.Close();
        }
        _zoneWindows.Clear();

        if (_laptopDrawerWindow != null)
        {
            _laptopDrawerWindow.Close();
            _laptopDrawerWindow = null;
        }

        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }

        Shutdown();
    }

    private static Icon CreateDesktopOrgTrayIcon()
    {
        try
        {
            var resInfo = GetResourceStream(new Uri("pack://application:,,,/Assets/DesktopOrg.ico"));
            if (resInfo?.Stream != null)
            {
                using var stream = resInfo.Stream;
                return new Icon(stream, new System.Drawing.Size(32, 32));
            }
        }
        catch
        {
            // Fallback to extracted executable icon or drawn icon
        }

        try
        {
            string exePath = Environment.ProcessPath ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(exePath) && System.IO.File.Exists(exePath))
            {
                var extracted = Icon.ExtractAssociatedIcon(exePath);
                if (extracted != null) return extracted;
            }
        }
        catch
        {
            // Ignore
        }

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var bgBrush = new SolidBrush(Color.FromArgb(15, 23, 42));
            g.FillRectangle(bgBrush, 2, 2, 28, 28);

            using var borderPen = new Pen(Color.FromArgb(220, 56, 189, 248), 1.5f);
            g.DrawRectangle(borderPen, 2, 2, 27, 27);

            using var font = new Font("Segoe UI", 11f, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
            var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            };
            g.DrawString("DO", font, Brushes.White, new RectangleF(2, 2, 28, 28), sf);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    #endregion
}
