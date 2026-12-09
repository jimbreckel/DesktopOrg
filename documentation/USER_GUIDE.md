# DesktopOrg User Guide

This guide explains how to use **DesktopOrg**, including how to use the interactive **`?` hover tooltips**, configure **Ultrawide Side Perspectives**, declutter laptop screens with **Small Screen & Laptop Mode** and **Roll-Up Drawers**, use **Smart Desktop Enhancements** (`Ctrl+Alt+Space` Spotlight Search, Website Favicons, Live Folder Portals, Open App Window Snapshots, and Stale File Age Sweep), manage multi-monitor **Desktop Gray Boxes**, and keep DesktopOrg updated automatically from GitHub Releases.

---

## 1. Plain-English Terminology Guide (ReDesk vs. DesktopOrg)

Every section and setting in **DesktopOrg** replaces confusing **ReDesk** labels with plain English and includes a circular **`?` hover badge** that displays an instant explanation (`50ms` hover delay).

| Confusing ReDesk Term | DesktopOrg Plain-English Term | What It Actually Does |
| :--- | :--- | :--- |
| **`Save Change`** | **`Apply & Organize Desktop`** | Immediately snaps icons inside your Gray Boxes into clean grid cells, sorts all remaining icons on your desktop, and updates the System Tray and Desktop Right-Click menus. |
| **`Main Screen`** | **`1. Desktop Layout Preview`** | An interactive grid map of your selected monitor. Colored dots show your current desktop icons (**Blue** = App Shortcuts, **Orange** = Folders & Local Files, **Purple** = Internet Shortcuts `.url`), and gray rectangles show your Gray Boxes. |
| *(Not in ReDesk)* | **`Target Screen` & `Pull icons from all screens`** | Lets you pick which monitor in a multi-monitor setup you are viewing and configuring, and lets you place Gray Boxes on any monitor. |
| **`Custom Areas`** (`Fixed`, `Plan`, `Ongoing`, `Finish`) | **`2. Desktop Gray Boxes (Zones)`** | Shaded translucent gray boxes on your desktop wallpaper where you can group icons manually (by dragging icons into them) or automatically by file type. |
| **`System Area`** | **`3. Main Desktop Sorting (Outside Boxes)`** | Controls how all desktop icons outside your Gray Boxes are organized on the left side of your screen. |
| **`Separate Files and Shortcuts`** | **`Split App Shortcuts, Folders/Files & Web Links into Separate Column Groups`** | Separates your icons into up to 3 distinct column groups (**App Shortcuts `.lnk/.exe`**, **Folders & Local Files**, and **Internet Shortcuts `.url`**) with an optional **1-column empty gap** between groups. |
| **`Special Shortcut Setting of System Area`** | **`Pinned & Locked Desktop Icons`** | Pins specific icons (like `Recycle Bin` or `Microsoft Edge`) to the top-left spot, bottom-left corner, or locks them in place so auto-organize never moves them. |
| **`Areas Background Setting`** | **`4. Desktop Integration & Behavior`** | Controls how Gray Boxes are rendered on your desktop (`Show Gray Boxes (Desktop Hook Layer)`, `Wallpaper Integration`, `Both`, `Show Only When Unlocked`, or `Hide`), plus `Monitor Setup Switch Mode` and `Windows Right-Click Menu`. |

---

## 2. Multi-Monitor Setup, Per-Monitor Gray Boxes & Layout Memory per Monitor Setup

If you have multiple monitors (for example, a 4-monitor setup with `Monitor 1: Left - PHL 278E9Q (1920x1080)`, `Monitor 2: Main - Z34B (3440x1440) [Primary]`, `Monitor 3: Right 1 - PHL 278E9Q (1920x1080)`, and `Monitor 4: Right 2 (1536x864)`):

1. **Generated Friendly Monitor Names**:
   - DesktopOrg automatically queries Windows Display Configuration (`QueryDisplayConfig` / `DisplayConfigGetDeviceInfo`) to generate descriptive names for every monitor including its spatial position, hardware model, resolution, and `[Primary]` tag.
2. **Define Gray Boxes on Any Monitor**:
   - In **Section 1 (`Desktop Layout Preview`)**, select any monitor in the **`Target Screen`** dropdown.
   - The preview grid immediately switches to that monitor's exact grid dimensions, color-coded icon dots (`Blue` = App Shortcuts, `Orange` = Folders & Local Files, `Purple` = Internet Shortcuts `.url`), and Gray Boxes.
   - Any new Gray Box you add with **`+ Add Gray Box`** is created on the currently selected monitor.
   - You can also expand any existing Gray Box in **Section 2** and change its **`Screen / Monitor`** dropdown to move it to another monitor, or click **`Unlock Desktop Boxes`** to drag a Gray Box directly from one monitor to another on your wallpaper!
3. **Remember Layout per Monitor Setup + Graceful Disconnect Fallback (`Monitor Dock / Switch Mode`)**:
   - In **Section 4 (`Desktop Integration & Behavior`)**, **`Monitor Dock / Switch Mode`** is a mutually exclusive radio selection defaulting to **`Auto-restore saved layout per monitor setup (fallback: hide offline)`**:
     - Whenever you click **`Apply & Organize Desktop`** (or save a snapshot in **Section 5** with **`Auto-Restore on Setup`** checked), DesktopOrg saves your complete icon positions, per-monitor caches, and Gray Boxes for your current display configuration (`MonitorSignature`).
     - If you switch between different monitor setups (for example, undocking from a 4-monitor desk setup to a 1-monitor or 2-monitor setup, and later reconnecting your 4 monitors), DesktopOrg automatically recognizes the connected monitor signature and restores the saved layout for that exact monitor setup.
     - **Fallback / Keep Current Option**: If no saved layout exists for a newly connected/disconnected monitor combination (or if you select the **`Keep current layout & only hide offline monitor boxes`** radio option), DesktopOrg safely hides any Gray Boxes belonging to unplugged monitors without deleting them or clumping them onto your remaining screen, and automatically restores them the moment that monitor is plugged back in.
4. **Hierarchical Monitor Menu (System Tray & Desktop Right-Click Context Menu)**:
   - Both the **System Tray right-click menu** and the **Windows Desktop right-click context menu** (`DesktopOrg`) organize all of your desktop items directly under each monitor's generated name:
     - **`Monitor 2: Main - Z34B (3440x1440) [Primary]`**
       - **`App Shortcuts (45)`** $\rightarrow$ clickable application & system shortcuts with real icons
       - **`Folders & Local Files (11)`** $\rightarrow$ clickable folders & local documents/files with real icons
       - **`Internet Shortcuts (.url) (39)`** $\rightarrow$ clickable web bookmarks grouped by website domain (`google.com`, `microsoft.com`, etc.) and `All Internet Shortcuts (A-Z)`
       - **`Gray Box: Fixed`**, **`Gray Box: Plan`**, **`Gray Box: Ongoing`**, **`Gray Box: Finish`** $\rightarrow$ clickable items inside each Gray Box on that monitor
     - **`Monitor 1: Left - PHL 278E9Q (1920x1080)`**
       - **`App Shortcuts`**, **`Folders & Local Files`**, **`Internet Shortcuts (.url)`**, and any **`Gray Boxes`** on Monitor 1
   - Clicking any group or item in the Windows Desktop right-click menu or System Tray menu immediately opens the full icon-rendered popup or launches the selected application, folder, file, or website! Even if a monitor is currently unplugged (`Offline — Cached`), its cached Desktop Groups and Gray Box items remain accessible in the menu.
5. **Windows 10/11 Virtual Desktop Support**:
   - Expand any Gray Box in **Section 2** and use the **`Virtual Desktop`** dropdown to show that Gray Box on **`All Virtual Desktops (*)`** *(default)* or scope it to a specific Windows Virtual Desktop (`Desktop 1`, `Desktop 2`, etc.).
6. **`Pull icons from all screens`**:
   - When **unchecked** *(recommended when using multiple monitors)*, each monitor keeps and organizes its own desktop icons independently.
   - When **checked**, clicking **`Apply & Organize Desktop`** gathers loose desktop icons onto your selected Target Screen (while still respecting Gray Boxes placed on other monitors).
7. **`Start DesktopOrg automatically when computer starts (in System Tray)`**:
   - Located in the top Quick-Setup card under **Section 1** (as well as in **Section 4** and the **System Tray right-click menu**).
   - When **checked**, DesktopOrg registers itself in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (`DesktopOrg.exe --tray`).

---

## 3. Deleting Default Gray Boxes (`Fixed`, `Plan`, `Ongoing`, `Finish`) & Creating Custom Boxes

`Fixed`, `Plan`, `Ongoing`, and `Finish` are only the initial defaults. You have full control over them in **Section 2 (`2. Desktop Gray Boxes (Zones)`)**:

### Delete One or All Default Boxes
- **Delete a Single Box**: Click the red **`✕`** button on the left side of `Fixed`, `Plan`, `Ongoing`, or `Finish`.
- **Delete All Boxes at Once**: Click the red **`Clear All Boxes`** button in the Section 2 header.
- **Load Category Auto-Sort Boxes**: Click **`Load Category Boxes`** to replace the default boxes with two automatic boxes on the right side of your screen:
  - **`Folders & Files`** (automatically collects all folders and local documents/files)
  - **`Web Links (.url)`** (automatically collects all Chrome/Edge `.url` web bookmarks)
- **Restore Default 4**: Click **`Reset Default 4`** anytime to bring back `Fixed`, `Plan`, `Ongoing`, and `Finish`.

### Create Your Own Custom Gray Box
1. In the **New Box Name** bar in Section 2, type any title (e.g., `Projects`, `Work Docs`, `Bookmarks`, `Clients`).
2. Choose **Which Icons Go Here?**:
   - **`Manual (Drop Icons Here)`**: Any desktop icon you physically drag onto this Gray Box on your wallpaper will snap into and stay inside this box.
   - **`Folders & Files`**: Automatically pulls all desktop folders and local files (`.pdf`, `.epub`, `.txt`, `.docx`, scripts, etc.) into this box.
   - **`Web Links (.url)`**: Automatically pulls all browser web bookmarks (`.url`) into this box.
   - **`Folders`**, **`Shortcuts`**, **`Documents`**, **`Media`**, or **`Code & Archives`**: Automatically pulls that specific category into this box.
3. Click **`+ Add Gray Box`**.
4. Drag the new box on the **Desktop Layout Preview** grid (or click **`Unlock Desktop Boxes`** at the top right to drag and resize the box directly on your desktop wallpaper), then click **`Apply & Organize Desktop`**.

### Customize a Gray Box's Appearance, Monitor, Virtual Desktop & Sorting
Click any Gray Box row in Section 2 to expand its settings:
- **Box Title**: Rename the box at any time (updates live on your desktop).
- **Screen / Monitor**: Move the Gray Box to any connected monitor (`Monitor 1`, `Monitor 2`, `Monitor 3`, `Monitor 4`).
- **Virtual Desktop**: Show on `All Virtual Desktops (*)` or scope to a specific Windows 10/11 Virtual Desktop.
- **Which Icons Go Here?**: Switch between `Manual (Drop Icons Here)` and automatic category rules.
- **Sort Icons Inside Box**: Choose `Keep Grid Position` (preserves where you dropped each icon inside the box), `Name (A-Z)`, or `Date Modified`.
- **Box Shade (Gray Color)**: Choose `Classic Slate Gray`, `Charcoal Dark Gray`, `Deep Obsidian`, `Warm Gray`, `Cool Steel Gray`, or `Forest Slate`.
- **Box Opacity (25% – 90%)**: Adjust how translucent or solid the smoked-gray background appears over your wallpaper.
- **Title Position**: Choose `Center` (watermark style), `Top-Left` (header style), or `Hidden`.

---

## 4. Splitting App Shortcuts, Folders/Files & Internet Shortcuts on the Main Desktop

In **Section 3 (`3. Main Desktop Sorting (Outside Boxes)`)**, DesktopOrg separates browser bookmarks (`.url`), folders/files, and application shortcuts (`.lnk`):

1. **`Split App Shortcuts, Folders/Files & Web Links into Separate Column Groups`** *(checked by default)*:
   - **Group 1 — System Icons & App Shortcuts (`.lnk` / `.exe`)** *(Blue dots in preview)*: Placed in the left-most columns (`Control Panel`, `This PC`, `Recycle Bin`, followed by your application shortcuts sorted A–Z or by Date Modified).
   - **Group 2 — Folders & Local Files** *(Orange dots in preview)*: Starts in a new column to the right of your App Shortcuts, placing folders first (`devart`, `Elastic Tabstops`, etc.) followed by local files (`.pdf`, `.epub`, `.txt`, `.bat`, `.ps1`, `.cfg`).
   - **Group 3 — Internet Shortcuts (`.url`)** *(Purple dots in preview)*: Places all Chrome/Edge `.url` web links into their own dedicated columns to the right of your Folders & Local Files.
2. **`Leave 1 empty column gap between each group`** *(checked by default)*:
   - Leaves 1 blank vertical column on your wallpaper between **App Shortcuts**, **Folders & Local Files**, and **Internet Shortcuts (`.url`)** so you can visually distinguish each group at a glance.
3. **`Web Links (.url) Group` Dropdown**:
   - Choose between **`Separate Group (Own Columns)`** *(default)*, **`Group with Files`**, or **`Group with App Shortcuts`**.
4. **`Sort Web Links (.url) By` Dropdown**:
   - **`Domain (A-Z)`** *(default)*: Parses the target `URL=` inside each `.url` internet shortcut and groups your bookmarks alphabetically by website domain (e.g., all `google.com` links together, `microsoft.com` links together, `pypi.org` links together, `salesforce.com` links together, `stackoverflow.com` links together).
   - **`Domain (Most Links First)`**: Groups bookmarks by website domain with your most frequently bookmarked domains placed first.
   - **`Name (A-Z)`** / **`Date Modified`**: Sorts web links by title or file modification date.
   - *(Tip: Hover over any colored dot in the **Desktop Layout Preview** to see that icon's name, category, and parsed domain!)*

---

## 5. Installing on This Computer or Other Computers (`Install-DesktopOrg.ps1` & In-App Button)

DesktopOrg is compiled as a **self-contained single-file executable** (`dist\DesktopOrg.exe`), meaning you can copy `dist\DesktopOrg.exe` (and `Install-DesktopOrg.ps1`) to **any Windows 10 or Windows 11 computer** and run it immediately without needing to install .NET first.

To install DesktopOrg permanently into your user profile (no Administrator privileges required), you can use **either** the in-app button or the PowerShell installer script:

### Option A — Click `Install to Programs & Start Menu` Inside the App
1. Open `DesktopOrg.exe` on any computer.
2. In the top Quick-Setup card under **Section 1**, click **`Install to Programs & Start Menu`**.
3. DesktopOrg will automatically:
   - Copy `DesktopOrg.exe` to **`%LocalAppData%\Programs\DesktopOrg\DesktopOrg.exe`**
   - Create a **`DesktopOrg` shortcut in your Windows Start Menu** (`%AppData%\Microsoft\Windows\Start Menu\Programs\DesktopOrg.lnk`)
   - Point **Windows Startup (`HKCU\...\Run\DesktopOrg`)** and the **Windows Desktop Right-Click Context Menu (`HKCU\Software\Classes\Directory\Background\shell\DesktopOrg`)** to `%LocalAppData%\Programs\DesktopOrg\DesktopOrg.exe`

### Option B — Run `Install-DesktopOrg.ps1`
```powershell
powershell -ExecutionPolicy Bypass -File .\Install-DesktopOrg.ps1
```
To uninstall later:
```powershell
powershell -ExecutionPolicy Bypass -File .\Uninstall-DesktopOrg.ps1
```

---

## 6. Saving & Restoring Desktop Backups (`Undo` & `Saved Backups`)

- **Instant `Undo`**: Every time you click **`Apply & Organize Desktop`**, DesktopOrg saves an Undo snapshot first. Click **`Undo`** on the top bar (or in the System Tray menu) to revert to your previous icon positions.
- **Named Desktop Backups (Section 5 -> `Saved Desktop Backups & Layouts`)**:
  - When DesktopOrg first runs, it automatically preserves **`Initial Desktop Backup`** containing your original icon coordinates.
  - Each saved layout also records your monitor configuration (`MonitorSignature`) and includes an **`Auto-Restore on Setup`** checkbox so switching between docked and undocked monitor setups automatically restores your preferred layout.

---

## 7. Ultrawide Side Perspectives (`21:9` / `32:9` Monitors)

Located right below the **Desktop Layout Preview** canvas (and in the **System Tray right-click menu**), **Ultrawide Side Perspectives** turns the outer Left and Right edges of an ultrawide display into peripheral perspective wings while keeping the center focus zone at `100%` normal size:

1. **Real-Time Edge-Taper Scaling**:
   - When **`Enable Ultrawide Side Perspectives`** is checked *(ON by default; waits in Standby until an ultrawide monitor is connected, or pick any specific monitor in `Perspective Monitor` to use on a standard display)*, dragging any resizable window into the Left or Right perspective wing smoothly shrinks the window as it moves toward the outer bezel.
   - Dragging a scaled window back into the center focus zone smoothly restores it to `100%` of its exact original dimensions.
   - **Maximizing Still Uses the Whole Monitor**: Maximizing any app (`Win + Up` or the Maximize button) always fills `100%` of the monitor's usable work area, and the **Windows Taskbar is never affected**.
2. **Customizable Wing Settings** *(expand `Side Perspective Wing & Scaling Settings`)*:
   - **`Perspective Monitor`**: `Auto-Detect Ultrawide Monitors (21:9 / 32:9)` *(default)* or any specific connected monitor.
   - **`Side Wing Width (each side)`**: `15% – 45%` *(default `25%` left wing + `50%` full-size center + `25%` right wing)*.
   - **`Min Size at Outer Edge`**: `25% – 80%` *(default `45%` of original window dimensions at the bezel)*.
   - **`Perspective Taper Curve`**: Choose `Smooth Perspective (Ease-In-Out)`, `Linear Taper`, or `Deep Edge Perspective (Curved Horizon)`.
   - **`Show translucent perspective wing guides & live % badge while dragging`**: Displays subtle blue wing horizon lines and a live scale badge while dragging a window.
3. **Wing Auto-Stacking & Wing ↔ Center Quick-Swap (`Ctrl+Alt+S`)**:
   - **`Auto-stack multiple windows vertically inside the same Side Perspective wing`** *(ON by default)*: When 2 or more windows are parked in the same Left or Right wing, DesktopOrg automatically tiles them vertically top-to-bottom inside that wing's `WorkArea` so parked chat/reference windows never overlap.
   - **`Enable Wing ↔ Center quick-swap hotkey (Ctrl+Alt+S)`** *(ON by default)*: Press **`Ctrl + Alt + S`** (or click **`Swap Wing ↔ Center`** in Settings or the System Tray) to promote a scaled side-wing window to `100%` size in the center focus zone while parking the previous center window neatly in the vacated side wing.
   - Click **`Restore Scaled Windows`** anytime to return all scaled windows to `100%` size immediately.

---

## 8. Small Screen & Laptop Mode

Located below Ultrawide Side Perspectives, **Small Screen & Laptop Mode** automatically detects when you are undocked on a single laptop screen (`< 2560px` width) and reverts cleanly when you dock back to your multi-monitor desk:

- **Trigger Modes**: `Auto on Laptop / Single Screen` *(default)*, `Always Active (All Screens)`, or `Disabled`.
- **1. Native Desktop Icons on Small Screens (3-Way Radio Selection)**:
  - **`Auto-shrink native desktop icons on small screens`** *(default)*: Automatically shrinks native Windows desktop icons to **`32px`** (configurable: `24px`, `28px`, `32px`, `36px`) with optional **`Compact 0-gap columns`**, and remembers your docked icon size (`48px`+) so it restores automatically when docked.
  - **`Auto-hide native desktop icons on laptop`**: Hides wallpaper icons completely while on your laptop so you can work from a clean wallpaper using Roll-Up Drawers & Spotlight Search (automatically unhides them when docked).
  - **`Keep standard docked icon size`**: Leaves native Windows icon sizing untouched.
- **2. Collapsible Roll-Up Desktop Drawers** *(ON by default)*:
  - Places a draggable dark-glass pill at the top-right of your desktop with four searchable tabs: **`⚡ Apps`**, **`📁 Files`**, **`🌐 Web`** (grouped by domain with full untruncated titles and website favicons), and **`📂 Portals`**.
  - Includes quick header buttons for **`🔍` (Instant Search Spotlight)**, **`📌` (Pin drawer open)**, and **`👁` (Hide/Show native desktop icons)**, plus an option to **`Roll open on mouse hover`**.
- **3. Double-Click Empty Wallpaper to Hide / Show All Desktop Icons**:
  - When enabled, double-clicking any empty spot on your desktop wallpaper instantly toggles native desktop icons off/on for a clean wallpaper view.
- **4. Auto-Group Repeated Desktop Files into Subfolders**:
  - Groups `3+` top-level desktop files matching wildcard patterns (default: `sync_log*` → `Desktop\Sync Logs`) right inside your Desktop folder (safe for OneDrive sync, never touches `.lnk` or `.url` shortcuts), with manual **`Group Now`** and **`Unpack`** buttons.

---

## 9. Smart Desktop Enhancements (All Enabled by Default & Configurable)

Every feature in the **Smart Desktop Enhancements** card is turned **ON by default**, includes an interactive **`?` hover badge**, and can be individually enabled, disabled, or customized:

1. **Website Favicons for `.url` Bookmarks**:
   - Downloads and caches real website domain icons (`%LocalAppData%\DesktopOrg\favicons\{domain}.png`) in the background so `.url` bookmarks display real site icons across **Roll-Up Drawers**, **Instant Search Spotlight**, **System Tray menus**, and **Desktop Right-Click popups**. Click **`Refresh Favicons`** anytime to re-fetch missing icons.
2. **Global Instant Search Spotlight (`Ctrl + Alt + Space`)**:
   - Press **`Ctrl + Alt + Space`** anywhere in Windows (or click **`🔍`** on the Roll-Up Drawer Bar, **`🔍 Open Search`** in Settings, or **`🔍 Instant Search Spotlight`** in the System Tray) to open a centered dark-glass launcher.
   - Fuzzy-searches across **all desktop apps**, **local files & folders**, **`.url` bookmark titles & domains**, **offline-monitor cached items**, and **Live Folder Portals**.
   - Use **`↑` / `↓`** to navigate, **`Enter`** to launch, or **`Esc`** to dismiss. You can change the global shortcut between `Ctrl + Alt + Space`, `Ctrl + Shift + Space`, and `Alt + Space`, or uncheck the toggle to disable the hotkey.
3. **Live Folder Portals (`📂 Portals`)**:
   - Pre-seeded with **`Downloads`** and **`GitHub Repos`** (or **`Documents`**), and supports adding any local folder or SMB network share (such as `\\NAS\...`) via **`Browse...`** + **`+ Add`**.
   - Exposes live folder contents inside the **`📂 Portals`** tab of the Roll-Up Drawer Bar, in **Instant Search Spotlight**, and in the **System Tray `Folder Portals` submenu** — without copying or syncing extra files onto your OneDrive Desktop.
4. **Multi-Monitor Open App Window Layout Snapshots**:
   - Click **`Save Open Windows`** (or use **`App Window Workspaces -> Save Current Open App Windows Layout`** in the System Tray) to record the positions, sizes, and maximized states of all open top-level application windows for your current monitor setup (`MonitorSignature`).
   - All restored windows are clamped strictly to each monitor's `WorkArea` so the Windows Taskbar is never covered.
   - Keep **`Auto-restore matching open app window positions when docking monitors`** checked to automatically reposition open apps whenever your docked monitors reconnect.
5. **Stale Desktop File "Age Sweep" Hygiene Rule**:
   - Automatically moves untouched top-level desktop files matching **`Extensions`** *(default: `.log;.tmp;.bak;.old`)* that have not been modified in **`Untouched Days`** *(default: `30` days)* into **`Desktop\Desktop Archive`** whenever you organize your desktop (or click **`Sweep Now`**).
   - Stays `100%` inside your OneDrive Desktop directory, never touches `.lnk`/`.url` shortcuts or folders, and includes a 1-click **`Unpack Archive`** button to restore archived files back onto the top-level Desktop.

---

## 10. Automatic GitHub Releases Updates

In **Section 4 (`Desktop Integration & Behavior -> Updates on Startup`)** (and via **`Check for Updates...`** in the System Tray menu):
- **`Check & Auto-Install Updates (Recommended)`** *(default)*: Checks GitHub Releases shortly after startup, verifies the asset's SHA-256 hash when published, installs newer releases automatically, and restarts DesktopOrg in place.
- **`Check & Prompt Before Installing`**: Prompts you with the new version tag and release title before downloading.
- **`Disabled (Manual Check Only)`**: Only checks when you click **`Check Now`**.
