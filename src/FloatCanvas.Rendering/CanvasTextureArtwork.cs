using FloatCanvas.Core;
using SkiaSharp;

namespace FloatCanvas.Rendering;

public static class CanvasTextureArtwork
{
    private static readonly IReadOnlyDictionary<CanvasTextureKind, Lazy<SKImage>> images =
        Enum.GetValues<CanvasTextureKind>().Where(kind => kind != CanvasTextureKind.Custom).ToDictionary(kind => kind,
            kind => new Lazy<SKImage>(() => { using var stream = Open(kind); return SKImage.FromEncodedData(stream); }));

    public static Stream Open(CanvasTextureKind kind) => typeof(CanvasTextureArtwork).Assembly
        .GetManifestResourceStream($"FloatCanvas.Textures.{kind}.{(kind == CanvasTextureKind.Silk ? "png" : "jpg")}") ?? throw new ArgumentOutOfRangeException(nameof(kind));
    internal static SKImage Image(CanvasTextureKind kind) => images[kind].Value;

    // Blend the identity and tint transforms by base alpha. The texture retains its own alpha.
    public static SKColorFilter? Tint(uint baseColor)
    {
        float strength = (baseColor >> 24) / 255f;
        if (strength == 0) return null;
        var matrix = new float[20];
        for (int row = 0; row < 3; row++)
        {
            float channel = ((baseColor >> (16 - row * 8)) & 255) / 255f;
            float shadow = .12f * channel, highlight = .25f + .75f * channel;
            float span = (highlight - shadow) * strength;
            matrix[row*5] = span * .2126f;
            matrix[row*5+1] = span * .7152f;
            matrix[row*5+2] = span * .0722f;
            matrix[row*5+row] += 1 - strength;
            matrix[row*5+4] = strength * shadow;
        }
        matrix[18] = 1;
        return SKColorFilter.CreateColorMatrix(matrix);
    }

    internal static void Draw(SKCanvas canvas, RectD frame, PointD origin, SKImage image, CanvasTexture texture, uint baseColor)
    {
        using var tint = texture.TintWithBaseColor ? Tint(baseColor) : null;
        using var paint = new SKPaint { Color = SKColors.White, ColorFilter = tint };
        var sampling = new SKSamplingOptions(SKFilterMode.Linear);
        if (texture.Fit == CanvasTextureFit.Tile)
        {
            var placement = SKMatrix.CreateScale((float)texture.Scale, (float)texture.Scale);
            placement.TransX = (float)origin.X; placement.TransY = (float)origin.Y;
            using var shader = image.ToShader(SKShaderTileMode.Repeat, SKShaderTileMode.Repeat, sampling, placement);
            paint.Shader = shader;
            canvas.DrawPaint(paint);
            return;
        }
        float sx = (float)frame.Width / image.Width, sy = (float)frame.Height / image.Height;
        float scale = texture.Fit switch { CanvasTextureFit.Fill => Math.Max(sx, sy), CanvasTextureFit.Fit => Math.Min(sx, sy), _ => 1 };
        float w = (float)(texture.Scale * (texture.Fit == CanvasTextureFit.Stretch ? frame.Width : image.Width * scale));
        float h = (float)(texture.Scale * (texture.Fit == CanvasTextureFit.Stretch ? frame.Height : image.Height * scale));
        var dest = SKRect.Create((float)origin.X - w / 2, (float)origin.Y - h / 2, w, h);
        canvas.DrawImage(image, dest, sampling, paint);
    }
}
