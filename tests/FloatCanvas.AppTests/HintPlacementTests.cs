using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using FloatCanvas.App;
using FloatCanvas.Windows;

internal static class HintPlacementTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    internal static void Run(Action<string, bool> check, string backend)
    {
        if (PresentationDesktopAvailability.IsCurrentInputDesktop()) throw new InvalidOperationException("Use --isolated-ui-desktop.");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        bool enhanced = backend == "enhanced";
        using var host = new OverlayHost(OverlayMonitorScope.AllScreens);
        if (enhanced) host.EnableSystemInput();
        using var session = new DesktopSession(app, host);
        var toolbar = (Window)typeof(DesktopSession).GetField("_toolbar", Private)!.GetValue(session)!;
        toolbar.ShowActivated = false; toolbar.Show(); Pump();
        var buttons = (Dictionary<EditorTool, Button>)typeof(DesktopSession).GetField("_toolbarToolButtons", Private)!.GetValue(session)!;
        var tool = buttons[EditorTool.Select];
        foreach (var screen in host.Monitors)
        {
            var work = new Rect(screen.WorkArea.Left, screen.WorkArea.Top, screen.WorkArea.Width, screen.WorkArea.Height);
            var origin = tool.PointToScreen(default);
            GetWindowRect(new WindowInteropHelper(toolbar).Handle, out var r);
            Place(toolbar, work.Left + work.Width / 2 - (origin.X - r.Left), work.Top);
            // A multiline tip is taller than the space above this button on the top-docked toolbar.
            var originalHint = tool.ToolTip;
            try
            {
                tool.ToolTip = string.Join("\n", Enumerable.Repeat("Toolbar hint", 8));
                Hover(tool, "left", "top toolbar", work);
            }
            finally { tool.ToolTip = originalHint; }

            var swatch = new Button { ToolTip = "Long color name · #123456" };
            var window = new Window { Content = swatch, Width = 60, Height = 30, WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false };
            OverlayWindowScope.Prepare(window); window.Show();
            var receipt = new ColorCopyFeedback(swatch);
            try
            {
                foreach (var (x, y, side) in new[] { (.5, .5, "top"), (.5, 0d, "left"), (0d, 0d, "bottom"), (1d, .5, "top") })
                {
                    var dpi = VisualTreeHelper.GetDpi(swatch);
                    Place(window, work.Left + x * (work.Width - window.Width * dpi.DpiScaleX), work.Top + y * work.Height);
                    Hover(swatch, side, "color control", work);
                    receipt.Show(); Pump();
                    var popup = (OverlayPopupWindow)typeof(ColorCopyFeedback).GetField("window", Private)!.GetValue(receipt)!;
                    Verify(swatch, popup.ScreenBounds, side, "copy receipt", work);
                    receipt.Close();
                }
                var rich = new Border { Width = 120, Height = 16, Background = Brushes.LightBlue };
                swatch.ToolTip = new ToolTip { Content = rich };
                Place(window, work.Left + work.Width / 2, work.Top + 76 * VisualTreeHelper.GetDpi(swatch).DpiScaleY);
                Hover(swatch, "top", "loading preview", work, () => rich.Height = 120);
                swatch.ToolTip = "Color";
                window.Height = work.Height / VisualTreeHelper.GetDpi(swatch).DpiScaleY;
                Place(window, work.Left, work.Top);
                Hover(swatch, "right", "tall left-edge control", work);
                receipt.Show(); Pump();
                Verify(swatch, ((OverlayPopupWindow)typeof(ColorCopyFeedback).GetField("window", Private)!.GetValue(receipt)!).ScreenBounds,
                    "right", "copy receipt at left edge", work);
            }
            finally { receipt.Close(); window.Close(); }
        }
        // Only right fits for a tall anchor at the left edge. Also exercise a popup too large for every side.
        var area = new Rect(-1200, -100, 800, 500);
        check("right is used when top, left and bottom are unavailable", HintPlacement.Choose(new(-1200, -99, 32, 498),
            new(130, 65), area, new(1.5, 1.5)) == new Point(-1162, -99));
        check("oversized hint stays at the work-area origin", HintPlacement.Choose(new(-1160, 0, 30, 30),
            new(900, 650), area, new(1.25, 1.25)) == area.TopLeft);
        foreach (double scale in new[] { 1d, 1.25, 1.5, 2d })
        {
            var dpi = new DpiScale(scale, scale);
            var size = new Size(160 * scale, 28 * scale);
            var nearRight = new Rect(area.Right - 45 * scale, area.Top + 80 * scale, 40 * scale, 20 * scale);
            var atTop = nearRight with { Y = area.Top };
            check($"scaled secondary work area preserves the preferred side and 4 DIP gap at {scale}",
                HintPlacement.Choose(nearRight, size, area, dpi) == new Point(area.Right - size.Width, nearRight.Top - size.Height - 4 * scale) &&
                HintPlacement.Choose(atTop, size, area, dpi) == new Point(atTop.Left - size.Width - 4 * scale, atTop.Top));
        }

        void Hover(FrameworkElement target, string side, string label, Rect work, Action? grow = null)
        {
            TooltipLifecycleTests.SetHover(target, true);
            var type = typeof(ToolTip).Assembly.GetType("System.Windows.Controls.PopupControlService")!;
            var service = type.GetProperty("Current", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null);
            try
            {
                type.GetMethod("ShowToolTip", Private)!.Invoke(service, [target, false]); Pump();
                Rect Bounds()
                {
                    if (enhanced)
                    {
                        var popup = (OverlayPopupWindow?)typeof(OverlayTransientControls).GetField("hint", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null);
                        return popup?.ScreenBounds ?? throw new InvalidOperationException("Overlay hint did not open.");
                    }
                    var tip = (ToolTip)type.GetProperty("CurrentToolTip", Private)!.GetValue(service)!;
                    var source = (HwndSource)PresentationSource.FromVisual(tip)!;
                    if (!GetWindowRect(source.Handle, out var native)) throw new InvalidOperationException("Native hint did not open.");
                    return new Rect(native.Left, native.Top, native.Right - native.Left, native.Bottom - native.Top);
                }
                Verify(target, Bounds(), side, label, work);
                if (grow is not null) { grow(); Pump(); Verify(target, Bounds(), "left", "loaded preview", work); }
            }
            finally
            {
                type.GetMethod("DismissToolTips", Private)!.Invoke(service, null);
                TooltipLifecycleTests.SetHover(target, false); Pump();
            }
        }
        void Verify(FrameworkElement target, Rect actual, string side, string label, Rect work)
        {
            var anchor = new Rect(target.PointToScreen(default), target.PointToScreen(new(target.ActualWidth, target.ActualHeight)));
            var dpi = VisualTreeHelper.GetDpi(target);
            var expected = HintPlacement.Choose(anchor, actual.Size, work, dpi);
            bool onSide = side switch { "top" => actual.Bottom <= anchor.Top, "left" => actual.Right <= anchor.Left,
                "right" => actual.Left >= anchor.Right, "bottom" => actual.Top >= anchor.Bottom, _ => throw new ArgumentException(side) };
            Console.WriteLine($"POSITION {backend} {label} {side} dpi={dpi.PixelsPerDip} anchor={anchor} actual={actual} expected={expected} work={work}");
            check(backend + " " + label + " on " + side, onSide && (actual.TopLeft - expected).Length <= 2);
        }
    }

    private static void Place(Window window, double x, double y)
    {
        OverlayCoordinates.PositionToolWindow(new WindowInteropHelper(window).Handle, new(x, y));
        window.UpdateLayout(); Pump();
    }
    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { internal int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out NativeRect rect);
}
