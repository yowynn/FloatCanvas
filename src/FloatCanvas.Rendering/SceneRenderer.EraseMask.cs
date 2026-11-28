using FloatCanvas.Core;
using SkiaSharp;

namespace FloatCanvas.Rendering;

public sealed partial class SceneRenderer
{
    private const int MaskTileSide = 256;
    // A8 payload <= 32 MiB. Empty tile entries carry only the replay cursor.
    private const int MaskTileLimit = 512;
    private readonly record struct MaskKey(Guid Id, Projective2D Matrix, int X, int Y);
    private sealed class MaskTile
    {
        internal SKSurface? Surface;
        internal SKRectI Ink;
        internal int StrokeCount, PointCount;
        internal object? Gesture;
        internal long Use;
    }
    private readonly Dictionary<MaskKey, MaskTile> maskTiles = [];
    private long maskClock;
    internal long MaskTileBytes => maskTiles.Values.LongCount(t => t.Surface is not null) * MaskTileSide * MaskTileSide;
    internal long MaskDabsRendered { get; private set; }

    private static Projective2D Projection(SKMatrix m) => new(m.ScaleX, m.SkewX, m.TransX,
        m.SkewY, m.ScaleY, m.TransY, m.Persp0, m.Persp1, m.Persp2);

    private void ApplyEraseMask(SKCanvas canvas, CanvasElement element, RectD localInk)
    {
        var mask = element.EraseMask!;
        var localToDevice = Projection(canvas.TotalMatrix);
        var unitToDevice = localToDevice.Compose(LayerEraseMask.UnitToLocal(element));
        var clip = canvas.DeviceClipBounds;
        var area = new RectD(clip.Left, clip.Top, clip.Width, clip.Height);
        if (localToDevice.TryTransformBounds(localInk, out var projected)) area = area.Intersect(projected.Inflate(1));
        if (area.IsEmpty) return;
        int saved = canvas.Save();
        try
        {
            canvas.ResetMatrix();
            using var subtract = new SKPaint { BlendMode = SKBlendMode.DstOut };
            int left = (int)Math.Floor(area.Left / MaskTileSide), top = (int)Math.Floor(area.Top / MaskTileSide);
            for (int y = top; y < Math.Ceiling(area.Bottom / MaskTileSide); y++)
            for (int x = left; x < Math.Ceiling(area.Right / MaskTileSide); x++)
            {
                var key = new MaskKey(element.Id, unitToDevice, x, y);
                if (!maskTiles.TryGetValue(key, out var tile))
                {
                    if (maskTiles.Count >= MaskTileLimit)
                    {
                        var oldest = maskTiles.MinBy(p => p.Value.Use);
                        oldest.Value.Surface?.Dispose(); maskTiles.Remove(oldest.Key);
                    }
                    maskTiles.Add(key, tile = new());
                }
                tile.Use = ++maskClock;
                UpdateMaskTile(tile, key, mask);
                if (tile.Surface is null) continue;
                using var image = tile.Surface.Snapshot();
                var src = (SKRect)tile.Ink;
                var dst = src; dst.Offset(x * MaskTileSide, y * MaskTileSide);
                canvas.DrawImage(image, src, dst, Nearest, subtract);
            }
        }
        finally { canvas.RestoreToCount(saved); }
    }

    private void UpdateMaskTile(MaskTile tile, MaskKey key, LayerEraseMask mask)
    {
        int start = 0, skip = 0;
        if (tile.StrokeCount > 0 && tile.StrokeCount <= mask.Strokes.Count &&
            mask.Strokes[tile.StrokeCount - 1] is var last && ReferenceEquals(tile.Gesture, last.Gesture) &&
            last.Points.Count >= tile.PointCount)
        {
            start = tile.StrokeCount - 1; skip = tile.PointCount;
            if (last.Points.Count == skip) { start++; skip = 0; }
        }
        else if (tile.Surface is not null) { tile.Surface.Dispose(); tile.Surface = null; tile.Ink = default; }

        double left = key.X * MaskTileSide, top = key.Y * MaskTileSide;
        for (int i = start; i < mask.Strokes.Count; i++, skip = 0)
        {
            var stroke = mask.Strokes[i];
            if (stroke.Restore && tile.Surface is null) continue;
            var transform = key.Matrix.Compose(stroke.BrushToUnit);
            // Inverse-map the tile once. A dab outside this conservative box cannot touch it.
            RectD? domain = transform.TryInverse(out var inverse) &&
                inverse.TryTransformBounds(new RectD(left, top, MaskTileSide, MaskTileSide).Inflate(1), out var b)
                ? b.Inflate(stroke.Radius) : null;
            if (domain is { } bounds && !bounds.Intersects(stroke.CenterBounds.Inflate(.001))) continue;
            SKPaint? brush = null; SKShader? shader = null;
            try
            {
                for (int j = skip; j < stroke.Points.Count; j++)
                {
                    var p = stroke.Points[j];
                    if (domain is { } box && !box.Contains(p)) continue;
                    if (tile.Surface is null)
                    {
                        tile.Surface = SKSurface.Create(new SKImageInfo(MaskTileSide, MaskTileSide, SKColorType.Alpha8, SKAlphaType.Premul))
                            ?? throw new InvalidOperationException("Cannot allocate erase mask tile.");
                        tile.Surface.Canvas.Clear(SKColors.Transparent);
                    }
                    if (brush is null)
                    {
                        brush = new SKPaint { IsAntialias = true, Color = SKColors.White.WithAlpha(Alpha(stroke.Flow)),
                            BlendMode = stroke.Restore ? SKBlendMode.DstOut : SKBlendMode.SrcOver };
                        if (stroke.Hardness < 1)
                        {
                            shader = SKShader.CreateRadialGradient(SKPoint.Empty, (float)stroke.Radius,
                                stroke.Hardness > 0 ? [SKColors.White, SKColors.White, SKColors.Transparent] : [SKColors.White, SKColors.Transparent],
                                stroke.Hardness > 0 ? [0, (float)stroke.Hardness, 1] : [0, 1], SKShaderTileMode.Clamp);
                            brush.Shader = shader;
                        }
                        var matrix = ToMatrix(Projective2D.FromAffine(Affine2D.Translation(-left, -top)).Compose(transform));
                        tile.Surface.Canvas.SetMatrix(in matrix);
                    }
                    if (!stroke.Restore)
                    {
                        var disk = new SKRect((float)(p.X-stroke.Radius), (float)(p.Y-stroke.Radius),
                            (float)(p.X+stroke.Radius), (float)(p.Y+stroke.Radius));
                        var m = tile.Surface.Canvas.TotalMatrix;
                        var extent = new SKRectI(0, 0, MaskTileSide, MaskTileSide);
                        // Perspective can cross infinity inside the square. In that case retain the complete tile.
                        if (m.Persp0 == 0 && m.Persp1 == 0)
                        {
                            var projected = m.MapRect(disk);
                            projected.Inflate(1,1);
                            extent.Intersect(SKRectI.Ceiling(projected));
                        }
                        tile.Ink = tile.Ink.IsEmpty ? extent : SKRectI.Union(tile.Ink, extent);
                    }
                    var c = tile.Surface.Canvas;
                    c.Save(); c.Translate((float)p.X, (float)p.Y);
                    c.DrawCircle(0, 0, (float)stroke.Radius, brush); c.Restore();
                    MaskDabsRendered++;
                }
            }
            finally { brush?.Dispose(); shader?.Dispose(); }
        }
        var end = mask.Strokes[^1];
        tile.StrokeCount = mask.Strokes.Count; tile.PointCount = end.Points.Count; tile.Gesture = end.Gesture;
    }
}
