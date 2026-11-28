using SkiaSharp;

namespace FloatCanvas.Rendering;

internal static class ColorGlyphContour
{
    internal static SKPath Trace(SKRect bounds, Action<SKCanvas, SKPaint> draw, bool outside = false)
    {
        if (bounds.IsEmpty) return new SKPath();
        // Bound the work for unusual font metrics. Keep a transparent sample on all edges.
        float scale = Math.Min(1, 384 / Math.Max(bounds.Width,bounds.Height));
        int w = (int)Math.Ceiling(bounds.Width * scale) + 4, h = (int)Math.Ceiling(bounds.Height * scale) + 4;
        using var bitmap = new SKBitmap(w,h,SKColorType.Bgra8888,SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent); canvas.Translate(2,2); canvas.Scale(scale); canvas.Translate(-bounds.Left,-bounds.Top);
        using var ink = new SKPaint { Color = SKColors.White, IsAntialias = true };
        draw(canvas,ink);
        var bytes = bitmap.GetPixelSpan();
        var alpha = new byte[w*h]; int peak = 0;
        for (int row=0;row<h;row++)
            for (int col=0;col<w;col++)
            {
                byte value=bytes[row*bitmap.RowBytes+col*4+3];
                alpha[row*w+col]=value; peak=Math.Max(peak,value);
            }
        if (peak == 0) return new SKPath();
        var trace = new SymbolTraceSource(alpha,w,h);
        using var contour = new SKPathBuilder();
        foreach (var loop in trace.TraceIsolines(outside ? 1 : (peak+1)/2,default))
        {
            if (loop.Length < 3) continue;
            contour.MoveTo((float)loop[0].X,(float)loop[0].Y);
            for (int i=1;i<loop.Length;i++) contour.LineTo((float)loop[i].X,(float)loop[i].Y);
            contour.Close();
        }
        var path = contour.Detach();
        path.Transform(new SKMatrix(1/scale,0,bounds.Left-2/scale,0,1/scale,bounds.Top-2/scale,0,0,1));
        return path;
    }
}
