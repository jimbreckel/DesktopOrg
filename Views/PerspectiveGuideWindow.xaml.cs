using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MyReDesk.Views;

public partial class PerspectiveGuideWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private readonly bool _isLeftWing;

    public PerspectiveGuideWindow(bool isLeftWing)
    {
        InitializeComponent();
        _isLeftWing = isLeftWing;
        SourceInitialized += OnSourceInitialized;
        SizeChanged += (_, _) => RedrawPerspectiveLines();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            exStyle |= WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);
        }

        ConfigureWingAppearance(isActiveWing: false, scalePercent: 100, minScalePercent: 45);
    }

    public void ShowAtPhysicalWorkBounds(
        int pxX,
        int pxY,
        int pxW,
        int pxH,
        bool isActiveWing,
        int currentScalePercent,
        int minScalePercent)
    {
        if (!IsVisible)
        {
            Show();
        }

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            SetWindowPos(hwnd, HWND_TOPMOST, pxX, pxY, pxW, pxH, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }

        double scale = 1.0;
        if (hwnd != IntPtr.Zero)
        {
            uint dpi = GetDpiForWindow(hwnd);
            if (dpi >= 96 && dpi <= 480) scale = dpi / 96.0;
        }

        Left = pxX / scale;
        Top = pxY / scale;
        Width = Math.Max(40, pxW / scale);
        Height = Math.Max(80, pxH / scale);

        if (hwnd != IntPtr.Zero)
        {
            SetWindowPos(hwnd, HWND_TOPMOST, pxX, pxY, pxW, pxH, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }

        ConfigureWingAppearance(isActiveWing, currentScalePercent, minScalePercent);
    }

    private void ConfigureWingAppearance(bool isActiveWing, int scalePercent, int minScalePercent)
    {
        InnerHorizonLine.HorizontalAlignment = _isLeftWing ? HorizontalAlignment.Right : HorizontalAlignment.Left;

        Color accent = isActiveWing
            ? Color.FromRgb(0x38, 0xBD, 0xF8)
            : Color.FromRgb(0x94, 0xA3, 0xB8);

        byte outerAlpha = isActiveWing ? (byte)48 : (byte)22;
        var grad = new LinearGradientBrush
        {
            StartPoint = _isLeftWing ? new Point(0, 0.5) : new Point(1, 0.5),
            EndPoint = _isLeftWing ? new Point(1, 0.5) : new Point(0, 0.5)
        };
        grad.GradientStops.Add(new GradientStop(Color.FromArgb(outerAlpha, accent.R, accent.G, accent.B), 0.0));
        grad.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1.0));
        WingWashBorder.Background = grad;

        InnerHorizonLine.Stroke = new SolidColorBrush(Color.FromArgb(isActiveWing ? (byte)190 : (byte)95, accent.R, accent.G, accent.B));
        ScaleBadge.BorderBrush = new SolidColorBrush(Color.FromArgb(isActiveWing ? (byte)215 : (byte)110, accent.R, accent.G, accent.B));
        ScaleBadge.Opacity = isActiveWing ? 1.0 : 0.65;

        string sideName = _isLeftWing ? "Left Perspective" : "Right Perspective";
        ScaleBadgeText.Text = isActiveWing
            ? $"{sideName} • {scalePercent}%"
            : $"{sideName} (100% → {minScalePercent}%)";

        RedrawPerspectiveLines(isActiveWing);
    }

    private void RedrawPerspectiveLines(bool isActiveWing = false)
    {
        PerspectiveLinesCanvas.Children.Clear();
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 40 || h < 80) return;

        // Draw subtle 3D vanishing-perspective lines tapering from 100% height at the inner horizon
        // down toward ~55% height at the outer monitor edge
        double innerX = _isLeftWing ? w : 0;
        double outerX = _isLeftWing ? 0 : w;
        double insetY = h * 0.20;

        var stroke = new SolidColorBrush(isActiveWing
            ? Color.FromArgb(95, 0x38, 0xBD, 0xF8)
            : Color.FromArgb(45, 0xCB, 0xD5, 0xE1));

        foreach (double frac in new[] { 0.0, 0.25, 0.5, 0.75, 1.0 })
        {
            double innerY = h * frac;
            double outerY = insetY + (h - 2 * insetY) * frac;

            var line = new Line
            {
                X1 = innerX,
                Y1 = innerY,
                X2 = outerX,
                Y2 = outerY,
                Stroke = stroke,
                StrokeThickness = (frac == 0.0 || frac == 1.0) ? 1.4 : 0.9,
                StrokeDashArray = new DoubleCollection { 4, 4 }
            };
            PerspectiveLinesCanvas.Children.Add(line);
        }
    }
}
