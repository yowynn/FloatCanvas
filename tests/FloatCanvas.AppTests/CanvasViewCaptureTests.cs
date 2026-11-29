using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FloatCanvas.App;
using FloatCanvas.Core;
using FloatCanvas.Rendering;
using FloatCanvas.Windows;
using SkiaSharp;
using L = FloatCanvas.Localization.AppText;

internal static class CanvasViewCaptureTests
{
    internal static void Run(Action<string, bool> check, string output, bool desktop)
    {
        FineDetail(check);
        string root = Path.Combine(Path.GetFullPath(output), Guid.NewGuid().ToString("N"));
        ApplicationPaths.Configure(["--profile", Path.Combine(root, "profile")]);
        new UserSettings { ShowFloatingLogo = false, PreferGpuAcceleration = false, Theme = desktop ? "dark" : "light" }.Save();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
        Directory.CreateDirectory(root);
        using var receiver = desktop ? null : SystemInputEntryRecoveryTests.ForegroundReceiver.Start(Path.Combine(root, "receiver"));
        using var host = new OverlayHost(OverlayMonitorScope.PrimaryScreen);
        if (!desktop) host.EnableSystemInput();
        using var session = new DesktopSession(app, host);
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var editor = (EditorController)typeof(DesktopSession).GetField("_editor", hidden)!.GetValue(session)!;
        var monitor = host.PrimaryMonitor.Bounds;
        var scene = editor.Session.Document;
        scene.Canvas.BackgroundColor = 0xff00ff00; scene.Canvas.Grid.Visible = true;
        PointD At(double x, double y) => new(monitor.Left + x * monitor.Width, monitor.Top + y * monitor.Height);
        var first = At(.3, .35); var second = At(.7, .55);
        foreach (var (p, color, canvasRoot) in new[] { (first, 0xffff0000u, RootCanvasKind.Background), (second, 0xff0000ffu, RootCanvasKind.Foreground) })
        {
            editor.Session.SetRootCanvas(canvasRoot);
            editor.Session.Add(new CanvasElement { Kind = ElementKind.Rectangle, Width = 24, Height = 24,
                Transform = Affine2D.Translation(p.X - 12, p.Y - 12), Style = new() { Fill = color, StrokeWidth = 0 } });
        }
        editor.Session.SetRootCanvas(RootCanvasKind.Main);
        var toolbar = (Window)typeof(DesktopSession).GetField("_toolbar", hidden)!.GetValue(session)!;
        if (desktop)
        {
            toolbar.Show();
            SystemInputEntryRecoveryTests.ActivateOwnWindow(new System.Windows.Interop.WindowInteropHelper(toolbar).Handle);
        }
        typeof(DesktopSession).GetMethod("SetEditing", hidden)!.Invoke(session, [true, false]);
        var menu = (ContextMenu)typeof(DesktopSession).GetField("_canvasNavigationMenu", hidden)!.GetValue(session)!;
        foreach (bool region in new[] { false, true })
        {
            PumpUntil(() => host.IsKeyboardIsolationActive && toolbar.IsEnabled);
            var view = region ? CanvasViewTransform.Identity :
                CanvasViewTransform.Identity.ZoomAt(1.6, At(.5, .5)).Pan(new(11, -7));
            typeof(DesktopSession).GetMethod("ChangeCanvasViewing", hidden)!.Invoke(session, [view, false]);
            Exception? failure = null;
            string path = Path.Combine(root, region ? "region.png" : "current.png");
            RectD outputArea = default; int expectedWidth = 0;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            timer.Tick += (_, _) =>
            {
                if (app.Windows.OfType<CanvasViewCaptureWindow>().FirstOrDefault(w => w.IsLoaded && w.IsVisible) is not { } window) return;
                timer.Stop();
                try
                {
                    var grid = (Grid)window.Content;
                    var surface = (CanvasCaptureSurface)grid.Children[0];
                    var bar = (StackPanel)((Border)grid.Children[1]).Child;
                    var row = (WrapPanel)bar.Children[0];
                    var widthBox = row.Children.OfType<TextBox>().Single();
                    Button Button(string key) => row.Children.OfType<Button>().Single(b => Equals(b.Content, L.Get(key)));
                    Point P(double x, double y) => new(surface.ActualWidth * x, surface.ActualHeight * y);
                    void Drag(Point a, Point b)
                    {
                        if (!desktop) { surface.BeginDrag(MouseButton.Left, a); surface.EndDrag(b); return; }
                        using var input = new DragSizedObjectsFixture.OwnInput(new System.Windows.Interop.WindowInteropHelper(window).Handle, monitor);
                        var from = surface.PointToScreen(a); var to = surface.PointToScreen(b);
                        input.MoveWorld(from.X, from.Y); input.Down(); input.MoveWorld(to.X, to.Y); input.Up();
                    }
                    if (region)
                    {
                        check("region waits for selection", !Button("ViewCapture.Save").IsEnabled);
                        Drag(P(.18,.2), P(.73,.65));
                        Drag(P(.46,.43), P(.48,.44));
                        Drag(P(.75,.66), P(.81,.72));
                        CanvasResolutionWorkflowTests.SaveWindow(window, Path.Combine(root, "selection-preview.png"));
                        var before = surface.Selection;
                        check("move and resize retain both authored marks", before.Contains(first) && before.Contains(second) &&
                            Math.Abs(before.Width / monitor.Width - .61) < .001);
                        if (desktop)
                        {
                            using var input = new DragSizedObjectsFixture.OwnInput(new System.Windows.Interop.WindowInteropHelper(window).Handle, monitor);
                            var anchor = surface.PointToScreen(P(.5,.5));
                            input.MoveWorld(anchor.X, anchor.Y);
                            input.Key(0xA2, false);
                            try { input.Wheel(2400); } finally { input.Key(0xA2, true); }
                        }
                        else surface.ZoomAt(P(.5,.5), 2400);
                        check("zoom enlarges default export beyond monitor and keeps the logical box", surface.Selection == before &&
                            !surface.VisibleArea.Contains(first) && !surface.VisibleArea.Contains(second) &&
                            int.Parse(widthBox.Text) > monitor.Width);
                        widthBox.Text = "6000";
                        surface.BeginDrag(MouseButton.Middle, P(.5,.5)); surface.EndDrag(P(.4,.5));
                        surface.ZoomAt(P(.4,.5), -120);
                        check("custom export size survives pan and zoom", widthBox.Text == "6000" && surface.Selection == before);
                    }
                    else check("current capture freezes the actual camera framing",
                        surface.Selection == view.Matrix.Inverse().TransformBounds(new(monitor.Left, monitor.Top, monitor.Width, monitor.Height)));
                    outputArea = surface.Selection;
                    expectedWidth = int.Parse(widthBox.Text);
                    using var driver = new CanvasResolutionWorkflowTests.NativeSaveDriver(path);
                    Button("ViewCapture.Save").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    driver.Complete();
                }
                catch (Exception error) { failure = error; window.Close(); }
            };
            timer.Start();
            var item = menu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, L.Get(region ? "ViewCapture.Region" : "ViewCapture.Current")));
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            PumpUntil(() => toolbar.IsEnabled);
            if (failure is not null) throw new InvalidOperationException("Selector interaction failed.", failure);
            using var bitmap = SKBitmap.Decode(path);
            check("saved file decodes at selected dimensions", bitmap is not null && bitmap.Width == expectedWidth &&
                bitmap.Height == (int)Math.Round(expectedWidth * outputArea.Height / outputArea.Width));
            SKColor Pixel(PointD p) => bitmap!.GetPixel((int)((p.X-outputArea.X)/outputArea.Width*bitmap.Width),
                (int)((p.Y-outputArea.Y)/outputArea.Height*bitmap.Height));
            check("transparent PNG preserves foreground and background artwork outside the zoomed view",
                Pixel(first) == SKColors.Red && Pixel(second) == SKColors.Blue && Pixel(outputArea.Center).Alpha == 0);
            var data = DesktopSession.PngClipboardData(File.ReadAllBytes(path));
            using var clipboard = SKBitmap.Decode((Stream)data.GetData("PNG")!);
            check("clipboard PNG retains identical pixels and has a bitmap fallback",
                clipboard.Bytes.AsSpan().SequenceEqual(bitmap!.Bytes) && data.GetDataPresent(DataFormats.Bitmap));
        }
        Console.WriteLine("Capture outputs: " + root);
    }

    private static void FineDetail(Action<string, bool> check)
    {
        var scene = new SceneDocument { Viewport = new(0, 0, 64, 64) };
        scene.Canvas.Projection.Enabled = true;
        scene.Canvas.Projection.Matrix = new(1, 0, 0, 0, 1, 0, 0, -.0001, 1);
        scene.Elements.Add(new() { Kind = ElementKind.Rectangle, Width = .35, Height = 8,
            Transform = Affine2D.Translation(101.2, 5), Style = new() { Fill = 0xffff0000, StrokeWidth = 0 } });
        scene.Elements.Add(new() { Kind = ElementKind.Rectangle, IsBillboard = true, BillboardAnchor = new(50, 30),
            Width = 4, Height = 6, Style = new() { Fill = 0xff0000ff, StrokeWidth = 0 } });
        using var renderer = new SceneRenderer();
        var area = new RectD(100.125, 8, 3.5, 3.5);
        SKBitmap Render(bool depth)
        {
            scene.Canvas.DepthPriorityOcclusion = depth;
            var artwork = new CanvasCaptureArtwork(scene, new(), CanvasViewTransform.Identity, renderer);
            return SKBitmap.Decode(artwork.Encode(area, 224, 224));
        }
        using var flat = Render(false);
        using var ordered = Render(true);
        for (int x = 0; x < flat.Width; x++)
            if (Math.Abs(flat.GetPixel(x, 112).Alpha - ordered.GetPixel(x, 112).Alpha) > 2)
                throw new InvalidOperationException("Depth rendering lost fine detail at output pixel " + x);
        check("subpixel vector details outside the authored viewport render at target resolution in both depth modes",
            Enumerable.Range(0, flat.Width).Count(x => flat.GetPixel(x, 112).Alpha > 250) is >= 18 and <= 25);
    }

    private static void PumpUntil(Func<bool> ready)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!ready())
        {
            if (DateTime.UtcNow >= deadline) throw new TimeoutException("View capture did not complete.");
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
            Dispatcher.PushFrame(frame); Thread.Sleep(5);
        }
    }
}
