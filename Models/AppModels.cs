using System;
using System.Collections.Generic;
using System.Linq;

namespace MyReDesk.Models;

public class DesktopIconItem
{
    public string Name { get; set; } = string.Empty;
    public string ParsingName { get; set; } = string.Empty;
    public int X { get; set; }
    public int Y { get; set; }
    public int GridCol { get; set; }
    public int GridRow { get; set; }
    public string Category { get; set; } = "Other";
    public bool IsSystemOrVirtual { get; set; }
    public bool IsShortcut { get; set; }
    public bool IsScriptExecutable { get; set; }
    public bool IsWebLink { get; set; }
    public bool IsFolder { get; set; }
    public string? FilePath { get; set; }
    public string? TargetUrl { get; set; }
    public string? WebDomain { get; set; }
    public string? WebHost { get; set; }

    public DesktopIconItem Clone() => new()
    {
        Name = Name,
        ParsingName = ParsingName,
        X = X,
        Y = Y,
        GridCol = GridCol,
        GridRow = GridRow,
        Category = Category,
        IsSystemOrVirtual = IsSystemOrVirtual,
        IsShortcut = IsShortcut,
        IsScriptExecutable = IsScriptExecutable,
        IsWebLink = IsWebLink,
        IsFolder = IsFolder,
        FilePath = FilePath,
        TargetUrl = TargetUrl,
        WebDomain = WebDomain,
        WebHost = WebHost
    };
}

public class MonitorInfo
{
    public string DeviceName { get; set; } = string.Empty;
    public string StableId { get; set; } = string.Empty;
    public string PositionSlot { get; set; } = string.Empty;
    public string FriendlyName { get; set; } = string.Empty;
    public string HardwareModel { get; set; } = string.Empty;
    public int MonitorNumber { get; set; } = 1;
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int WorkX { get; set; }
    public int WorkY { get; set; }
    public int WorkWidth { get; set; }
    public int WorkHeight { get; set; }
    public bool IsPrimary { get; set; }
    public bool IsConnected { get; set; } = true;
}

public class VirtualDesktopInfo
{
    public string Id { get; set; } = "*";
    public string Name { get; set; } = "All Virtual Desktops";
    public int Index { get; set; } = 0;
    public bool IsCurrent { get; set; }
}

public class MonitorWorkspaceCache
{
    public string DeviceName { get; set; } = string.Empty;
    public string StableId { get; set; } = string.Empty;
    public string MonitorFriendlyName { get; set; } = string.Empty;
    public bool IsPrimary { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int GridCols { get; set; } = 20;
    public int GridRows { get; set; } = 10;
    public DateTime LastUpdated { get; set; } = DateTime.Now;
    public List<DesktopIconItem> AppShortcuts { get; set; } = new();
    public List<DesktopIconItem> FoldersAndFiles { get; set; } = new();
    public List<DesktopIconItem> WebLinks { get; set; } = new();

    public MonitorWorkspaceCache Clone() => new()
    {
        DeviceName = DeviceName,
        StableId = StableId,
        MonitorFriendlyName = MonitorFriendlyName,
        IsPrimary = IsPrimary,
        X = X,
        Y = Y,
        Width = Width,
        Height = Height,
        GridCols = GridCols,
        GridRows = GridRows,
        LastUpdated = LastUpdated,
        AppShortcuts = AppShortcuts.Select(i => i.Clone()).ToList(),
        FoldersAndFiles = FoldersAndFiles.Select(i => i.Clone()).ToList(),
        WebLinks = WebLinks.Select(i => i.Clone()).ToList()
    };
}

public class IconLayout
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Saved Layout";
    public DateTime SavedAt { get; set; } = DateTime.Now;
    public string MonitorSignature { get; set; } = string.Empty;
    public string MonitorSummary { get; set; } = string.Empty;
    public bool AutoRestoreOnMonitorMatch { get; set; } = true;
    public List<DesktopIconItem> Icons { get; set; } = new();
    public List<CustomAreaConfig> SavedAreas { get; set; } = new();
    public Dictionary<string, MonitorWorkspaceCache> SavedMonitorCaches { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public class CustomAreaConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "Custom Area";

    // Target monitor & Virtual Desktop scope
    public string MonitorDeviceName { get; set; } = string.Empty;
    public string MonitorStableId { get; set; } = string.Empty;
    public string MonitorHardwareModel { get; set; } = string.Empty;
    public int MonitorWidth { get; set; }
    public int MonitorHeight { get; set; }
    public bool MonitorIsPrimary { get; set; }
    public string MonitorFriendlyName { get; set; } = string.Empty;
    public string VirtualDesktopId { get; set; } = "*"; // "*" = All Virtual Desktops
    public string VirtualDesktopName { get; set; } = "All Virtual Desktops";

    // Grid cell coordinates (0-indexed on the assigned monitor's desktop grid)
    public int GridCol { get; set; } = 13;
    public int GridRow { get; set; } = 0;
    public int GridWidthCols { get; set; } = 7;
    public int GridHeightRows { get; set; } = 2;

    // Visual appearance
    public string GrayHex { get; set; } = "Transparent";
    public string BorderHex { get; set; } = "#E2E8F0";
    public string TextHex { get; set; } = "#FFFFFF";
    public double Opacity { get; set; } = 0.55;
    public double CornerRadius { get; set; } = 10;
    public string LabelAlignment { get; set; } = "Bottom-Right"; // "Bottom-Right", "Bottom-Left", "Top-Left", "Top-Right", "Center", "Hidden"
    public bool IsVisible { get; set; } = true;

    // Auto-rule or manual assignment
    public string AutoRule { get; set; } = "Manual (Drop Icons Here)"; // or "Folders", "Shortcuts", "Documents", "Media", "Code & Archives"
    public string SortOrder { get; set; } = "Keep Grid Position"; // "Keep Grid Position", "Name (A-Z)", "Date Modified"
    public string FillDirection { get; set; } = "Left to Right"; // "Left to Right", "Top to Bottom"

    // Explicitly tracked icon parsing names or display names assigned to this Custom Area
    public List<string> AssignedIconKeys { get; set; } = new();

    // Cached full icon items inside this Custom Area (persisted even when the monitor is offline)
    public List<DesktopIconItem> CachedItems { get; set; } = new();

    public CustomAreaConfig Clone() => new()
    {
        Id = Id,
        Title = Title,
        MonitorDeviceName = MonitorDeviceName,
        MonitorStableId = MonitorStableId,
        MonitorHardwareModel = MonitorHardwareModel,
        MonitorWidth = MonitorWidth,
        MonitorHeight = MonitorHeight,
        MonitorIsPrimary = MonitorIsPrimary,
        MonitorFriendlyName = MonitorFriendlyName,
        VirtualDesktopId = VirtualDesktopId,
        VirtualDesktopName = VirtualDesktopName,
        GridCol = GridCol,
        GridRow = GridRow,
        GridWidthCols = GridWidthCols,
        GridHeightRows = GridHeightRows,
        GrayHex = GrayHex,
        BorderHex = BorderHex,
        TextHex = TextHex,
        Opacity = Opacity,
        CornerRadius = CornerRadius,
        LabelAlignment = LabelAlignment,
        IsVisible = IsVisible,
        AutoRule = AutoRule,
        SortOrder = SortOrder,
        FillDirection = FillDirection,
        AssignedIconKeys = new List<string>(AssignedIconKeys),
        CachedItems = CachedItems.Select(i => i.Clone()).ToList()
    };
}

public class SpecialShortcutConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string IconName { get; set; } = "Microsoft Edge";
    public string PlacementMode { get; set; } = "Pin First in System Area"; // or "Pin to Bottom-Left", "Ignore (Do Not Move)"
}

public class SystemAreaSettings
{
    public bool SeparateFilesAndShortcuts { get; set; } = true;
    public bool LeaveEmptyColumnBetweenGroups { get; set; } = true;
    public string WebLinksGroupMode { get; set; } = "Separate Group (Own Columns)"; // "Separate Group (Own Columns)", "Group with Files", "Group with App Shortcuts"
    public string WebLinkSortBy { get; set; } = "Domain (A-Z)"; // "Domain (A-Z)", "Domain (Most Links First)", "Name (A-Z)", "Date Modified"

    // Shortcut arrangement options
    public string ShortcutSortBy { get; set; } = "Name (A-Z)"; // "Name (A-Z)", "Date Modified", "Category"
    public string ShortcutDirection { get; set; } = "Left to Right"; // "Left to Right", "Top to Bottom", "Left to Right (Full Screen Width)"
    public bool SystemIconsFirst { get; set; } = true;
    public bool MigratedShortcutDirectionDefaultV2 { get; set; } = false;
    public bool MigratedLabelBottomRightV2 { get; set; } = false;
    public bool MigratedBorderOnlyBoxV2 { get; set; } = false;

    // File arrangement options
    public string FileSortBy { get; set; } = "Category & Name"; // "Category & Name", "Name (A-Z)", "Date Modified", "Extension"
    public string FileDirection { get; set; } = "Top to Bottom"; // "Top to Bottom", "Left to Right"
    public bool FoldersBeforeFiles { get; set; } = true;

    public List<SpecialShortcutConfig> SpecialShortcuts { get; set; } = new();
}

public class DesktopProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Default";
    public string Description { get; set; } = "Standard ReDesk layout";
    public string? AssociatedLayoutId { get; set; }
    public List<CustomAreaConfig> CustomAreas { get; set; } = new();
    public bool HideDesktopIcons { get; set; } = false;
    public bool HideGrayAreas { get; set; } = false;
}

public class PerspectiveSettings
{
    public bool Enabled { get; set; } = false;
    // "AutoUltrawide" = Any connected monitor with aspect ratio >= 2.0 (21:9, 32:9, etc.)
    // "SpecificMonitor" = TargetMonitorStableId / TargetMonitorDeviceName
    public string MonitorMode { get; set; } = "AutoUltrawide";
    public string TargetMonitorStableId { get; set; } = string.Empty;
    public string TargetMonitorDeviceName { get; set; } = string.Empty;

    // Width of each side perspective wing as % of monitor width (15%..45% per side)
    public int SideZoneWidthPercent { get; set; } = 25;

    // Minimum window scale % when pushed all the way to the outer monitor edge (25%..85%)
    public int MinScalePercent { get; set; } = 45;

    // "Smooth" (Ease-In-Out), "Linear", or "SteepEdge" (Quadratic near bezel)
    public string CurveMode { get; set; } = "Smooth";

    // Subtle visual wing horizon guide while actively dragging an application window
    public bool ShowGuidesWhileDragging { get; set; } = true;

    // Keep dropped window tucked inside monitor work area (never bleeding over taskbar or edge)
    public bool ClampToWorkAreaOnDrop { get; set; } = true;

    // Enhancement 1: Auto-stack multiple windows vertically in the same side wing & quick Center Swap hotkey
    public bool AutoStackSideWingWindows { get; set; } = true;
    public bool EnableCenterSwapHotkey { get; set; } = true;
    public string CenterSwapHotkeySpec { get; set; } = "Ctrl+Alt+S";
}

public class FileStackRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Pattern { get; set; } = "sync_log*";
    public string TargetFolderName { get; set; } = "Sync Logs";
    public int MinFileCount { get; set; } = 3;
    public bool Enabled { get; set; } = true;
}

public class SmallScreenSettings
{
    // Trigger mode:
    // "AutoSingleSmallScreen" = Automatically active when on 1 display with width < 2560px (e.g. undocked laptop)
    // "AlwaysOn"              = Force Small Screen Mode active on all setups
    // "Disabled"              = Never activate Small Screen Mode automatically
    public string TriggerMode { get; set; } = "AutoSingleSmallScreen";

    // Option 1 (Enabled by default): Auto-shrink native Windows desktop icons & use compact 0-gap grid on small screens
    public bool AutoSmallIcons { get; set; } = true;
    public int SmallIconSizePx { get; set; } = 32;
    public int DockedIconSizePx { get; set; } = 0; // 0 = auto-captured from current docked/large size before shrinking
    public bool IsCurrentlyShrunkToSmall { get; set; } = false;
    public bool CompactZeroGapColumns { get; set; } = true;

    // Option 2 (Enabled by default): Collapsible / Scrollable Roll-Up Desktop Drawers on small screens
    public bool ShowRollUpDrawers { get; set; } = true;
    public bool ExpandDrawersOnHover { get; set; } = false;
    public bool AutoHideNativeIconsWithDrawers { get; set; } = false;
    public bool DidAutoHideNativeIcons { get; set; } = false;

    // Option 3 (Configurable option, OFF by default): Double-click empty desktop wallpaper to toggle icons hidden/visible
    public bool DoubleClickDesktopToToggleIcons { get; set; } = false;

    // Option 4 (Configurable option, OFF by default): Auto-group / stack repeated desktop files into Desktop subfolders
    public bool AutoStackRepeatedFiles { get; set; } = false;
    public List<FileStackRule> StackRules { get; set; } = new()
    {
        new FileStackRule { Pattern = "sync_log*", TargetFolderName = "Sync Logs", MinFileCount = 3, Enabled = true },
        new FileStackRule { Pattern = "*.epub;*.pdf", TargetFolderName = "eBooks & PDFs", MinFileCount = 4, Enabled = false }
    };
}

public class FolderPortalConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "Downloads";
    public string FolderPath { get; set; } = string.Empty;
    public int MaxItems { get; set; } = 35;
    public string SortBy { get; set; } = "Date Modified"; // "Date Modified" or "Name (A-Z)"
    public bool Enabled { get; set; } = true;
}

public class SavedWindowPlacement
{
    public string ProcessName { get; set; } = string.Empty;
    public string WindowTitle { get; set; } = string.Empty;
    public string ClassName { get; set; } = string.Empty;
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool IsMaximized { get; set; }
}

public class WindowWorkspaceSnapshot
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Workspace Snapshot";
    public DateTime SavedAt { get; set; } = DateTime.Now;
    public string MonitorSignature { get; set; } = string.Empty;
    public string MonitorSummary { get; set; } = string.Empty;
    public bool AutoRestoreOnMonitorMatch { get; set; } = true;
    public List<SavedWindowPlacement> Windows { get; set; } = new();
}

public class EnhancementSettings
{
    public bool MigratedDefaultsV1 { get; set; } = false;

    // Enhancement 2 (Enabled by default): Real website favicons for .url bookmarks in Drawers & Menus
    public bool EnableWebLinkFavicons { get; set; } = true;

    // Enhancement 3 (Enabled by default): Global Instant Search Spotlight Hotkey
    public bool EnableGlobalSearchHotkey { get; set; } = true;
    public string GlobalSearchHotkeySpec { get; set; } = "Ctrl+Alt+Space"; // "Ctrl+Alt+Space", "Alt+Space", "Ctrl+Shift+Space"

    // Enhancement 4 (Enabled by default): Live Folder Portals (e.g. Downloads, Repo, NAS) in Drawers & Menus
    public bool EnableFolderPortals { get; set; } = true;
    public List<FolderPortalConfig> FolderPortals { get; set; } = new();

    // Enhancement 5 (Enabled by default): Multi-Monitor Open App Window Layout Snapshots & Auto-Restore on Dock
    public bool EnableWindowLayoutSnapshots { get; set; } = true;
    public bool AutoRestoreWindowsOnDock { get; set; } = true;
    public List<WindowWorkspaceSnapshot> WindowSnapshots { get; set; } = new();

    // Enhancement 6 (Enabled by default): Stale Desktop File Age Sweep into Desktop Archive folder
    public bool EnableStaleFileAgeSweep { get; set; } = true;
    public int StaleFileDaysThreshold { get; set; } = 30;
    public string StaleFileExtensions { get; set; } = ".log;.tmp;.bak;.old";
    public string StaleArchiveFolderName { get; set; } = "Desktop Archive";
}

public class AppState
{
    public string ActiveProfileId { get; set; } = string.Empty;

    // Background mode:
    // "Overlay" = Show Background for All (Live Desktop Overlay)
    // "Wallpaper" = Show Background for All (Wallpaper Integration - Behind Icons)
    // "Both" = Both Overlay + Wallpaper
    // "EditOnly" = Show Background Only When Unlocked/Editing
    // "Hidden" = Hide All Backgrounds
    public string AreaBackgroundMode { get; set; } = "Overlay";

    public bool AreZonesLocked { get; set; } = true;
    public string TargetMonitorDeviceName { get; set; } = string.Empty;
    public string TargetMonitorStableId { get; set; } = string.Empty;
    public bool GatherAllMonitorsIconsToTarget { get; set; } = true;
    public bool AutoArrangeOnDesktopChange { get; set; } = true;
    public bool UseDesktopContextMenu { get; set; } = true;
    public bool AutoRestoreOnDisplayChange { get; set; } = true;
    // "RememberSetupOrHide" = Switch to saved layout for the active monitor setup if one exists; fallback to hiding offline monitor boxes
    // "HideOfflineOnly" = Always keep current layout and simply hide gray boxes for disconnected monitors
    public string DisconnectedMonitorMode { get; set; } = "RememberSetupOrHide";
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool StartMinimizedToTray { get; set; } = false;
    public bool RunAtWindowsStartup { get; set; } = false;

    // Startup update check mode:
    // "AutoInstall" = Check GitHub Releases on startup and automatically download & install updates
    // "NotifyOnly"  = Check GitHub Releases on startup and prompt before installing
    // "Disabled"    = Do not check automatically on startup
    public string StartupUpdateMode { get; set; } = "AutoInstall";

    // Desktop Grid geometry (auto-calibrated from Windows SysListView32 spacing + screen work area)
    public int GridCols { get; set; } = 20;
    public int GridRows { get; set; } = 9;
    public int CellWidthPx { get; set; } = 96;
    public int CellHeightPx { get; set; } = 104;
    public int GridOffsetX { get; set; } = 12;
    public int GridOffsetY { get; set; } = 12;

    public SystemAreaSettings SystemArea { get; set; } = new();
    public PerspectiveSettings Perspective { get; set; } = new();
    public SmallScreenSettings SmallScreen { get; set; } = new();
    public EnhancementSettings Enhancements { get; set; } = new();
    public List<CustomAreaConfig> CustomAreas { get; set; } = new();
    public Dictionary<string, MonitorWorkspaceCache> MonitorCaches { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<IconLayout> Layouts { get; set; } = new();
    public List<DesktopProfile> Profiles { get; set; } = new();
    public IconLayout? UndoSnapshot { get; set; }
    public string? OriginalWallpaperBackupPath { get; set; }
}
