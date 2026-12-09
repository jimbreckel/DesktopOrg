<p align="center">
  <img src="Assets/DesktopOrg.png" alt="DesktopOrg Logo" width="96" />
</p>

<h1 align="center">DesktopOrg</h1>

<p align="center">
  <strong>Native Windows 10 / 11 Desktop Icon & Translucent Gray Box Organizer</strong><br/>
  Built with <code>.NET 9</code> (WPF + WinForms System Tray + Win32 / COM Shell Interop)
</p>

---

**DesktopOrg** is a fast, lightweight Windows desktop icon, window workspace, and translucent border-box ("Desk Zone") organizer engineered for **Windows 10 and Windows 11 (including 24H2 Build 26100 / 26300+)**. It combines multi-monitor layout memory, **Ultrawide Side Perspectives** (live edge-taper window scaling, vertical wing auto-stacking, and `Ctrl+Alt+S` center swap), **Small Screen & Laptop Mode** (auto-small native icons, collapsible Roll-Up Drawers, double-click wallpaper hide), **Instant Search Spotlight (`Ctrl+Alt+Space`)**, **Live Folder Portals**, **Real Website Favicons**, **Multi-Monitor App Window Layout Snapshots**, and **OneDrive-safe Desktop Hygiene Rules**.

## Documentation & Links

- **[User Guide (`documentation/USER_GUIDE.md`)](documentation/USER_GUIDE.md)** — Plain-English guide to every setting, `?` hover tooltips, custom Gray Boxes, multi-monitor behavior, and CLI flags.
- **[Architecture & Technical Deep-Dive (`documentation/ARCHITECTURE.md`)](documentation/ARCHITECTURE.md)** — Win32/COM `IFolderView` interop, `Progman` overlay ownership, multi-monitor coordinate math, and live watcher internals.
- **[Architecture Diagrams (`documentation/diagrams/`)](documentation/diagrams/)** — Editable Mermaid (`.mmd`) and 4x high-resolution `.png` diagrams.
- **[Installer](Install-DesktopOrg.ps1)** & **[Uninstaller](Uninstall-DesktopOrg.ps1)** — One-click PowerShell scripts (no Administrator rights required).

---

## Key Features

1. **Per-Monitor Translucent Gray Boxes ("Desk Zones")**
   - Place customizable translucent Gray Boxes on **any connected monitor**.
   - Drag, resize, rename, recolor, or lock boxes in place; double-click a box header to collapse/shade it, or hover to auto-expand when **Hover Auto-Expand** is enabled.
   - Assign auto-routing rules (`Folders`, `Files`, `Web Links .url`, `App Shortcuts`, and custom file extensions like `.pdf,.docx` or `*`) so matching desktop items automatically route into specific Gray Boxes.
   - Scope individual Gray Boxes to **All Virtual Desktops (`*`)** or a specific **Windows 10/11 Virtual Desktop**.

2. **Multi-Monitor Topology Memory & Offline Monitor Cache**
   - Automatically remembers separate icon and Gray Box layouts per monitor setup (`MonitorSignature`, e.g., docked multi-monitor desk vs. undocked laptop screen).
   - When a display is unplugged, its Gray Boxes and desktop icons remain accessible via an `(Offline — Cached)` submenu in both the System Tray and Desktop Right-Click menus.

3. **Three-Group Desktop Separation & Domain Sorting**
   - Organizes unboxed desktop icons into three distinct groups with an optional 1-column blank separator gap:
     1. **System & App Shortcuts** (`This PC`, `Recycle Bin`, `.lnk`, `.exe`)
     2. **Folders & Local Files** (directories, `.pdf`, `.docx`, `.txt`, `.ps1`, etc.)
     3. **Internet Shortcuts (`.url`)**
   - **Domain Grouping for `.url` Bookmarks**: Parses `URL=` targets inside `.url` files and groups web links by domain (`Domain (A-Z)` or `Domain (Most Links First)`).

4. **Hierarchical Monitor Menus (System Tray & Desktop Right-Click Menu)**
   - Queries hardware EDID monitor names via Win32 `QueryDisplayConfig` (e.g., `Monitor 1: Left - PHL 278E9Q`, `Monitor 2: Main - Z34B [Primary]`).
   - Provides instant access to every desktop item and Gray Box grouped by monitor directly from the **System Tray icon** and the **Windows Desktop Right-Click Context Menu**.

5. **Two-Pass Collision-Free Icon Positioning & Undo History**
   - Positions desktop icons via `IFolderView::SelectAndPositionItems` in two passes calibrated against each monitor's usable work area so Windows Explorer's *"Align icons to grid"* never scrambles bottom-row icons.
   - Automatically snapshots icon coordinates before every arrangement so you can revert with one click (`Undo`).

6. **Ultrawide Side Perspectives (`21:9` / `32:9`)**
   - Smoothly tapers resizable application windows smaller and smaller in real time as you drag them into the Left or Right side perspective wings of an ultrawide display — and smoothly restores them to `100%` original size when dragged back to the center focus zone.
   - **Wing Auto-Stacking**: Automatically tiles 2+ windows vertically inside the same Left or Right wing so parked reference apps never cover each other.
   - **Wing ↔ Center Quick-Swap (`Ctrl+Alt+S`)**: Instantly promotes a scaled side-wing window to `100%` size in the center focus area while parking the previous center window in the vacated wing.
   - **Strict Taskbar Protection**: Never modifies the Windows Taskbar or shell surfaces; maximizing any window still uses `100%` of the monitor's `WorkArea`.

7. **Small Screen & Laptop Mode**
   - Automatically detects when undocked on a single laptop display (`< 2560px`) and declutters crowded desktops, then seamlessly reverts when docked back to your multi-monitor desk:
     1. **Auto-Small Native Icons**: Shrinks native Windows desktop icons (default `32px`) via `IFolderView2` and restores your docked size (`48px`+) automatically when docked.
     2. **Roll-Up Desktop Drawers**: Sleek top-right dark-glass pill with `⚡ Apps`, `📁 Files`, `🌐 Web` (grouped by domain with full titles), and `📂 Portals` tabs plus `🔍`, `📌`, and `👁` quick actions.
     3. **Double-Click Empty Wallpaper to Hide/Show Icons**: Fences-style instant wallpaper peek.
     4. **Repeated File Grouping**: Groups repeated top-level desktop files (e.g., `sync_log*` → `Desktop\Sync Logs`) with 1-click `Unpack`.

8. **Smart Desktop Enhancements (Enabled by Default & Individually Configurable)**
   - **Real Website Favicons**: Caches domain favicons (`%LocalAppData%\DesktopOrg\favicons\`) for `.url` bookmarks in Roll-Up Drawers, Spotlight Search, System Tray, and Right-Click popups.
   - **Global Instant Search Spotlight (`Ctrl+Alt+Space`)**: Keyboard-driven fuzzy launcher across all desktop apps, files, `.url` titles/domains, offline-monitor cached items, and Folder Portals.
   - **Live Folder Portals**: Access `Downloads`, `GitHub Repos` / `Documents`, or custom local/`\\NAS` folders directly from the Roll-Up Drawer (`📂 Portals`), Spotlight Search, and System Tray without adding files to your OneDrive-synced Desktop.
   - **Multi-Monitor Open App Window Layout Snapshots**: Captures and restores open application window positions per `MonitorSignature` (with optional auto-restore on monitor dock).
   - **Stale Desktop File "Age Sweep"**: Automatically sweeps untouched top-level temporary/log files (`.log;.tmp;.bak;.old` older than `30` days by default) into `Desktop\Desktop Archive` with 1-click `Unpack Archive`.

9. **GitHub Releases Auto-Updater & Self-Installing Setup**
   - Checks GitHub Releases on startup (configurable: `AutoInstall`, `NotifyOnly`, or `Disabled`), verifies SHA-256 checksums, installs updates seamlessly, and restarts cleanly.

---

## Quick Start

### Option A: One-Click Installer from GitHub Releases (Recommended)

1. Download **`DesktopOrg-Setup.exe`** from the [**Latest GitHub Release**](https://github.com/jimbreckel/DesktopOrg/releases/latest).
2. Double-click **`DesktopOrg-Setup.exe`** — it automatically installs `DesktopOrg.exe` to `%LocalAppData%\Programs\DesktopOrg`, creates a Start Menu shortcut, registers Windows Startup (`--tray`), adds the cascading **DesktopOrg** menu to the Windows Desktop right-click menu, and launches DesktopOrg.

### Option B: Build from Source

Requires the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) on Windows:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o ./dist
```

### 2. Install for Current User (No Admin Required)

Copies `DesktopOrg.exe` to `%LocalAppData%\Programs\DesktopOrg`, creates a Start Menu shortcut, registers Windows Startup (`--tray`), and adds the cascading **DesktopOrg** menu to the Windows Desktop right-click menu:

```powershell
powershell -ExecutionPolicy Bypass -File .\Install-DesktopOrg.ps1
```

### 3. Command-Line Arguments

| Argument | Description |
| :--- | :--- |
| *(none)* | Launches the DesktopOrg settings window, System Tray icon, hotkeys, and Desktop overlays. |
| `--tray` | Starts minimized directly to the Windows System Tray with overlays, hooks, and hotkeys active. |
| `--organize` / `--apply` | Immediately runs `Apply & Organize Desktop` using your saved rules (signals running instance if already open). |
| `--toggle-perspective` | Toggles **Ultrawide Side Perspectives** on or off (signals running instance if already open). |
| `--popup "<spec>"` | Opens a cursor-positioned native icon/favicon popup menu for a specific monitor, group, or Gray Box. |
| `--launch "<target>"` | Launches a desktop item, file, folder, or URL directly from the Desktop Right-Click menu. |
| `--install` | Runs self-installation into `%LocalAppData%\Programs\DesktopOrg` (also auto-triggered when named `*Setup*.exe`). |

### 4. Uninstall

```powershell
# Remove installed app, Start Menu shortcut, Startup entry, and Desktop Right-Click menu
powershell -ExecutionPolicy Bypass -File .\Uninstall-DesktopOrg.ps1

# Also delete saved layouts & settings in %LocalAppData%\DesktopOrg
powershell -ExecutionPolicy Bypass -File .\Uninstall-DesktopOrg.ps1 -DeleteSavedLayoutsAndSettings
```

---

## Project Structure

```text
DesktopOrg/
├── Assets/                              # Multi-size application icon (.ico & .png)
├── Models/
│   └── AppModels.cs                     # Serializable state, Gray Boxes, Perspective, SmallScreen & Enhancement models
├── Services/
│   ├── DeskManagerService.cs            # Core arrangement engine, monitor layout memory, Folder Portals & Age Sweep
│   ├── DesktopInterop.cs                # Win32 / COM Shell (IFolderView, IFolderView2, SysListView32, EDID) interop
│   ├── DesktopNativeHook.cs             # Desktop watcher, empty-wallpaper double-click hook & Context Menu registry
│   ├── UltrawidePerspectiveService.cs   # WinEvent hook for live edge-taper scaling, Wing Auto-Stacking & Center Swap
│   ├── GlobalHotkeyService.cs           # Win32 HWND_MESSAGE global hotkeys (Ctrl+Alt+Space Spotlight, Ctrl+Alt+S Swap)
│   ├── FaviconService.cs                # Background website domain favicon fetcher & local PNG/WPF cache
│   ├── WindowWorkspaceService.cs        # Open top-level application window snapshot capture & WorkArea-safe restore
│   └── UpdateService.cs                 # GitHub Releases auto-updater with SHA-256 verification & staged self-install
├── Views/
│   ├── DeskZoneWindow.xaml(.cs)         # Per-monitor click-through Desktop Box overlay windows
│   ├── LaptopDrawerBarWindow.xaml(.cs)  # Top-right dark-glass Roll-Up Drawer Bar (Apps / Files / Web / Portals)
│   ├── PerspectiveGuideWindow.xaml(.cs) # Translucent ultrawide horizon guide & live scale % HUD while dragging
│   └── SpotlightSearchWindow.xaml(.cs)  # Global keyboard-driven Instant Search Spotlight launcher
├── documentation/                       # Detailed User Guide, Architecture docs, and Mermaid/PNG diagrams
├── App.xaml(.cs)                        # Single-instance mutex, CLI router, global hotkeys & System Tray menu
├── MainWindow.xaml(.cs)                 # WPF visual editor, monitor preview canvas, settings & (?) help tooltips
├── Install-DesktopOrg.ps1               # Per-user installer script
├── Uninstall-DesktopOrg.ps1             # Per-user uninstaller script
└── LICENSE                              # MIT License
```

---

## License

This project is open source and available under the [MIT License](LICENSE).
