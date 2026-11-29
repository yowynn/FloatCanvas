using FloatCanvas.Core;
using SkiaSharp;

namespace FloatCanvas.Rendering;

public sealed partial class SceneRenderer
{
    // COLR glyphs can draw multiple translucent subpaths. Flattening them over transparent
    // changes 8-bit coverage rounding. Replay only over the exact pixels they were drawn on.
    private readonly record struct EmojiRasterKey(string Text, string Font, double Width, double Height,
        double Outline, uint Color, double Opacity, SKMatrix Canvas, Projective2D Placement, SKRectI Bounds, int FontRevision);
    private sealed class EmojiRaster(EmojiRasterKey key, LinkedListNode<Guid> node)
    {
        public EmojiRasterKey Key = key;
        public readonly LinkedListNode<Guid> Node = node;
        public byte[]? Background;
        public SKImage? Result;
        public long LastUsed;
    }
    private readonly Dictionary<Guid, EmojiRaster> emojiRasters = [];
    private readonly LinkedList<Guid> emojiRasterOrder = new();
    private long emojiRasterBytes;
    internal bool ReuseEmojiRasters { get; init; } = true;
    internal long EmojiReplayCount { get; private set; }
    internal long RetainedEmojiBytes => emojiRasterBytes;
    private long EmojiRasterLimit => Math.Min(96L * 1024 * 1024, Math.Max(0, CacheByteLimit / 3));
    private readonly SKPaint replacePixels = new() { BlendMode = SKBlendMode.Src };

    private bool DrawRetainedEmoji(SKCanvas canvas, CanvasElement element, AssetLibrary assets,
        Projective2D plane, SceneDocument document)
    {
        if (!ReuseEmojiRasters || element.IsBillboard || element.ProjectivePlacement is not null || element.EraseMask is not null ||
            document.Canvas.Projection.Enabled || _renderSpace != SceneRenderSpace.ScreenComposite ||
            canvas.Context is not null || !canvas.IsClipRect || canvas.Surface is not { } surface) return false;
        var style = element.Style;
        var placement = plane.Compose(Projective2D.FromAffine(element.Transform));
        var matrix = SKMatrix.Concat(canvas.TotalMatrix, ToMatrix(placement));
        var local = SKRect.Create((float)element.Width, (float)element.Height);
        local.Inflate((float)style.EmojiOutlineWidth + 1, (float)style.EmojiOutlineWidth + 1);
        var device = matrix.MapRect(local);
        device.Inflate(4, 4);
        if (!float.IsFinite(device.Left + device.Top + device.Right + device.Bottom) || device.Width <= 0 || device.Height <= 0 ||
            device.Width * device.Height > 1024 * 1024) return false;
        SKRect safeClip = canvas.DeviceClipBounds;
        safeClip.Inflate(-1, -1);
        if (!safeClip.Contains(device)) return false;
        var bounds = new SKRectI((int)Math.Floor(device.Left), (int)Math.Floor(device.Top),
            (int)Math.Ceiling(device.Right), (int)Math.Ceiling(device.Bottom));
        var key = new EmojiRasterKey(element.Text, style.EmojiFontId, element.Width, element.Height, style.EmojiOutlineWidth,
            style.PrimaryColor, style.Opacity, canvas.TotalMatrix, placement, bounds, EmojiFontSources.Revision);
        if (!emojiRasters.TryGetValue(element.Id, out var entry))
        {
            if (emojiRasters.Count >= 1024 && !DropOldestEmojiRaster()) return false;
            emojiRasters.Add(element.Id, new(key, emojiRasterOrder.AddLast(element.Id)) { LastUsed = _clock });
            return false;
        }
        entry.LastUsed = _clock;
        emojiRasterOrder.Remove(entry.Node); emojiRasterOrder.AddLast(entry.Node);
        if (entry.Key != key) { ReleaseEmojiRaster(entry); entry.Key = key; return false; }
        using var pixels = surface.PeekPixels();
        if (pixels is null || pixels.ColorType != SKColorType.Bgra8888 || pixels.AlphaType != SKAlphaType.Premul ||
            pixels.ColorSpace is not null || bounds.Left < 0 || bounds.Top < 0 || bounds.Right > pixels.Width || bounds.Bottom > pixels.Height) return false;
        int rowBytes = bounds.Width * 4, length = rowBytes * bounds.Height;
        var src = pixels.GetPixelSpan();
        int start = bounds.Top * pixels.RowBytes + bounds.Left * 4;
        if (entry.Background is { } previous && entry.Result is { } image)
        {
            bool same = true;
            for (int y = 0; same && y < bounds.Height; y++)
                same = src.Slice(start + y * pixels.RowBytes, rowBytes).SequenceEqual(previous.AsSpan(y * rowBytes, rowBytes));
            if (same)
            {
                int saved = canvas.Save();
                try { canvas.ResetMatrix(); canvas.DrawImage(image, bounds.Left, bounds.Top, Nearest, replacePixels); }
                finally { canvas.RestoreToCount(saved); }
                EmojiReplayCount++;
                return true;
            }
        }
        ReleaseEmojiRaster(entry);
        while (emojiRasterBytes + 2L * length > EmojiRasterLimit)
            if (!DropOldestEmojiRaster()) return false;
        var background = new byte[length];
        for (int y = 0; y < bounds.Height; y++)
            src.Slice(start + y * pixels.RowBytes, rowBytes).CopyTo(background.AsSpan(y * rowBytes, rowBytes));
        DrawElement(canvas, element, assets, plane, document);
        using var raster = new SKBitmap(new SKImageInfo(bounds.Width, bounds.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        if (surface.ReadPixels(raster.Info, raster.GetPixels(), raster.RowBytes, bounds.Left, bounds.Top))
        {
            raster.SetImmutable(); entry.Result = SKImage.FromBitmap(raster); entry.Background = background;
            emojiRasterBytes += 2L * length;
        }
        return true;
    }
    private void ReleaseEmojiRaster(EmojiRaster entry)
    {
        if (entry.Background is { } bytes) emojiRasterBytes -= 2L * bytes.Length;
        entry.Result?.Dispose(); entry.Result = null; entry.Background = null;
    }
    private bool DropOldestEmojiRaster(bool force = false)
    {
        if (emojiRasterOrder.First is not { } oldest) return false;
        var entry = emojiRasters[oldest.Value];
        // A long sequential frame must not evict the entire hot working set on every pass.
        if (!force && entry.LastUsed >= _clock - 1) return false;
        emojiRasterOrder.RemoveFirst();
        emojiRasters.Remove(oldest.Value);
        ReleaseEmojiRaster(entry);
        return true;
    }
    private void ClearEmojiRasters()
    {
        foreach (var entry in emojiRasters.Values) ReleaseEmojiRaster(entry);
        emojiRasters.Clear(); emojiRasterOrder.Clear(); replacePixels.Dispose();
    }
}
