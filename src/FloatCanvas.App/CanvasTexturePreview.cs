using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FloatCanvas.Core;
using FloatCanvas.Rendering;
using SkiaSharp;

namespace FloatCanvas.App;

internal static class CanvasTexturePreview
{
    private static readonly ConditionalWeakTable<AssetResource, BitmapImage> assets = new();
    private static readonly ConditionalWeakTable<BitmapImage, ImageDimensions> dimensions = new();
    private sealed class TintPreview { internal uint Color; internal BitmapSource? Image; }
    private static readonly ConditionalWeakTable<BitmapImage, TintPreview> tints = new();
    private sealed record ImageDimensions(int Width, int Height);
    private static readonly Dictionary<CanvasTextureKind, BitmapImage> builtIns = [];

    internal static BitmapImage? Get(CanvasTexture? texture, AssetLibrary? library = null, string? path = null)
    {
        if (texture is null) return null;
        if (texture.Kind == CanvasTextureKind.Custom)
        {
            if (path is not null)
            {
                try { return Decode(File.OpenRead(path)); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or FormatException) { return null; }
            }
            return texture.AssetId is { } id && library?.TryGet(id, out var image) == true
                ? Get(image) : null;
        }
        if (!builtIns.TryGetValue(texture.Kind, out var result))
            builtIns[texture.Kind] = result = Decode(CanvasTextureArtwork.Open(texture.Kind));
        return result;
    }

    internal static BitmapImage Get(AssetResource image) => assets.GetValue(image, asset => Decode(new MemoryStream(asset.Data.ToArray(), false)));

    private static BitmapImage Decode(Stream stream)
    {
        using (stream)
        {
            ImageImportBudget.RequireBytes(stream.Length);
            var info = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            int width = info.PixelWidth, height = info.PixelHeight;
            ImageDecodeBudget.ValidateDimensions(width, height);
            stream.Position = 0;
            var image = new BitmapImage();
            image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad;
            if (width >= height) image.DecodePixelWidth = Math.Min(192, width);
            else image.DecodePixelHeight = Math.Min(192, height);
            image.StreamSource = stream; image.EndInit();
            image.Freeze(); dimensions.Add(image, new(width, height)); return image;
        }
    }
    internal static Brush? Brush(CanvasTexture? texture, BitmapImage? source, uint baseColor)
    {
        if (texture?.Enabled != true || source is null) return null;
        var frame = new Size(768, 768);
        var size = dimensions.GetValue(source, bitmap => new(bitmap.PixelWidth, bitmap.PixelHeight));
        double sx = frame.Width / size.Width, sy = frame.Height / size.Height;
        double scale = texture.Fit switch { CanvasTextureFit.Fill => Math.Max(sx,sy), CanvasTextureFit.Fit => Math.Min(sx,sy), _ => 1 };
        double w = texture.Scale * (texture.Fit == CanvasTextureFit.Stretch ? 1 : scale / sx);
        double h = texture.Scale * (texture.Fit == CanvasTextureFit.Stretch ? 1 : scale / sy);
        bool tile = texture.Fit == CanvasTextureFit.Tile;
        var anchor = new Point(.5,.5);
        var result = new ImageBrush(texture.TintWithBaseColor && (baseColor >> 24) != 0 ? Tinted(source, baseColor) : source) { Stretch = Stretch.Fill,
            Viewport = new Rect(tile ? anchor.X : anchor.X-w/2, tile ? anchor.Y : anchor.Y-h/2, w,h), TileMode = tile ? TileMode.Tile : TileMode.None };
        result.Freeze(); return result;
    }
    private static BitmapSource Tinted(BitmapImage source, uint color)
    {
        var cached = tints.GetOrCreateValue(source);
        if (cached.Color == color && cached.Image is { } prior) return prior;
        var pixels = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
        var info = new SKImageInfo(pixels.PixelWidth, pixels.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var input = new SKBitmap(info);
        pixels.CopyPixels(Int32Rect.Empty, input.GetPixels(), input.ByteCount, input.RowBytes);
        using var tinted = new SKBitmap(info);
        using var canvas = new SKCanvas(tinted);
        using var filter = CanvasTextureArtwork.Tint(color);
        using var paint = new SKPaint { ColorFilter = filter, BlendMode = SKBlendMode.Src };
        using var image = SKImage.FromBitmap(input);
        canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest), paint);
        var output = BitmapSource.Create(info.Width, info.Height, 96, 96, PixelFormats.Pbgra32, null, tinted.GetPixels(), tinted.ByteCount, tinted.RowBytes);
        output.Freeze(); cached.Color = color; cached.Image = output; return output;
    }
}
