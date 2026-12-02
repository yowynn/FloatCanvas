using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using FloatCanvas.Windows;

namespace FloatCanvas.App;

internal enum CaptureFeedbackState { Processing, Success, Failure }

internal sealed class CaptureFeedbackWindow : Window
{
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 340 };
    private readonly TextBlock symbol = new() { Margin = new(0, 0, 10, 0), FontSize = 18, FontWeight = FontWeights.SemiBold };
    private readonly DispatcherTimer dismiss = new();
    internal CaptureFeedbackState State { get; private set; }

    internal CaptureFeedbackWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowActivated = ShowInTaskbar = Focusable = IsHitTestVisible = false;
        var row = new DockPanel();
        row.Children.Add(symbol);
        row.Children.Add(message);
        message.VerticalAlignment = VerticalAlignment.Center;
        message.SetResourceReference(TextBlock.ForegroundProperty, "CanvasText");
        var panel = new Border { Child = row, CornerRadius = new(8), Padding = new(14, 9, 14, 9), BorderThickness = new(1) };
        panel.SetResourceReference(Border.BackgroundProperty, "CanvasSurface");
        panel.SetResourceReference(Border.BorderBrushProperty, "CanvasBorder");
        Content = panel;
        dismiss.Tick += (_, _) => Dismiss();
        Closed += (_, _) => dismiss.Stop();
    }

    internal void Display(CaptureFeedbackState state, string text, MonitorInfo monitor)
    {
        dismiss.Stop();
        State = state;
        message.Text = text;
        AutomationProperties.SetName(this, text);
        symbol.Text = state switch { CaptureFeedbackState.Success => "✓", CaptureFeedbackState.Failure => "!", _ => "…" };
        symbol.SetResourceReference(TextBlock.ForegroundProperty, state == CaptureFeedbackState.Failure ? "CanvasErrorText" : "CanvasAccent");
        var panel = (Border)Content;
        var area = monitor.WorkArea;
        double scaleX = monitor.DpiX / 96d, scaleY = monitor.DpiY / 96d;
        panel.MaxWidth = Math.Max(1, area.Width / scaleX - 32);
        panel.Measure(new Size(panel.MaxWidth, double.PositiveInfinity));
        var position = new OverlayPoint(area.Right - (panel.DesiredSize.Width + 16) * scaleX,
            area.Bottom - (panel.DesiredSize.Height + 16) * scaleY);
        var handle = new WindowInteropHelper(this).EnsureHandle();
        OverlayWindowScope.Current?.ApplyNativeToolPolicy(handle);
        const int nonactivatingClickThroughTool = 0x08000000 | 0x20 | 0x80;
        SetWindowLongPtrW(handle, -20, GetWindowLongPtrW(handle, -20) | nonactivatingClickThroughTool);
        OverlayCoordinates.PositionToolWindow(handle, position);
        if (!IsVisible) Show();
        OverlayCoordinates.PositionToolWindow(handle, position);
        if (state != CaptureFeedbackState.Processing)
        {
            dismiss.Interval = TimeSpan.FromSeconds(state == CaptureFeedbackState.Success ? 3 : 7);
            dismiss.Start();
        }
    }

    internal void Dismiss()
    {
        dismiss.Stop();
        if (IsVisible) Hide();
    }

    [DllImport("user32.dll")] private static extern nint GetWindowLongPtrW(nint handle, int index);
    [DllImport("user32.dll")] private static extern nint SetWindowLongPtrW(nint handle, int index, nint value);
}
