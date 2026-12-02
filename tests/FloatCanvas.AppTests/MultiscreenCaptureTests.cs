using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using FloatCanvas.App;
using FloatCanvas.Core;
using FloatCanvas.Rendering;
using FloatCanvas.Storage;
using FloatCanvas.Windows;
using SkiaSharp;

internal static class MultiscreenCaptureTests
{
    internal static void Run(Action<string, bool> check, string output)
    {
        _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        CheckLayout("reported dual screen", [new(0, 0, 2560, 1600), new(2560, 0, 3840, 4320)], check);
        var triple = new PixelBounds[] { new(-3840, 0, 3840, 2160), new(0, 0, 3840, 2160), new(3840, 0, 3840, 2160) };
        CheckLayout("triple 4K", triple, check, output);
        CheckLayout("four 4K", [..triple, new(7680, 0, 3840, 2160)], check);
    }

    private static void CheckLayout(string name, PixelBounds[] displays, Action<string, bool> check, string? output = null)
    {
        SKColor[] colors = [SKColors.Red, SKColors.Green, SKColors.Blue, SKColors.Orange];
        var whole = displays.Select(display => display.RelativeBounds(default)).Aggregate(RectD.Union);
        var bounds = new PixelBounds((int)whole.Left, (int)whole.Top, (int)whole.Width, (int)whole.Height);
        var origin = new PointD(23, -11);
        var localDisplays = displays.Select(display => display.RelativeBounds(origin)).ToArray();
        using var desktop = new CapturedDesktop(bounds, displays.Select((display, index) =>
        {
            using var bitmap = new SKBitmap(display.Width, display.Height);
            bitmap.Erase(colors[index]); bitmap.SetImmutable();
            return new CapturedDesktop.Tile(display, SKImage.FromBitmap(bitmap));
        }).ToArray());
        var scene = new SceneDocument { Viewport = bounds.RelativeBounds(origin) };
        var seam = localDisplays[1].Left;
        var small = new CaptureSelection(CaptureShape.Rectangle, CaptureSource.Background, new(seam - 5, 80, 10, 96), [], 0, 0);
        var full = small with { Bounds = scene.Viewport };

        CaptureRasterResult Render(CaptureSelection selection, CapturedDesktop frames) =>
            SnapshotImageCommand.Render(scene, [], selection, frames, localDisplays, screenOrigin: origin);

        CaptureRasterResult warm = Render(small, desktop);
        using (var png = SKBitmap.Decode(warm.PngBytes))
            check($"{name} tiny crop reads both frozen pixels at the seam", !desktop.HasEncodedPixels && png is { Width: 10, Height: 96 } &&
                png.GetPixel(4, 47) == colors[0] && png.GetPixel(5, 47) == colors[1]);

        var times = new List<double>();
        long allocations = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < 25; index++)
        {
            long started = Stopwatch.GetTimestamp();
            _ = Render(small, desktop);
            times.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        allocations = (GC.GetAllocatedBytesForCurrentThread() - allocations) / times.Count;
        times.Sort();
        long fullStarted = Stopwatch.GetTimestamp();
        var raster = Render(full, desktop);
        Console.WriteLine($"CAPTURE_PERF layout={name} desktop={bounds.Width}x{bounds.Height} small_p50_ms={times[12]:F3} small_p95_ms={times[23]:F3} small_managed_bytes={allocations} full_ms={Stopwatch.GetElapsedTime(fullStarted).TotalMilliseconds:F1}");
        using (var png = SKBitmap.Decode(raster.PngBytes))
        {
            check($"{name} complete capture exports at native resolution", raster.HasVisiblePixels && png.Width == bounds.Width && png.Height == bounds.Height);
            check($"{name} display centers reopen in their original order", displays.Select((display, index) =>
                png.GetPixel(display.Left - bounds.Left + display.Width / 2, display.Top - bounds.Top + display.Height / 2) == colors[index]).All(matches => matches));
            if (name == "reported dual screen") check("uneven dual-screen layout leaves the gap transparent", png.GetPixel(100, 3000).Alpha == 0);
        }

        if (output is null) return;
        var clipboard = DesktopSession.PngClipboardData(raster.PngBytes);
        check("full three-screen screenshot provides PNG and native-resolution clipboard bitmap", clipboard.GetDataPresent("PNG") &&
            clipboard.GetData(DataFormats.Bitmap) is BitmapSource clipboardBitmap &&
            clipboardBitmap.PixelWidth == bounds.Width && clipboardBitmap.PixelHeight == bounds.Height);
        var editable = new EditorSession(scene.Clone());
        var image = SnapshotImageCommand.Insert(editable, raster);
        bool legacyRejected = false;
        try { _ = ImageDecodeBudget.ReadPixelCount(raster.PngBytes); }
        catch (InvalidDataException) { legacyRejected = true; }
        check("large screenshot is a single editable image and retains the standard external-image limit", legacyRejected &&
            editable.Document.Elements.Count == 1 && editable.Assets.Get(image.AssetId!).MediaType == ImageDecodeBudget.SnapshotPngMediaType);
        Directory.CreateDirectory(output);
        var path = Path.Combine(output, "triple-4k-screenshot.floatcanvas");
        var store = new ProjectStore();
        store.SaveAsync(path, editable.Document, editable.Assets).GetAwaiter().GetResult();
        var reopened = store.LoadAsync(path).GetAwaiter().GetResult();
        ImageImportBudget.ValidateResources(reopened.Assets.Resources);
        using var surface = SKSurface.Create(new SKImageInfo(112, 112));
        surface.Canvas.Translate((float)(-localDisplays[2].Left - 16), -16);
        using var renderer = new SceneRenderer();
        renderer.Draw(surface.Canvas, reopened.Document, reopened.Assets, includeBackground: false);
        using var result = surface.Snapshot();
        using var readback = SKBitmap.FromImage(result);
        check("saved full-resolution screenshot reopens and renders as one layer", reopened.Document.Elements.Single().Width == bounds.Width &&
            readback.GetPixel(50, 50) == colors[2]);

        using var composite = SnapshotImageCommand.ComposeDesktop(scene.Clone(), [], desktop, origin, default, null, null, CanvasViewTransform.Identity);
        using var compositePng = SKBitmap.Decode(Render(small, composite).PngBytes);
        check("composited frozen picker keeps raw tiles and preserves cross-screen pixels", !composite.HasEncodedPixels &&
            composite.Tiles.Count == 3 && compositePng.GetPixel(4, 47) == colors[0] && compositePng.GetPixel(5, 47) == colors[1]);
        var parameters = new ToolParameters { Tool = EditorTool.CaptureRegion, CaptureShape = CaptureShape.Rectangle, CaptureSource = CaptureSource.Background };
        var picker = new FrozenRegionCaptureWindow(composite, scene, parameters, CanvasMapping.Create(scene), origin, false, BillboardCreationWorkflow.ScreenFirst);
        picker.Controller.Pointer(new(OverlayPointerKind.Down, new(5, 30), OverlayMouseButton.Left, OverlayModifiers.None));
        picker.Controller.Pointer(new(OverlayPointerKind.Move, new(3870, 70), OverlayMouseButton.None, OverlayModifiers.None));
        picker.Controller.Pointer(new(OverlayPointerKind.Up, new(3870, 70), OverlayMouseButton.Left, OverlayModifiers.None));
        check("production frozen picker accepts a cross-monitor selection from raw pixels", picker.Selection is { Bounds.Width: 3865 });
        picker.Close();
    }

    internal static void Native(Action<string, bool> check)
    {
        var method = typeof(OverlayHost).GetMethod("EnumerateMonitors", BindingFlags.NonPublic | BindingFlags.Static)!;
        var previousDpi = SetThreadDpiAwarenessContext(-4);
        IReadOnlyList<MonitorInfo> monitors;
        try { monitors = (IReadOnlyList<MonitorInfo>)method.Invoke(null, null)!; }
        finally { if (previousDpi != 0) SetThreadDpiAwarenessContext(previousDpi); }
        using var service = new CaptureService();
        long started = Stopwatch.GetTimestamp();
        var boundary = new CaptureFrameBoundary(started, CaptureFrameRequirement.CurrentDesktopFromNewDuplication);
        using var full = service.CaptureAsync(monitors, boundary).GetAwaiter().GetResult();
        double fullMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        check("native DXGI freezes every connected monitor into its own raw tile", !full.HasEncodedPixels && full.Tiles.Count == monitors.Count &&
            monitors.All(monitor => full.Tiles.Any(tile => tile.Bounds == monitor.Bounds)));
        foreach (var monitor in monitors)
        {
            started = Stopwatch.GetTimestamp();
            var region = new PixelBounds(monitor.Bounds.Left + 20, monitor.Bounds.Top + 20, 10, 96);
            boundary = new(started, CaptureFrameRequirement.CurrentDesktopFromNewDuplication);
            using var small = service.CaptureAsync(monitors, boundary, region: region).GetAwaiter().GetResult();
            Console.WriteLine($"NATIVE_CAPTURE_PERF monitor={monitor.DeviceName} display={monitor.Bounds.Width}x{monitor.Bounds.Height} full_ms={fullMs:F1} regional_ms={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F1}");
            check("native DXGI crops the staging texture to 10x96 on " + monitor.DeviceName,
                !small.HasEncodedPixels && small.Outputs.Count == 1 && small.Outputs[0].DeviceName == monitor.DeviceName &&
                small.Tiles.Single() is var tile && tile.Bounds == region && tile.Image.Width == 10 && tile.Image.Height == 96);
        }
        var displays = monitors.Select(monitor => monitor.Bounds.RelativeBounds(default)).ToArray();
        var scene = new SceneDocument { Viewport = full.Bounds.RelativeBounds(default) };
        var primary = monitors.First(monitor => monitor.IsPrimary).Bounds;
        var selection = new CaptureSelection(CaptureShape.Rectangle, CaptureSource.Background,
            new(primary.Left + 20, primary.Top + 20, 10, 96), [], 0, 0);
        _ = SnapshotImageCommand.Render(scene, [], selection, full, displays);
        started = Stopwatch.GetTimestamp();
        var direct = SnapshotImageCommand.Render(scene, [], selection, full, displays);
        double directMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        if ((long)full.Bounds.Width * full.Bounds.Height <= ImageDecodeBudget.MaximumPixels)
        {
            started = Stopwatch.GetTimestamp();
            using var encoded = new CapturedDesktop(full.Bounds, full.PngBytes);
            var legacy = SnapshotImageCommand.Render(scene, [], selection, encoded, displays);
            double legacyMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            using var directPixels = SKBitmap.Decode(direct.PngBytes);
            using var legacyPixels = SKBitmap.Decode(legacy.PngBytes);
            check("native small crop agrees pixel-for-pixel with the old full-desktop PNG round trip",
                directPixels.GetPixelSpan().SequenceEqual(legacyPixels.GetPixelSpan()));
            Console.WriteLine($"NATIVE_CROP_PERF desktop={full.Bounds.Width}x{full.Bounds.Height} direct_ms={directMs:F3} png_roundtrip_ms={legacyMs:F1}");
        }
    }

    [DllImport("user32.dll")] private static extern nint SetThreadDpiAwarenessContext(nint context);
}
