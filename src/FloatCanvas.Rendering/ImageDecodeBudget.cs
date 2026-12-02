using FloatCanvas.Core;
using L = FloatCanvas.Localization.AppText;
using SkiaSharp;

namespace FloatCanvas.Rendering;

/// <summary>One decoded frame is at most 64 MiB BGRA; import batches allow 256 MiB of decoded pixels.
/// Check codec metadata before allocating a bitmap, including resources reopened from a document.</summary>
public static class ImageDecodeBudget
{
    public const long MaximumPixels = 16_777_216;
    public const long MaximumBatchPixels = 67_108_864;
    public const string SnapshotPngMediaType = "image/png;floatcanvas-snapshot=1";
    public static long ValidateDimensions(int width, int height)
    {
        long pixels = (long)width * height;
        if (width <= 0 || height <= 0 || pixels > MaximumPixels)
            throw new InvalidDataException(L.Get("Images.BufferTooLarge"));
        return pixels;
    }
    public static long ReadPixelCount(ReadOnlySpan<byte> bytes) => ReadPixelCount(bytes, snapshot: false);

    public static long ReadPixelCount(AssetResource resource) =>
        ReadPixelCount(resource.Data.Span, resource.MediaType == SnapshotPngMediaType);

    private static long ReadPixelCount(ReadOnlySpan<byte> bytes, bool snapshot)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException(L.Get("Images.UnsupportedOrCorrupt"));
        return ValidateCodec(codec, snapshot);
    }

    internal static long ValidateCodec(SKCodec codec, bool snapshot)
    {
        if (!snapshot) return ValidateDimensions(codec.Info.Width, codec.Info.Height);
        if (codec.EncodedFormat != SKEncodedImageFormat.Png)
            throw new InvalidDataException(L.Get("Images.UnsupportedOrCorrupt"));
        if (!FitsCaptureDimensions(codec.Info.Width, codec.Info.Height, buffers: 2))
            throw new InvalidDataException(L.Get("Images.BufferTooLarge"));
        return (long)codec.Info.Width * codec.Info.Height;
    }

    internal static bool FitsCaptureDimensions(int width, int height, int buffers)
    {
        long pixels = (long)width * height;
        long budget = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 2;
        return width > 0 && height > 0 && pixels <= int.MaxValue / 4 &&
            (budget <= 0 || pixels * 4 * buffers <= budget);
    }
}
