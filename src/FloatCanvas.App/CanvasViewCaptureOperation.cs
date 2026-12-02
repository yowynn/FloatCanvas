using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using FloatCanvas.Core;
using FloatCanvas.Rendering;
using FloatCanvas.Windows;
using SkiaSharp;

namespace FloatCanvas.App;

internal static class CanvasViewCaptureOperation
{
    internal static async Task ShowAsync(MonitorInfo monitor, CanvasViewTransform camera, CanvasViewTransform localCamera,
        bool region, string scope, SceneDocument scene, AssetLibrary assets, TimeSpan animation, DesktopBackdrop? backdrop,
        WindowRasterCapture? frames, PresentationCaptureSnapshot? presentation, Window owner, Action<CanvasViewCaptureWindow> show, CancellationToken lifetime)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        using var renderer = new SceneRenderer { AnimationTime = animation, LiveBackdrop = backdrop };
        frames?.ApplyTo(renderer);
        presentation?.ApplyTo(renderer);
        var artwork = new CanvasCaptureArtwork(scene, assets, camera, renderer);
        var window = new CanvasViewCaptureWindow(monitor, localCamera, region, scope, artwork, cancellation) { Owner = owner };
        try { show(window); }
        finally
        {
            cancellation.Cancel();
            await window.PendingWork;
        }
    }
}

/// <summary>One frozen artwork shared by the selector preview and PNG writer.</summary>
internal sealed class CanvasCaptureArtwork
{
    private readonly SceneDocument world;
    private readonly CanvasSettings settings;
    private readonly AssetLibrary assets;
    private readonly SceneRenderer renderer;

    internal CanvasCaptureArtwork(SceneDocument scene, AssetLibrary assets, CanvasViewTransform camera, SceneRenderer renderer)
    {
        world = SceneEvaluation.Build(scene).RenderDocument;
        settings = camera.ViewingSettings(scene.Canvas, scene.Viewport);
        this.assets = assets;
        this.renderer = renderer;
        if (camera.PlaneOffset != default) renderer.NavigationSource = world;
        else if (SceneRenderer.HasLiveEffects(world)) renderer.LiveEffectContext = world;
    }

    // Allow for raster, native intermediate surfaces, PNG buffers and the clipboard bitmap.
    private const long PeakBytesPerPixel = 32;
    internal static long PixelBudget
    {
        get
        {
            var memory = GC.GetGCMemoryInfo();
            const long ceiling = 1536L * 1024 * 1024;
            long budget = Math.Min(ceiling, memory.TotalAvailableMemoryBytes / 4);
            if (memory.HighMemoryLoadThresholdBytes > 0 && memory.MemoryLoadBytes > 0)
                budget = Math.Min(budget, Math.Max(0, memory.HighMemoryLoadThresholdBytes - memory.MemoryLoadBytes) / 2);
            return budget / PeakBytesPerPixel;
        }
    }

    internal static bool Fits(double width, double height) =>
        width >= 1 && height >= 1 && width <= int.MaxValue && height <= int.MaxValue && width * height <= PixelBudget;

    private SKBitmap Raster(RectD area, int width, int height, CancellationToken token = default)
    {
        if (area.IsEmpty || !Fits(width, height))
            throw new ArgumentOutOfRangeException(nameof(width));
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var pixels = new SKBitmap(info);
        try
        {
            using var canvas = new SKCanvas(pixels);
            canvas.Clear(SKColors.Transparent);
            canvas.Scale((float)(width / area.Width), (float)(height / area.Height));
            canvas.Translate(-(float)area.X, -(float)area.Y);
            // Clip to the entire requested region, including content beyond the original monitor.
            lock (renderer)
            {
                token.ThrowIfCancellationRequested();
                renderer.DrawCanvasRegion(canvas, SceneEvaluation.WithViewport(world, area, settings), assets, new(width, height));
            }
            return pixels;
        }
        catch { pixels.Dispose(); throw; }
    }

    internal BitmapSource Preview(RectD area, int width, int height)
    {
        using var pixels = Raster(area, width, height);
        var bitmap = BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32,
            null, pixels.GetPixels(), pixels.ByteCount, pixels.RowBytes);
        bitmap.Freeze();
        return bitmap;
    }

    internal byte[] Encode(RectD area, int width, int height, CancellationToken token = default)
    {
        using var stream = new MemoryStream();
        EncodeTo(stream, area, width, height, token);
        return stream.ToArray();
    }

    internal void Save(string path, RectD area, int width, int height, CancellationToken token)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                EncodeTo(stream, area, width, height, token);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    internal void EncodeTo(Stream stream, RectD area, int width, int height, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var bitmap = Raster(area, width, height, token);
        token.ThrowIfCancellationRequested();
        using var pixels = bitmap.PeekPixels();
        using var output = new PngStream(stream, token);
        // A fixed scanline filter and fast DEFLATE preserve every RGBA sample while
        // avoiding five filter trials and deep match searches on large artwork.
        bool success = pixels.Encode(output, new SKPngEncoderOptions(SKPngEncoderFilterFlags.Sub, 1));
        token.ThrowIfCancellationRequested();
        if (output.Error is { } error) throw new IOException(error.Message, error);
        if (!success) throw new InvalidOperationException(FloatCanvas.Localization.AppText.Get("Images.EncodingFailed"));
    }

    // Return failure to the native encoder at its next chunk boundary.
    private sealed class PngStream(Stream destination, CancellationToken token) : SKManagedWStream(destination)
    {
        internal Exception? Error { get; private set; }
        protected override bool OnWrite(nint buffer, nint size)
        {
            if (token.IsCancellationRequested || Error is not null) return false;
            try { return base.OnWrite(buffer, size); }
            catch (Exception error) { Error = error; return false; }
        }
        protected override void OnFlush()
        {
            try { if (!token.IsCancellationRequested && Error is null) base.OnFlush(); }
            catch (Exception error) { Error = error; }
        }
    }
}
