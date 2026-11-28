using FloatCanvas.Core;
using SkiaSharp;

namespace FloatCanvas.Rendering;

internal sealed partial class TextRenderer
{
    private static SKPath BuildColorRunOutline(FontEntry face, ushort[] glyphs, SKPoint[] positions, float x, float y)
    {
        // Shape first. A ZWJ sequence or skin tone may have become a single glyph.
        const float em = 160;
        using var font = new SKFont(face.Typeface, em) { Edging = SKFontEdging.Antialias, Subpixel = true };
        using var result = new SKPathBuilder();
        var shapes = new Dictionary<ushort,SKPath>();
        try
        {
            for (int i = 0; i < glyphs.Length; i++)
            {
                if (!shapes.TryGetValue(glyphs[i], out var shape))
                    shapes[glyphs[i]] = shape = TraceColorGlyph(font, glyphs[i]);
                float scale = face.Font.Size / em;
                var placement = new SKMatrix(scale,0,x + positions[i].X,0,scale,y + positions[i].Y,0,0,1);
                result.AddPath(shape, placement);
            }
            return result.Detach();
        }
        finally { foreach (var shape in shapes.Values) shape.Dispose(); }
    }

    private static SKPath TraceColorGlyph(SKFont font, ushort glyph)
    {
        using var builder = new SKTextBlobBuilder();
        builder.AddPositionedRun([glyph],font,[default]);
        using var blob = builder.Build();
        if (blob is null) return new SKPath();
        return ColorGlyphContour.Trace(blob.Bounds, (canvas, ink) => canvas.DrawText(blob,0,0,ink));
    }
}
