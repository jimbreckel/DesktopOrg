using System;
using System.Collections.Generic;
using System.Drawing;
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
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;

namespace MyReDesk.Views;

public partial class SpotlightSearchWindow : Window
{
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    private readonly DeskManagerService _service;
    private readonly Dictionary<string, ImageSource?> _shellIconCache = new(StringComparer.OrdinalIgnoreCase);

    private List<(DesktopIconItem Item, string SourceLabel)> _allEntries = new();
    private List<(DesktopIconItem Item, string SourceLabel)> _filteredEntries = new();
    private readonly List<Border> _rowBorders = new();
    private int _selectedIndex;

    public SpotlightSearchWindow(DeskManagerService service)
    {
        InitializeComponent();
        _service = service;
        FaviconService.FaviconsUpdated += () => Dispatcher.InvokeAsync(() =>
        {
            if (IsVisible) RebuildResults();
        });
    }

    public void ToggleOrOpenSpotlight()
    {
        if (IsVisible)
        {
            Hide();
            return;
        }

        _allEntries = _service.GetAllSearchableSpotlightItems();
        if (_service.State.Enhancements.EnableWebLinkFavicons)
        {
            FaviconService.PrefetchDomainsInBackground(_allEntries.Where(e => e.Item.IsWebLink).Select(e => e.Item.WebDomain));
        }

        QueryTextBox.Text = string.Empty;
        PlaceholderText.Visibility = Visibility.Visible;
        _selectedIndex = 0;
        RebuildResults();

        PositionCenteredOnActiveMonitor();
        Show();
        Activate();
        QueryTextBox.Focus();
    }

    private void PositionCenteredOnActiveMonitor()
    {
        var monitors = DesktopInterop.GetMonitors();
        MonitorInfo? target = null;
        if (GetCursorPos(out POINT pt))
        {
            target = monitors.FirstOrDefault(m =>
                pt.X >= m.X && pt.X < m.X + m.Width &&
                pt.Y >= m.Y && pt.Y < m.Y + m.Height);
        }
        target ??= _service.GetTargetMonitor();

        int workX = target.WorkWidth > 0 ? target.WorkX : target.X;
        int workY = target.WorkHeight > 0 ? target.WorkY : target.Y;
        int workW = target.WorkWidth > 0 ? target.WorkWidth : target.Width;
        int workH = target.WorkHeight > 0 ? target.WorkHeight : target.Height;

        double scale = 1.25;
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            uint dpi = GetDpiForWindow(hwnd);
            if (dpi >= 96 && dpi <= 480) scale = dpi / 96.0;
        }
        else
        {
            var src = PresentationSource.FromVisual(this);
            if (src?.CompositionTarget != null)
                scale = src.CompositionTarget.TransformToDevice.M11;
        }

        double winWidthPx = Width * scale;
        int pxX = workX + (int)Math.Round((workW - winWidthPx) / 2.0);
        int pxY = workY + (int)Math.Round(workH * 0.18);

        Left = pxX / scale;
        Top = pxY / scale;
    }

    private void QueryTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        PlaceholderText.Visibility = string.IsNullOrEmpty(QueryTextBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
        _selectedIndex = 0;
        RebuildResults();
    }

    private void RebuildResults()
    {
        ResultsPanel.Children.Clear();
        _rowBorders.Clear();

        string rawQuery = QueryTextBox.Text?.Trim() ?? string.Empty;
        var tokens = rawQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (tokens.Length == 0)
        {
            _filteredEntries = _allEntries.Take(35).ToList();
        }
        else
        {
            _filteredEntries = _allEntries
                .Select(entry => (Entry: entry, Score: ScoreEntry(entry.Item, entry.SourceLabel, tokens)))
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score)
                .ThenBy(x => x.Entry.Item.Name, StringComparer.OrdinalIgnoreCase)
                .Take(40)
                .Select(x => x.Entry)
                .ToList();
        }

        FooterHintText.Text = $"{_filteredEntries.Count} of {_allEntries.Count} items  •  ↑↓ Select  •  Enter Launch  •  Esc Close";

        if (_filteredEntries.Count == 0)
        {
            ResultsPanel.Children.Add(new TextBlock
            {
                Text = $"No matching apps, files, bookmarks, or portal items for \"{rawQuery}\".",
                Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
                FontSize = 12.5,
                Margin = new Thickness(6, 12, 6, 12)
            });
            return;
        }

        _selectedIndex = Math.Clamp(_selectedIndex, 0, _filteredEntries.Count - 1);

        for (int i = 0; i < _filteredEntries.Count; i++)
        {
            int idx = i;
            var (item, sourceLabel) = _filteredEntries[i];
            var row = CreateResultRow(item, sourceLabel, idx == _selectedIndex);
            row.MouseEnter += (_, _) => SetSelectedIndex(idx, scrollIntoView: false);
            row.MouseLeftButtonUp += (_, _) => LaunchAtIndex(idx);
            _rowBorders.Add(row);
            ResultsPanel.Children.Add(row);
        }
    }

    private static int ScoreEntry(DesktopIconItem item, string sourceLabel, string[] tokens)
    {
        int totalScore = 0;
        foreach (var tok in tokens)
        {
            int tokenScore = 0;
            if (item.Name.StartsWith(tok, StringComparison.OrdinalIgnoreCase))
                tokenScore = 100;
            else if (item.Name.Contains(tok, StringComparison.OrdinalIgnoreCase))
                tokenScore = 65;
            else if (!string.IsNullOrWhiteSpace(item.WebDomain) && item.WebDomain.Contains(tok, StringComparison.OrdinalIgnoreCase))
                tokenScore = 55;
            else if (sourceLabel.Contains(tok, StringComparison.OrdinalIgnoreCase))
                tokenScore = 35;
            else if (!string.IsNullOrWhiteSpace(item.TargetUrl) && item.TargetUrl.Contains(tok, StringComparison.OrdinalIgnoreCase))
                tokenScore = 25;

            if (tokenScore == 0)
                return 0; // All query words must match somewhere
            totalScore += tokenScore;
        }
        return totalScore;
    }

    private Border CreateResultRow(DesktopIconItem item, string sourceLabel, bool isSelected)
    {
        var row = new Border
        {
            Background = isSelected
                ? new SolidColorBrush(Color.FromRgb(0x1D, 0x4E, 0xD8))
                : Brushes.Transparent,
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 1, 0, 1),
            Cursor = Cursors.Hand
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var iconSrc = ResolveItemIcon(item);
        if (iconSrc != null)
        {
            var img = new System.Windows.Controls.Image
            {
                Source = iconSrc,
                Width = 18,
                Height = 18,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            Grid.SetColumn(img, 0);
            grid.Children.Add(img);
        }

        var nameText = new TextBlock
        {
            Text = item.Name,
            Foreground = Brushes.White,
            FontSize = 13,
            FontWeight = isSelected ? FontWeights.SemiBold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 10, 0)
        };
        Grid.SetColumn(nameText, 1);
        grid.Children.Add(nameText);

        var badge = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(140, 0x1E, 0x29, 0x3B)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(7, 2, 7, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = sourceLabel,
                Foreground = new SolidColorBrush(Color.FromRgb(0xBF, 0xDB, 0xFE)),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold
            }
        };
        Grid.SetColumn(badge, 2);
        grid.Children.Add(badge);

        row.Child = grid;
        return row;
    }

    private ImageSource? ResolveItemIcon(DesktopIconItem item)
    {
        if (item.IsWebLink && _service.State.Enhancements.EnableWebLinkFavicons && !string.IsNullOrWhiteSpace(item.WebDomain))
        {
            var fav = FaviconService.TryGetCachedFaviconImageSource(item.WebDomain);
            if (fav != null) return fav;
        }

        string key = DeskManagerService.GetIconKey(item);
        if (_shellIconCache.TryGetValue(key, out var cached))
            return cached;

        ImageSource? converted = null;
        try
        {
            using Bitmap? bmp = DesktopInterop.ExtractIconBitmapSafe(item);
            if (bmp != null)
            {
                IntPtr hBmp = bmp.GetHbitmap();
                try
                {
                    converted = Imaging.CreateBitmapSourceFromHBitmap(hBmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    converted.Freeze();
                }
                finally
                {
                    DeleteObject(hBmp);
                }
            }
        }
        catch { }

        _shellIconCache[key] = converted;
        return converted;
    }

    private void SetSelectedIndex(int newIdx, bool scrollIntoView = true)
    {
        if (_filteredEntries.Count == 0) return;
        newIdx = Math.Clamp(newIdx, 0, _filteredEntries.Count - 1);
        if (newIdx == _selectedIndex && _rowBorders.Count > newIdx) return;

        if (_selectedIndex >= 0 && _selectedIndex < _rowBorders.Count)
            _rowBorders[_selectedIndex].Background = Brushes.Transparent;

        _selectedIndex = newIdx;
        if (_selectedIndex >= 0 && _selectedIndex < _rowBorders.Count)
        {
            _rowBorders[_selectedIndex].Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x4E, 0xD8));
            if (scrollIntoView)
                _rowBorders[_selectedIndex].BringIntoView();
        }
    }

    private void LaunchAtIndex(int idx)
    {
        if (idx < 0 || idx >= _filteredEntries.Count) return;
        var item = _filteredEntries[idx].Item;
        Hide();
        DesktopInterop.LaunchDesktopItem(item);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Hide();
        }
        else if (e.Key == Key.Down)
        {
            e.Handled = true;
            SetSelectedIndex(_selectedIndex + 1);
        }
        else if (e.Key == Key.Up)
        {
            e.Handled = true;
            SetSelectedIndex(_selectedIndex - 1);
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            LaunchAtIndex(_selectedIndex);
        }
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (IsVisible)
        {
            Hide();
        }
    }
}
