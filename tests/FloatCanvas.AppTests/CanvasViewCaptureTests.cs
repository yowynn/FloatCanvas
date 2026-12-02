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
        LiveFilterCrop(check);
        check("large buffers rejected before native allocation", !CanvasCaptureArtwork.Fits(22000, 22000));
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
        var rootOnly = menu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, L.Get("ViewCapture.CurrentRootOnly")));
        foreach (var (region, singleRoot) in new[] { (false, false), (true, false), (false, true) })
        {
            rootOnly.IsChecked = singleRoot;
            if (host.IsVisible) typeof(DesktopSession).GetMethod("ToggleCanvasVisibility", hidden)!.Invoke(session, null);
            PumpUntil(() => host.IsKeyboardIsolationActive && toolbar.IsEnabled);
            var view = region ? CanvasViewTransform.Identity :
                CanvasViewTransform.Identity.ZoomAt(1.6, At(.5, .5)).Pan(new(11, -7));
            typeof(DesktopSession).GetMethod("ChangeCanvasViewing", hidden)!.Invoke(session, [view, false]);
            Exception? failure = null;
            string path = Path.Combine(root, singleRoot ? "active-root.png" : region ? "region.png" : "current.png");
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
                        check("keyboard creates an actionable region", surface.EditSelection(Key.Enter, ModifierKeys.None) && Button("ViewCapture.Save").IsEnabled);
                        var keyboardBox = surface.Selection;
                        surface.EditSelection(Key.Right, ModifierKeys.Control);
                        surface.EditSelection(Key.Down, ModifierKeys.Shift);
                        check("keyboard moves and resizes in monitor pixels", Math.Abs(surface.Selection.X - keyboardBox.X - 10 / surface.Camera.Zoom) < .0001 &&
                            Math.Abs(surface.Selection.Height - keyboardBox.Height - 1 / surface.Camera.Zoom) < .0001);
                        Button("ViewCapture.MoveBar").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                        check("toolbar moves clear of bottom edge", ((Border)grid.Children[1]).VerticalAlignment == VerticalAlignment.Top);
                        Button("ViewCapture.MoveBar").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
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
            PumpUntil(() => host.IsVisible);
            using var bitmap = SKBitmap.Decode(path);
            check("saved file decodes at selected dimensions", bitmap is not null && bitmap.Width == expectedWidth &&
                bitmap.Height == (int)Math.Round(expectedWidth * outputArea.Height / outputArea.Width));
            SKColor Pixel(PointD p) => bitmap!.GetPixel((int)((p.X-outputArea.X)/outputArea.Width*bitmap.Width),
                (int)((p.Y-outputArea.Y)/outputArea.Height*bitmap.Height));
            if (singleRoot)
                check("explicitly exporting the empty active root omits the other two roots",
                    bitmap!.GetPixelSpan().IndexOfAnyExcept((byte)0) < 0);
            else
                check("transparent PNG preserves foreground and background artwork outside the zoomed view",
                    Pixel(first) == SKColors.Red && Pixel(second) == SKColors.Blue && Pixel(outputArea.Center).Alpha == 0);
            var data = DesktopSession.PngClipboardData(File.ReadAllBytes(path));
            using var clipboard = SKBitmap.Decode((Stream)data.GetData("PNG")!);
            check("clipboard PNG retains identical pixels and has a bitmap fallback",
                clipboard.Bytes.AsSpan().SequenceEqual(bitmap!.Bytes) && data.GetDataPresent(DataFormats.Bitmap));
        }
        rootOnly.IsChecked = false;
        // Hold only the test renderer while closing a dialog that already started an export.
        // The retained scene must outlive the window without tying up the live document.
        using var releaseRenderer = new ManualResetEventSlim();
        using var lockedRenderer = new ManualResetEventSlim();
        Task? remaining = null;
        Exception? closeFailure = null;
        var closer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        closer.Tick += (_, _) =>
        {
            var window = app.Windows.OfType<CanvasViewCaptureWindow>().FirstOrDefault(w => w.IsLoaded && w.IsVisible);
            if (window is null) return;
            closer.Stop();
            try
            {
                var artwork = typeof(CanvasViewCaptureWindow).GetField("artwork", hidden)!.GetValue(window)!;
                var renderer = typeof(CanvasCaptureArtwork).GetField("renderer", hidden)!.GetValue(artwork)!;
                _ = Task.Run(() => { lock (renderer) { lockedRenderer.Set(); releaseRenderer.Wait(TimeSpan.FromSeconds(8)); } });
                if (!lockedRenderer.Wait(TimeSpan.FromSeconds(3))) throw new TimeoutException("Could not hold the test renderer.");
                var grid = (Grid)window.Content;
                ((CanvasCaptureSurface)grid.Children[0]).ZoomAt(new Point(16, 16), 120);
                var panel = (StackPanel)((Border)grid.Children[1]).Child;
                var buttons = ((WrapPanel)panel.Children[0]).Children.OfType<Button>();
                buttons.Single(b => Equals(b.Content, L.Get("ViewCapture.Copy"))).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                check("view scale is disabled while the output dimensions are frozen",
                    !buttons.Single(b => Equals(b.Content, L.Get("ViewCapture.ViewScale"))).IsEnabled);
                remaining = window.PendingWork;
            }
            catch (Exception error) { closeFailure = error; }
            finally { window.Close(); }
        };
        closer.Start();
        try
        {
            menu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, L.Get("ViewCapture.Current")))
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if (closeFailure is not null) throw closeFailure;
            check("closing a busy export immediately returns document ownership",
                remaining is { IsCompleted: false } && !(bool)typeof(DesktopSession).GetProperty("DocumentOperationBusy", hidden)!.GetValue(session)!);
        }
        finally { releaseRenderer.Set(); }
        PumpUntil(() => remaining?.IsCompleted == true);
        typeof(DesktopSession).GetMethod("ChangeCanvasViewing", hidden)!.Invoke(session, [CanvasViewTransform.Identity, false]);
        editor.Session.ExecuteSettings("prepare projected capture", document =>
        {
            document.Canvas.Projection = CanvasCalibration.CreateInitial(new(40, 40, 320, 240));
            document.Canvas.Projection.Enabled = true;
            CanvasProjectionGeometry.InitializePlane(document.Canvas);
        });
        editor.Session.Add(new CanvasElement { Kind = ElementKind.Rectangle, Width = 160, Height = 120,
            Transform = Affine2D.Translation(120, 100), Style = new() { Fill = 0xff55aa55 } });
        foreach (bool apply in new[] { false, true })
        {
            if (host.IsVisible) typeof(DesktopSession).GetMethod("ToggleCanvasVisibility", hidden)!.Invoke(session, null);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            bool opened = false;
            timer.Tick += (_, _) =>
            {
                var window = app.Windows.OfType<CanvasRectificationPreviewWindow>().FirstOrDefault(item => item.IsVisible);
                if (window is null) return;
                opened = true;
                timer.Stop();
                var button = Children(window).OfType<Button>().Single(item => Equals(item.Content, L.Get(apply ? "Canvas.InsertRectifiedCapture" : "Dialog.Cancel")));
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            int count = editor.Session.Document.Elements.Count;
            var operation = (Task)typeof(DesktopSession).GetMethod("ShowCanvasRectificationPreviewAsync", hidden)!.Invoke(session, null)!;
            timer.Start();
            try { PumpUntil(() => operation.IsCompleted); operation.GetAwaiter().GetResult(); }
            finally { timer.Stop(); }
            check($"hidden rectification apply={apply} completes with the expected artwork and visibility", opened && host.IsVisible == apply &&
                editor.Session.Document.Elements.Count == count + (apply ? 1 : 0));
        }
        Console.WriteLine("Capture outputs: " + root);

        static IEnumerable<DependencyObject> Children(DependencyObject parent)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
            {
                yield return child;
                foreach (var item in Children(child)) yield return item;
            }
        }
    }

    private sealed class CancelOnWrite(CancellationTokenSource cancellation) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            base.Write(buffer, offset, count);
            cancellation.Cancel();
        }
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            base.Write(buffer);
            cancellation.Cancel();
        }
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
        var destination = Path.GetTempFileName();
        try
        {
            File.WriteAllText(destination, "existing");
            var artwork = new CanvasCaptureArtwork(scene, new(), CanvasViewTransform.Identity, renderer);
            using var cancellation = new CancellationTokenSource();
            using var interrupted = new CancelOnWrite(cancellation);
            bool observed = false;
            try { artwork.EncodeTo(interrupted, area, 512, 512, cancellation.Token); }
            catch (OperationCanceledException) { observed = true; }
            check("PNG write observes cancellation after its first chunk", observed && interrupted.Length > 0);
            try { artwork.Save(destination, area, 256, 256, new CancellationToken(true)); }
            catch (OperationCanceledException) { }
            check("cancelled export preserves the existing destination", File.ReadAllText(destination) == "existing");
        }
        finally { File.Delete(destination); }
        using var flat = Render(false);
        using var ordered = Render(true);
        for (int x = 0; x < flat.Width; x++)
            if (Math.Abs(flat.GetPixel(x, 112).Alpha - ordered.GetPixel(x, 112).Alpha) > 2)
                throw new InvalidOperationException("Depth rendering lost fine detail at output pixel " + x);
        check("subpixel vector details outside the authored viewport render at target resolution in both depth modes",
            Enumerable.Range(0, flat.Width).Count(x => flat.GetPixel(x, 112).Alpha > 250) is >= 18 and <= 25);
    }

    private static void LiveFilterCrop(Action<string, bool> check)
    {
        var scene = new SceneDocument { Viewport = new(0, 0, 160, 96) };
        scene.Canvas.Grid.Visible = false;
        scene.Elements.Add(new() { Kind = ElementKind.Rectangle, Width = 22, Height = 96,
            Transform = Affine2D.Translation(40, 0), Style = new() { Fill = 0xFFFF0000, StrokeWidth = 0 } });
        scene.Elements.Add(new() { Kind = ElementKind.LiveBlur, Width = 96, Height = 72,
            Transform = Affine2D.Translation(40, 8),
            Effects = [new() { Kind = ImageEffectKind.Blur, Amount = 6 }] });
        scene.Elements.Add(new() { Kind = ElementKind.Rectangle, IsBillboard = true, BillboardAnchor = new(120, 76),
            Width = 4, Height = 6, Style = new() { Fill = 0xff0000ff, StrokeWidth = 0 } });
        foreach (bool depth in new[] { false, true })
        {
            scene.Canvas.Projection.Enabled = scene.Canvas.DepthPriorityOcclusion = depth;
            using var renderer = new SceneRenderer();
            var artwork = new CanvasCaptureArtwork(scene, new(), CanvasViewTransform.Identity, renderer);
            using var full = SKBitmap.Decode(artwork.Encode(scene.Viewport, 160, 96));
            using var crop = SKBitmap.Decode(artwork.Encode(new(64, 0, 50, 96), 50, 96));
            check($"cropping preserves live blur sampling beyond the region (depth={depth})",
                full.GetPixel(64, 36).Red > full.GetPixel(90, 36).Red &&
                Enumerable.Range(0, 50).All(x => crop.GetPixel(x, 36) == full.GetPixel(x + 64, 36)));
        }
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
