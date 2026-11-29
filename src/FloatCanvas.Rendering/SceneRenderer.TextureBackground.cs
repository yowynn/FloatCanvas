using FloatCanvas.Core;
using SkiaSharp;

namespace FloatCanvas.Rendering;

public sealed partial class SceneRenderer
{
    private readonly record struct TexturePlane(CanvasTexture Texture, SKColor Color, RectD Frame, RectD Viewport,
        PointD Origin, Projective2D Projection, double Coverage);
    private readonly record struct TextureRasterKey(TexturePlane Plane, SKMatrix View, SKRectI Clip, uint ImageId);
    private sealed record TextureRaster(TextureRasterKey Key, SKImage Image, long Bytes);

    // A preview worker owns these pixels. Export, picking and GPU surfaces use the direct renderer.
    internal bool CacheTextureBackground { get; init; }
    internal long TextureBackgroundBuilds { get; private set; }
    private readonly List<TextureRaster> textureRasters = [];
    internal long TextureRasterBytes { get; private set; }
    internal bool ReuseDirectTextures { get; init; } = true;
    private TextureRasterKey? previousDirectTexture;
    private const long TextureRasterLimit = 96L * 1024 * 1024;

    private static void DrawTexturePlane(SKCanvas canvas, TexturePlane plane, SKImage? image)
    {
        int saved = canvas.Save();
        try
        {
            var viewport = ToRect(plane.Viewport);
            if (plane.Coverage < 1)
            {
                using var alpha = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(plane.Coverage)) };
                canvas.SaveLayer(viewport, alpha);
            }
            using var body = new SKPaint { Color = plane.Color };
            canvas.DrawRect(viewport, body);
            if (image is null) return;
            var projection = ToMatrix(plane.Projection);
            canvas.Concat(in projection);
            CanvasTextureArtwork.Draw(canvas, plane.Frame, plane.Origin, image, plane.Texture, (uint)plane.Color);
        }
        finally { canvas.RestoreToCount(saved); }
    }

    private bool TryDrawCachedTexture(SKCanvas canvas, TexturePlane plane, SKImage image)
    {
        if (canvas.Context is not null || !canvas.IsClipRect) return false;
        var clip = canvas.DeviceClipBounds;
        var bytes = (long)clip.Width * clip.Height * 4;
        if (bytes <= 0 || bytes > TextureRasterLimit) return false;

        var view = canvas.TotalMatrix;
        var key = new TextureRasterKey(plane, view, clip, image.UniqueId);
        if (!CacheTextureBackground && previousDirectTexture != key)
        {
            previousDirectTexture = key;
            return false;
        }
        // A partial repaint can copy a sub-rectangle of a previously rendered monitor.
        int index = textureRasters.FindIndex(entry => entry.Key.Clip.Contains(clip) &&
            entry.Key with { Clip = clip } == key);
        TextureRaster raster;
        if (index >= 0)
        {
            raster = textureRasters[index];
            textureRasters.RemoveAt(index);
        }
        else
        {
            while (textureRasters.Count >= 4 || TextureRasterBytes + bytes > TextureRasterLimit)
            {
                var old = textureRasters[0]; textureRasters.RemoveAt(0);
                TextureRasterBytes -= old.Bytes; old.Image.Dispose();
            }
            using var surface = SKSurface.Create(new SKImageInfo(clip.Width, clip.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            if (surface is null) return false;
            surface.Canvas.Clear(SKColors.Transparent);
            surface.Canvas.Translate(-clip.Left, -clip.Top);
            surface.Canvas.Concat(in view);
            DrawTexturePlane(surface.Canvas, plane, image);
            raster = new(key, surface.Snapshot(), bytes);
            TextureRasterBytes += bytes;
            TextureBackgroundBuilds++;
        }
        textureRasters.Add(raster);
        // The outer Save/Restore in DrawPlaneColor owns the clip and matrix.
        canvas.ResetMatrix();
        canvas.DrawImage(raster.Image, raster.Key.Clip.Left, raster.Key.Clip.Top, Nearest);
        return true;
    }

    internal void ClearTextureBackgroundCache()
    {
        foreach (var raster in textureRasters) raster.Image.Dispose();
        textureRasters.Clear(); TextureRasterBytes = 0;
    }
}
