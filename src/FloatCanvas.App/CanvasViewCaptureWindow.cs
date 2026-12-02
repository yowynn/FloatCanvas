using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using FloatCanvas.Windows;
using FloatCanvas.Core;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal sealed class CanvasViewCaptureWindow : Window
{
    private readonly CanvasCaptureSurface surface;
    private readonly TextBox widthBox = new() { Width = 80, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock heightLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button copy = new() { Content = L.Get("ViewCapture.Copy") };
    private readonly Button save = new() { Content = L.Get("ViewCapture.Save") };
    private readonly CanvasCaptureArtwork artwork;
    private readonly Button scale = new() { Content = L.Get("ViewCapture.ViewScale") };
    private readonly CancellationToken lifetime;
    private bool closed, busy, manualWidth, syncing;
    private Task output = Task.CompletedTask;
    internal Task PendingWork => Task.WhenAll(surface.PendingPreview, output);
    internal event Action? OutputSucceeded;

    internal CanvasViewCaptureWindow(MonitorInfo monitor, CanvasViewTransform camera, bool region, string scope,
        CanvasCaptureArtwork artwork, CancellationTokenSource cancellation)
    {
        this.artwork = artwork; lifetime = cancellation.Token;
        var bounds = monitor.Bounds;
        Title = L.Get(region ? "ViewCapture.Region" : "ViewCapture.Current");
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        Width = bounds.Width * 96d / monitor.DpiX; Height = bounds.Height * 96d / monitor.DpiY;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Topmost = true;
        var root = new Grid();
        surface = new(bounds, camera, region, artwork);
        root.Children.Add(surface);
        var panel = new StackPanel();
        var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(row);
        var bar = new Border { Child = panel, CornerRadius = new(8), Padding = new(10, 6, 10, 6),
            BorderThickness = new(1), Margin = new(12), VerticalAlignment = VerticalAlignment.Bottom,
            HorizontalAlignment = HorizontalAlignment.Center };
        bar.SetResourceReference(Border.BackgroundProperty, "CanvasSurface");
        bar.SetResourceReference(Border.BorderBrushProperty, "CanvasBorder");
        SetResourceReference(ForegroundProperty, "CanvasText");
        root.Children.Add(bar); Content = root;
        var label = new Label { Content = L.Get("ViewCapture.Width"), Target = widthBox };
        AutomationProperties.SetName(widthBox, L.Get("ViewCapture.Width"));
        var scopeLabel = new TextBlock { Text = L.Get(scope), VerticalAlignment = VerticalAlignment.Center };
        var moveBar = new Button { Content = L.Get("ViewCapture.MoveBar") };
        void FlipBar() => bar.VerticalAlignment = bar.VerticalAlignment == VerticalAlignment.Bottom ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        moveBar.Click += (_, _) => FlipBar();
        var done = new Button { Content = L.Get("ViewCapture.Close") };
        foreach (FrameworkElement control in new FrameworkElement[] { scopeLabel, label, widthBox, heightLabel, scale, copy, save, moveBar, done })
        {
            control.Margin = new Thickness(3, 2, 3, 2);
            if (control is Button button) button.Padding = new Thickness(10, 3, 10, 3);
            row.Children.Add(control);
        }
        save.FontWeight = FontWeights.SemiBold;
        message.Margin = new Thickness(4, 2, 4, 0); panel.Children.Add(message);
        void ResetMessage() => SetMessage(region && surface.Selection.IsEmpty ? L.Get("ViewCapture.Hint") : "");
        surface.Changed += () => { ResetMessage(); RefreshSize(); };
        surface.Failed += SetMessage;
        widthBox.TextChanged += (_, _) =>
        {
            if (syncing) return;
            manualWidth = true; ResetMessage(); RefreshSize();
        };
        scale.Click += (_, _) => { manualWidth = false; ResetMessage(); RefreshSize(); };
        copy.Click += (_, _) => { if (!busy) output = OutputAsync(false); };
        save.Click += (_, _) => { if (!busy) output = OutputAsync(true); };
        done.Click += (_, _) => Close();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Close(); }
            else if (e.Key == Key.F6) { e.Handled = true; FlipBar(); }
        };
        Loaded += (_, _) =>
        {
            SetWindowPos(new WindowInteropHelper(this).Handle, 0, bounds.Left, bounds.Top,
                bounds.Width, bounds.Height, 0x0014);
            surface.Focus();
        };
        Closed += (_, _) => { closed = true; cancellation.Cancel(); surface.Stop(); };
        ResetMessage(); RefreshSize();
    }

    private void RefreshSize()
    {
        var area = surface.Selection;
        AutomationProperties.SetItemStatus(surface, area.IsEmpty ? L.Get("ViewCapture.Hint") :
            L.Format("ViewCapture.Geometry", area.X, area.Y, area.Width, area.Height));
        if (!manualWidth)
        {
            syncing = true;
            try { widthBox.Text = area.IsEmpty ? "" : Math.Max(1, Math.Round(area.Width * surface.Camera.Zoom)).ToString("0", CultureInfo.CurrentCulture); }
            finally { syncing = false; }
        }
        bool valid = TrySize(out _, out int height);
        heightLabel.Text = valid ? $"× {height} px" : "× — px";
        widthBox.IsEnabled = !busy && !area.IsEmpty;
        scale.IsEnabled = !busy && !area.IsEmpty;
        copy.IsEnabled = save.IsEnabled = valid && !busy;
        if (!area.IsEmpty && !valid)
        {
            var maxWidth = Math.Floor(Math.Sqrt(CanvasCaptureArtwork.PixelBudget * (area.Width / area.Height)));
            SetMessage(L.Format("ViewCapture.SizeError", Math.Min(int.MaxValue, maxWidth)));
        }
    }

    private bool TrySize(out int width, out int height)
    {
        height = 0;
        var area = surface.Selection;
        if (!int.TryParse(widthBox.Text, out width) || width < 1 || area.IsEmpty) return false;
        double h = Math.Max(1, Math.Round(width * area.Height / area.Width));
        if (!CanvasCaptureArtwork.Fits(width, h)) return false;
        height = (int)h; return true;
    }

    private void SetMessage(string value)
    {
        message.Text = value;
        message.Visibility = value.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task OutputAsync(bool file)
    {
        if (busy || !TrySize(out int width, out int height)) return;
        var area = surface.Selection;
        busy = true; RefreshSize(); surface.IsEnabled = false;
        try
        {
            string? path = null;
            if (file)
            {
                var dialog = new Microsoft.Win32.SaveFileDialog { Title = L.Get("ViewCapture.Save"),
                    Filter = L.Get("Export.PngFilter"), DefaultExt = ".png", AddExtension = true,
                    FileName = L.Get("Project.FilePrefix") + DateTime.Now.ToString("yyyyMMdd-HHmmss") };
                if (SessionWindowCoordinator.ShowNativeModal(this, () => dialog.ShowDialog(this)) != true) return;
                path = dialog.FileName;
            }
            SetMessage(L.Get("ViewCapture.Rendering"));
            if (path is not null)
            {
                await Task.Run(() => artwork.Save(path, area, width, height, lifetime), lifetime);
                OutputSucceeded?.Invoke();
                if (!closed) Close();
            }
            else
            {
                var png = await Task.Run(() => artwork.Encode(area, width, height, lifetime), lifetime);
                if (closed || lifetime.IsCancellationRequested) return;
                Clipboard.SetDataObject(DesktopSession.PngClipboardData(png), copy: true);
                OutputSucceeded?.Invoke();
                SetMessage(L.Get("Clipboard.CopiedImage"));
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception error) { if (!closed) SetMessage(L.Get("Export.Failed") + error.Message); }
        finally { busy = false; if (!closed) { surface.IsEnabled = true; RefreshSize(); } }
    }

    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
}
