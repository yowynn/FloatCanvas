using System.Windows;
using System.Windows.Media.Imaging;
using FloatCanvas.Core;
using FloatCanvas.Rendering;
using SkiaSharp;

namespace FloatCanvas.App;

internal sealed partial class DesktopSession
{
    private async Task CaptureCanvasViewAsync(bool region)
    {
        if (!_host.IsEditing || !_host.IsVisible || DocumentOperationBusy) return;
        var display = CurrentGroupCanvasView();
        var camera = EditingCanvasView;
        var monitor = CurrentMonitor();
        var screen = monitor.Bounds;
        var scene = display.Document.Clone();
        var assets = ResourceLibrary(ResourceSnapshot(scene));
        using var frames = FreezeWindowSourceCapture(Active);
        using var backdrop = IsLiveBackdropCompatible() ? _desktopBackdrop?.Retain() : null;
        using var renderer = new SceneRenderer { AnimationTime = _renderer.AnimationTime, LiveBackdrop = backdrop };
        FreezePresentationCapture(Active)?.ApplyTo(renderer);
        frames?.ApplyTo(renderer);
        var artwork = new CanvasCaptureArtwork(scene, assets, camera, renderer);
        // The selector's view coordinates start at this monitor's top left, even on a secondary monitor.
        var localCamera = camera.Pan(display.Origin - new PointD(screen.Left, screen.Top));
        var window = new CanvasViewCaptureWindow(monitor, localCamera, region, artwork, WriteExportAsync, _documentLifetime.Token)
            { Owner = _toolbar };
        _documentBusy = true;
        try { SessionWindowCoordinator.ShowModal(window); }
        finally
        {
            try { await window.PendingWork; }
            finally { _documentBusy = false; RequestRender(); }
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
    }

    internal static bool Fits(double width, double height) =>
        width >= 1 && height >= 1 && width * height <= int.MaxValue / 4;

    private SKBitmap Raster(RectD area, int width, int height)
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
                renderer.DrawCanvasRegion(canvas, SceneEvaluation.WithViewport(world, area, settings), assets, new(width, height));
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

    internal byte[] Encode(RectD area, int width, int height)
    {
        using var pixels = Raster(area, width, height);
        using var image = SKImage.FromBitmap(pixels);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw new InvalidOperationException(FloatCanvas.Localization.AppText.Get("Images.EncodingFailed"));
        return data.ToArray();
    }
}
