using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MyReDesk.Models;
using MyReDesk.Services;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;

namespace MyReDesk.Views;

public partial class LaptopDrawerBarWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int GWLP_HWNDPARENT = -8;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    private readonly DeskManagerService _service;
    private readonly Dictionary<string, ImageSource?> _iconImageCache = new(StringComparer.OrdinalIgnoreCase);

    private List<DesktopIconItem> _apps = new();
    private List<DesktopIconItem> _files = new();
    private List<DesktopIconItem> _webLinks = new();

    private string _activeTab = string.Empty; // "", "Apps", "Files", "Web", "Portals"
    private bool _isPinned;
    private bool _hasUserDraggedPosition;

    public event Action? IconsVisibilityChanged;

    public LaptopDrawerBarWindow(DeskManagerService service)
    {
        InitializeComponent();
        _service = service;
        SourceInitialized += OnSourceInitialized;
        FaviconService.FaviconsUpdated += OnFaviconsUpdated;
        Closed += (_, _) => FaviconService.FaviconsUpdated -= OnFaviconsUpdated;
        Loaded += (_, _) =>
        {
            PositionTopRightOnMonitor();
            RefreshDrawerContents();
        };
    }

    private void OnFaviconsUpdated()
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (DrawerBodyBorder.Visibility == Visibility.Visible &&
                (_activeTab == "Web" || _activeTab == "Portals"))
            {
                RebuildExpandedList();
            }
        });
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            IntPtr progman = DesktopInterop.GetProgmanHandle();
            if (progman != IntPtr.Zero)
            {
                SetWindowLongPtr64(hwnd, GWLP_HWNDPARENT, progman);
            }

            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            exStyle |= WS_EX_TOOLWINDOW;
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);
        }
    }

    public void EnsureVisibleOnDesktop()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    public void PositionTopRightOnMonitor()
    {
        if (_hasUserDraggedPosition) return;

        var mon = _service.GetTargetMonitor();
        int workX = mon.WorkWidth > 0 ? mon.WorkX : mon.X;
        int workY = mon.WorkHeight > 0 ? mon.WorkY : mon.Y;
        int workW = mon.WorkWidth > 0 ? mon.WorkWidth : mon.Width;

        double dpiScale = GetDpiScale();
        double widthPx = Width * dpiScale;
        int targetPxX = Math.Max(workX + 12, workX + workW - (int)Math.Round(widthPx) - 14);
        int targetPxY = workY + 10;

        Left = targetPxX / dpiScale;
        Top = targetPxY / dpiScale;
    }

    private double GetDpiScale()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            uint dpi = GetDpiForWindow(hwnd);
            if (dpi >= 96 && dpi <= 480)
                return dpi / 96.0;
        }
        var src = PresentationSource.FromVisual(this);
        return src?.CompositionTarget?.TransformToDevice.M11 ?? 1.25;
    }

    public void RefreshDrawerContents()
    {
        var allItems = new List<DesktopIconItem>();
        foreach (var cache in _service.State.MonitorCaches.Values)
        {
            allItems.AddRange(cache.AppShortcuts);
            allItems.AddRange(cache.FoldersAndFiles);
            allItems.AddRange(cache.WebLinks);
        }
        foreach (var area in _service.State.CustomAreas)
        {
            allItems.AddRange(area.CachedItems);
        }

        // Deduplicate by key; fallback to live read if cache is empty
        var deduped = allItems
            .GroupBy(DeskManagerService.GetIconKey, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();

        if (deduped.Count == 0)
        {
            deduped = DesktopInterop.GetDesktopIcons();
        }

        DeskManagerService.SplitIconsIntoThreeGroups(
            deduped,
            _service.State.SystemArea,
            out _apps,
            out _files,
            out _webLinks);

        AppsTabBtn.Content = $"⚡ Apps ({_apps.Count})";
        FilesTabBtn.Content = $"📁 Files ({_files.Count})";
        WebTabBtn.Content = $"🌐 Web ({_webLinks.Count})";

        if (_service.State.Enhancements.EnableWebLinkFavicons && _webLinks.Count > 0)
        {
            FaviconService.PrefetchDomainsInBackground(_webLinks.Select(w => w.WebDomain));
        }

        _service.EnsureDefaultFolderPortals();
        bool showPortals = _service.State.Enhancements.EnableFolderPortals;
        int portalCount = _service.State.Enhancements.FolderPortals.Count(p => p.Enabled);
        PortalsTabBtn.Visibility = showPortals ? Visibility.Visible : Visibility.Collapsed;
        PortalsTabBtn.Content = $"📂 Portals ({portalCount})";
        if (!showPortals && _activeTab == "Portals")
        {
            CollapseDrawer();
        }

        UpdateHeaderButtonStyles();

        if (!string.IsNullOrEmpty(_activeTab))
        {
            RebuildExpandedList();
        }
    }

    private void UpdateHeaderButtonStyles()
    {
        StyleTabButton(AppsTabBtn, _activeTab == "Apps");
        StyleTabButton(FilesTabBtn, _activeTab == "Files");
        StyleTabButton(WebTabBtn, _activeTab == "Web");
        StyleTabButton(PortalsTabBtn, _activeTab == "Portals");

        PinDrawerBtn.Background = _isPinned
            ? new SolidColorBrush(Color.FromRgb(0x1D, 0x4E, 0xD8))
            : new SolidColorBrush(Color.FromRgb(0x1E, 0x29, 0x3B));
        PinDrawerBtn.Foreground = _isPinned ? Brushes.White : new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));

        bool iconsVisible = DesktopInterop.AreDesktopIconsVisible();
        ToggleIconsBtn.Content = iconsVisible ? "👁" : "👁‍🗨";
        ToggleIconsBtn.Background = iconsVisible
            ? new SolidColorBrush(Color.FromRgb(0x1E, 0x29, 0x3B))
            : new SolidColorBrush(Color.FromRgb(0x03, 0x69, 0xA1));
        ToggleIconsBtn.ToolTip = iconsVisible
            ? "Hide native Windows Desktop icons (clean wallpaper)"
            : "Show native Windows Desktop icons";
    }

    private static void StyleTabButton(Button btn, bool active)
    {
        if (active)
        {
            btn.Background = new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB));
            btn.BorderBrush = new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA));
            btn.Foreground = Brushes.White;
        }
        else
        {
            btn.Background = Brushes.Transparent;
            btn.BorderBrush = Brushes.Transparent;
            btn.Foreground = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0));
        }
    }

    private void SelectOrToggleTab(string tabName, bool fromHover = false)
    {
        if (fromHover)
        {
            if (!_service.State.SmallScreen.ExpandDrawersOnHover)
                return;
            if (_activeTab == tabName && DrawerBodyBorder.Visibility == Visibility.Visible)
                return;
        }
        else if (_activeTab == tabName && DrawerBodyBorder.Visibility == Visibility.Visible)
        {
            CollapseDrawer();
            return;
        }

        _activeTab = tabName;
        DrawerBodyBorder.Visibility = Visibility.Visible;
        UpdateHeaderButtonStyles();
        RebuildExpandedList();
    }

    public void CollapseDrawer()
    {
        _activeTab = string.Empty;
        DrawerBodyBorder.Visibility = Visibility.Collapsed;
        UpdateHeaderButtonStyles();
    }

    private void RebuildExpandedList()
    {
        ItemsStackPanel.Children.Clear();
        string query = SearchFilterBox?.Text?.Trim() ?? string.Empty;

        if (_activeTab == "Portals")
        {
            RebuildPortalsExpandedList(query);
            return;
        }

        List<DesktopIconItem> source = _activeTab switch
        {
            "Apps" => _apps,
            "Files" => _files,
            "Web" => _webLinks,
            _ => new List<DesktopIconItem>()
        };

        if (!string.IsNullOrWhiteSpace(query))
        {
            source = source.Where(i =>
                i.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(i.WebDomain) && i.WebDomain.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(i.TargetUrl) && i.TargetUrl.Contains(query, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        if (source.Count == 0)
        {
            ItemsStackPanel.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(query) ? "No items in this category." : $"No matches for \"{query}\".",
                Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
                FontSize = 12,
                Margin = new Thickness(6, 10, 6, 10)
            });
            return;
        }

        if (_activeTab == "Web")
        {
            // Group Web Links by Domain with full untruncated titles!
            var domainGroups = source
                .GroupBy(i => string.IsNullOrWhiteSpace(i.WebDomain) ? "Other Bookmarks" : i.WebDomain.ToLowerInvariant(), StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase);

            foreach (var grp in domainGroups)
            {
                ItemsStackPanel.Children.Add(CreateSectionHeader($"{grp.Key} ({grp.Count()})"));
                foreach (var item in grp.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
                {
                    ItemsStackPanel.Children.Add(CreateLaunchRow(item, subtitle: item.WebHost ?? item.WebDomain));
                }
            }
            return;
        }

        if (_activeTab == "Files")
        {
            var folders = source.Where(i => i.IsFolder).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var files = source.Where(i => !i.IsFolder).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();

            if (folders.Count > 0)
            {
                ItemsStackPanel.Children.Add(CreateSectionHeader($"Folders ({folders.Count})"));
                foreach (var f in folders)
                    ItemsStackPanel.Children.Add(CreateLaunchRow(f, subtitle: "Folder"));
            }
            if (files.Count > 0)
            {
                ItemsStackPanel.Children.Add(CreateSectionHeader($"Documents & Local Files ({files.Count})"));
                foreach (var fl in files)
                {
                    string ext = Path.GetExtension(fl.FilePath ?? fl.Name);
                    ItemsStackPanel.Children.Add(CreateLaunchRow(fl, subtitle: string.IsNullOrWhiteSpace(ext) ? fl.Category : ext.ToUpperInvariant()));
                }
            }
            return;
        }

        foreach (var appItem in source)
        {
            ItemsStackPanel.Children.Add(CreateLaunchRow(appItem, subtitle: appItem.IsSystemOrVirtual ? "System" : null));
        }
    }

    private void RebuildPortalsExpandedList(string query)
    {
        var portals = _service.State.Enhancements.FolderPortals.Where(p => p.Enabled).ToList();
        if (portals.Count == 0)
        {
            ItemsStackPanel.Children.Add(new TextBlock
            {
                Text = "No active Folder Portals. Add or enable portals in DesktopOrg Settings.",
                Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
                FontSize = 12,
                Margin = new Thickness(6, 10, 6, 10)
            });
            return;
        }

        int renderedAny = 0;
        foreach (var portal in portals)
        {
            var portalItems = _service.GetPortalItems(portal);
            if (!string.IsNullOrWhiteSpace(query))
            {
                bool portalTitleMatches = portal.Title.Contains(query, StringComparison.OrdinalIgnoreCase);
                if (!portalTitleMatches)
                {
                    portalItems = portalItems.Where(i =>
                        i.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrWhiteSpace(i.FilePath) && i.FilePath.Contains(query, StringComparison.OrdinalIgnoreCase)))
                        .ToList();
                }
                if (portalItems.Count == 0 && !portalTitleMatches)
                    continue;
            }

            renderedAny++;
            ItemsStackPanel.Children.Add(CreatePortalSectionHeader(portal, portalItems.Count));

            if (portalItems.Count == 0)
            {
                string emptyMsg = Directory.Exists(portal.FolderPath)
                    ? "(Folder is currently empty)"
                    : $"(Folder not reachable: {portal.FolderPath})";
                ItemsStackPanel.Children.Add(new TextBlock
                {
                    Text = emptyMsg,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
                    FontSize = 11.5,
                    Margin = new Thickness(8, 2, 8, 6)
                });
                continue;
            }

            foreach (var pItem in portalItems)
            {
                string sub = pItem.IsFolder
                    ? "Folder"
                    : (pItem.IsWebLink ? (pItem.WebDomain ?? "URL") : Path.GetExtension(pItem.FilePath ?? string.Empty).ToUpperInvariant());
                ItemsStackPanel.Children.Add(CreateLaunchRow(pItem, sub));
            }
        }

        if (renderedAny == 0)
        {
            ItemsStackPanel.Children.Add(new TextBlock
            {
                Text = $"No Folder Portal matches for \"{query}\".",
                Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
                FontSize = 12,
                Margin = new Thickness(6, 10, 6, 10)
            });
        }
    }

    private Border CreatePortalSectionHeader(FolderPortalConfig portal, int count)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleText = new TextBlock
        {
            Text = $"📂 {portal.Title} ({count})",
            Foreground = new SolidColorBrush(Color.FromRgb(0x93, 0xC5, 0xFD)),
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = portal.FolderPath
        };
        Grid.SetColumn(titleText, 0);
        grid.Children.Add(titleText);

        var openLink = new TextBlock
        {
            Text = "Open Folder ↗",
            Foreground = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8)),
            FontSize = 10.5,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = $"Open {portal.FolderPath} in File Explorer"
        };
        openLink.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!string.IsNullOrWhiteSpace(portal.FolderPath))
            {
                DesktopInterop.LaunchTarget(portal.FolderPath);
                if (!_isPinned) CollapseDrawer();
            }
        };
        Grid.SetColumn(openLink, 1);
        grid.Children.Add(openLink);

        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(140, 0x1E, 0x29, 0x3B)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(0, 6, 0, 4),
            Child = grid
        };
    }

    private static Border CreateSectionHeader(string title)
    {
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(120, 0x1E, 0x29, 0x3B)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 3, 8, 3),
            Margin = new Thickness(0, 6, 0, 4),
            Child = new TextBlock
            {
                Text = title,
                Foreground = new SolidColorBrush(Color.FromRgb(0x93, 0xC5, 0xFD)),
                FontSize = 11,
                FontWeight = FontWeights.Bold
            }
        };
    }

    private Border CreateLaunchRow(DesktopIconItem item, string? subtitle)
    {
        var row = new Border
        {
            Background = Brushes.Transparent,
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(7, 5, 7, 5),
            Cursor = Cursors.Hand,
            ToolTip = item.IsWebLink && !string.IsNullOrWhiteSpace(item.TargetUrl)
                ? $"{item.Name}\n{item.TargetUrl}"
                : (item.FilePath ?? item.Name)
        };

        row.MouseEnter += (_, _) => row.Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x29, 0x3B));
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var imgSrc = GetCachedIconImage(item);
        if (imgSrc != null)
        {
            var img = new System.Windows.Controls.Image
            {
                Source = imgSrc,
                Width = 18,
                Height = 18,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            Grid.SetColumn(img, 0);
            grid.Children.Add(img);
        }

        var nameBlock = new TextBlock
        {
            Text = item.Name,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC)),
            FontSize = 12,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 8, 0)
        };
        Grid.SetColumn(nameBlock, 1);
        grid.Children.Add(nameBlock);

        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            var badge = new TextBlock
            {
                Text = subtitle,
                Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(badge, 2);
            grid.Children.Add(badge);
        }

        row.Child = grid;
        row.MouseLeftButtonUp += (_, _) =>
        {
            DesktopInterop.LaunchDesktopItem(item);
            if (!_isPinned)
            {
                CollapseDrawer();
            }
        };

        return row;
    }

    private ImageSource? GetCachedIconImage(DesktopIconItem item)
    {
        if (item.IsWebLink &&
            _service.State.Enhancements.EnableWebLinkFavicons &&
            !string.IsNullOrWhiteSpace(item.WebDomain))
        {
            var fav = FaviconService.TryGetCachedFaviconImageSource(item.WebDomain);
            if (fav != null)
                return fav;
        }

        string key = DeskManagerService.GetIconKey(item);
        if (_iconImageCache.TryGetValue(key, out var cached))
            return cached;

        ImageSource? converted = null;
        try
        {
            using Bitmap? bmp = DesktopInterop.ExtractIconBitmapSafe(item);
            if (bmp != null)
            {
                IntPtr hBitmap = bmp.GetHbitmap();
                try
                {
                    converted = Imaging.CreateBitmapSourceFromHBitmap(
                        hBitmap,
                        IntPtr.Zero,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    converted.Freeze();
                }
                finally
                {
                    DeleteObject(hBitmap);
                }
            }
        }
        catch
        {
            converted = null;
        }

        _iconImageCache[key] = converted;
        return converted;
    }

    private void DragGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            _hasUserDraggedPosition = true;
            try { DragMove(); } catch { }
        }
    }

    private void AppsTabBtn_Click(object sender, RoutedEventArgs e) => SelectOrToggleTab("Apps");
    private void FilesTabBtn_Click(object sender, RoutedEventArgs e) => SelectOrToggleTab("Files");
    private void WebTabBtn_Click(object sender, RoutedEventArgs e) => SelectOrToggleTab("Web");
    private void PortalsTabBtn_Click(object sender, RoutedEventArgs e) => SelectOrToggleTab("Portals");

    private void AppsTabBtn_MouseEnter(object sender, MouseEventArgs e) => SelectOrToggleTab("Apps", fromHover: true);
    private void FilesTabBtn_MouseEnter(object sender, MouseEventArgs e) => SelectOrToggleTab("Files", fromHover: true);
    private void WebTabBtn_MouseEnter(object sender, MouseEventArgs e) => SelectOrToggleTab("Web", fromHover: true);
    private void PortalsTabBtn_MouseEnter(object sender, MouseEventArgs e) => SelectOrToggleTab("Portals", fromHover: true);

    private void OpenSpotlightBtn_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is App app)
        {
            app.OpenSpotlightSearch();
        }
    }

    private void PinDrawerBtn_Click(object sender, RoutedEventArgs e)
    {
        _isPinned = !_isPinned;
        UpdateHeaderButtonStyles();
    }

    private void ToggleIconsBtn_Click(object sender, RoutedEventArgs e)
    {
        DesktopInterop.SetDesktopIconsVisible(!DesktopInterop.AreDesktopIconsVisible());
        UpdateHeaderButtonStyles();
        IconsVisibilityChanged?.Invoke();
    }

    private void CollapseDrawerBtn_Click(object sender, RoutedEventArgs e) => CollapseDrawer();

    private void SearchFilterBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (SearchPlaceholderText != null)
        {
            SearchPlaceholderText.Visibility = string.IsNullOrEmpty(SearchFilterBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
        RebuildExpandedList();
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (!_isPinned && DrawerBodyBorder.Visibility == Visibility.Visible)
        {
            CollapseDrawer();
        }
    }

    private void Window_MouseLeave(object sender, MouseEventArgs e)
    {
        if (!_isPinned &&
            _service.State.SmallScreen.ExpandDrawersOnHover &&
            string.IsNullOrEmpty(SearchFilterBox.Text) &&
            DrawerBodyBorder.Visibility == Visibility.Visible)
        {
            CollapseDrawer();
        }
    }
}
