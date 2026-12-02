using L = FloatCanvas.Localization.AppText;
using FloatCanvas.Core;
using SkiaSharp;

namespace FloatCanvas.Rendering;

/// <summary>A PNG and its exact, integer-aligned physical-pixel placement.</summary>
public sealed record CaptureRasterResult(byte[] PngBytes, RectD Bounds, bool HasVisiblePixels)
{
    /// <summary>Editable frame metadata used when this body raster is inserted as an image.
    /// General selection exports bake their frame and leave these properties at zero/null.</summary>
    public double ImageBorderWidth { get; init; }
    public uint? ImageBorderColor { get; init; }
    /// <summary>Optional capture contour normalized to the body raster, excluding allocation padding.</summary>
    public IReadOnlyList<PointD>? ImageFrame { get; init; }
}

public sealed partial class SceneRenderer
{
    private DesktopBackdrop? _captureViewingBackdrop;
    /// <summary>
    /// Renders a selection from a complete scene without changing its viewport or live-effect
    /// sampling context. The caller prepares the source scene, including its desired layer opacity.
    /// Display bounds limit sampled content to physical pixels. Screenshot output can
    /// extend its border outside the visible capture contour.
    /// </summary>
    public CaptureRasterResult ExportSelectionPng(SceneDocument document, AssetLibrary assets,
        CaptureSelection selection, bool includeBackground, IReadOnlyList<RectD>? physicalDisplays = null,
        CanvasViewTransform? viewing = null, bool borderOutsideDisplays = false)
    {
        var (pixels, bounds) = RenderSelectionPixels(document, assets, selection, includeBackground, physicalDisplays, viewing, borderOutsideDisplays);
        using var image = pixels;
        bool visible = HasAlpha(image);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw new InvalidOperationException(L.Get("Images.EncodingFailed"));
        return new(png.ToArray(), bounds, visible);
    }

    private (SKImage Image, RectD Bounds) RenderSelectionPixels(SceneDocument document, AssetLibrary assets,
        CaptureSelection selection, bool includeBackground, IReadOnlyList<RectD>? physicalDisplays,
        CanvasViewTransform? viewing, bool borderOutsideDisplays)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(selection);
        if (!Enum.IsDefined(selection.Shape) || !double.IsFinite(selection.BorderWidth) || selection.BorderWidth < 0)
            throw new ArgumentException(L.Get("Capture.EmptyRegion"), nameof(selection));

        // Own the geometry for the entire render, including asynchronous callers' mutable lists.
        using var outline = CaptureOutline(selection with { Points = selection.Points.ToArray() });
        using var filled = outline.Simplify()
            ?? throw new ArgumentException(L.Get("Capture.EmptyRegion"), nameof(selection));
        if (filled.IsEmpty || filled.TightBounds.Width <= 0 || filled.TightBounds.Height <= 0)
            throw new ArgumentException(L.Get("Capture.EmptyRegion"), nameof(selection));
        var pathBounds = outline.TightBounds;
        double borderWidth = selection.BorderWidth;
        bool drawBorder = borderWidth > 0 && (selection.BorderColor >> 24) != 0;
        bool selectionOnOneDisplay = false;
        using var displayBuilder = physicalDisplays is null ? null : new SKPathBuilder { FillType = SKPathFillType.Winding };
        if (physicalDisplays is not null)
        {
            foreach (var display in physicalDisplays)
            {
                if (!Finite(display) || display.IsEmpty) continue;
                var rect = ToRect(display.Normalize());
                displayBuilder!.AddRect(rect);
                selectionOnOneDisplay |= drawBorder && rect.Contains(pathBounds);
            }
        }
        using var displayPath = displayBuilder?.Detach();
        using var clippedOutline = borderOutsideDisplays && drawBorder && displayPath is not null && !selectionOnOneDisplay
            ? filled.Op(displayPath, SKPathOp.Intersect) ?? throw new InvalidOperationException(L.Get("Capture.EmptyRegion"))
            : null;
        if (clippedOutline is { IsEmpty: false }) pathBounds = clippedOutline.TightBounds;
        double left = Math.Floor(pathBounds.Left - borderWidth), top = Math.Floor(pathBounds.Top - borderWidth);
        double right = Math.Ceiling(pathBounds.Right + borderWidth), bottom = Math.Ceiling(pathBounds.Bottom + borderWidth);
        if (!double.IsFinite(left) || !double.IsFinite(top) || !double.IsFinite(right) || !double.IsFinite(bottom) ||
            right - left is < 1 or > int.MaxValue || bottom - top is < 1 or > int.MaxValue)
            throw new InvalidOperationException(L.Get("Export.BufferTooLarge"));
        int width = checked((int)(right - left)), height = checked((int)(bottom - top));
        if (!ImageDecodeBudget.FitsCaptureDimensions(width, height, buffers: 3))
            throw new InvalidOperationException(L.Get("Export.BufferTooLarge"));
        var bounds = new RectD(left, top, width, height);
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);

        // Compose first, then apply the antialiased selection once. Clipping every individual
        // annotation at the boundary would accumulate alpha where several marks overlap.
        using var source = SKSurface.Create(info)
            ?? throw new InvalidOperationException(L.Get("Export.BufferTooLarge"));
        source.Canvas.Clear(SKColors.Transparent);
        source.Canvas.Translate(-(float)left, -(float)top);
        DrawCaptureSource(source.Canvas, document, assets, includeBackground, viewing);
        using var composed = source.Snapshot();
        using var output = SKSurface.Create(info)
            ?? throw new InvalidOperationException(L.Get("Export.BufferTooLarge"));
        var canvas = output.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Translate(-(float)left, -(float)top);
        int displayClip = canvas.Save();
        if (displayPath is not null) canvas.ClipPath(displayPath, antialias: false);
        int saved = canvas.Save();
        canvas.ClipPath(outline, antialias: true);
        canvas.DrawImage(composed, (float)left, (float)top, Nearest);
        canvas.RestoreToCount(saved);
        if (borderOutsideDisplays) canvas.RestoreToCount(displayClip);
        if (drawBorder && clippedOutline?.IsEmpty != true)
            DrawOutsideContour(canvas, clippedOutline ?? outline, borderWidth, selection.BorderColor);
        return (output.Snapshot(), bounds);
    }

    public SKImage RenderDesktopTile(SceneDocument document, AssetLibrary assets, RectD display, CanvasViewTransform viewing)
    {
        int width = checked((int)display.Width), height = checked((int)display.Height);
        if (!ImageDecodeBudget.FitsCaptureDimensions(width, height, buffers: 1))
            throw new InvalidOperationException(L.Get("Export.BufferTooLarge"));
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException(L.Get("Export.BufferTooLarge"));
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.Translate(-(float)display.Left, -(float)display.Top);
        DrawCaptureSource(surface.Canvas, document, assets, includeBackground: true, viewing: viewing);
        return surface.Snapshot();
    }

    private void DrawCaptureSource(SKCanvas canvas, SceneDocument document, AssetLibrary assets, bool includeBackground,
        CanvasViewTransform? viewing)
    {
        var camera = viewing ?? CanvasViewTransform.Identity;
        if (camera == CanvasViewTransform.Identity) Draw(canvas, document, assets, includeBackground);
        else
        {
            var matrix = camera.Matrix;
            var display = SceneEvaluation.WithViewport(SceneEvaluation.Build(document).RenderDocument,
                matrix.Inverse().TransformBounds(document.Viewport), camera.ViewingSettings(document.Canvas, document.Viewport));
            var originalBackdrop = ScreenBackdrop; var previousSampling = _captureViewingBackdrop;
            var previousNavigation = NavigationSource;
            if (camera.PlaneOffset != default) NavigationSource = WorldDocument(document);
            int savedView = canvas.Save();
            try
            {
                // The desktop stays in physical screen pixels. Only authored
                // canvas content receives the local viewing camera; live filters
                // still sample their original authored desktop positions.
                if (includeBackground) originalBackdrop?.Draw(canvas);
                ScreenBackdrop = null; _captureViewingBackdrop = originalBackdrop;
                var transform = new SKMatrix((float)camera.Zoom, 0, (float)camera.Offset.X,
                    0, (float)camera.Zoom, (float)camera.Offset.Y, 0, 0, 1);
                canvas.Concat(in transform);
                Draw(canvas, display, assets, includeBackground);
            }
            finally
            {
                canvas.RestoreToCount(savedView);
                ScreenBackdrop = originalBackdrop; _captureViewingBackdrop = previousSampling; NavigationSource = previousNavigation;
            }
        }
    }

    private static SKPath CaptureOutline(CaptureSelection selection)
    {
        using var builder = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
        if (selection.Shape is CaptureShape.Rectangle or CaptureShape.Ellipse && selection.Points.Count == 0)
        {
            if (!Finite(selection.Bounds) || selection.Bounds.IsEmpty)
                throw new ArgumentException(L.Get("Capture.EmptyRegion"), nameof(selection));
            var bounds = ToRect(selection.Bounds.Normalize());
            if (selection.Shape == CaptureShape.Ellipse) builder.AddOval(bounds);
            else builder.AddRect(bounds);
        }
        else
        {
            if (selection.Points.Count < 3 || selection.Points.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y)))
                throw new ArgumentException(L.Get("Capture.EmptyRegion"), nameof(selection));
            builder.MoveTo(ToPoint(selection.Points[0]));
            foreach (var point in selection.Points.Skip(1)) builder.LineTo(ToPoint(point));
            builder.Close();
        }
        return builder.Detach();
    }

    private static bool Finite(RectD bounds) => double.IsFinite(bounds.X) && double.IsFinite(bounds.Y) &&
        double.IsFinite(bounds.Width) && double.IsFinite(bounds.Height) &&
        double.IsFinite(bounds.Right) && double.IsFinite(bounds.Bottom);

    private static bool HasAlpha(SKImage image)
    {
        using var pixels = image.PeekPixels()
            ?? throw new InvalidOperationException(L.Get("Export.BufferTooLarge"));
        var bytes = pixels.GetPixelSpan();
        for (int y = 0; y < pixels.Height; y++)
        {
            int start = y * pixels.RowBytes;
            for (int x = 0; x < pixels.Width; x++)
                if (bytes[start + x * 4 + 3] != 0) return true;
        }
        return false;
    }
}
