using FloatCanvas.Core;
using SkiaSharp;

namespace FloatCanvas.Rendering;

public sealed partial class SceneRenderer
{
    private CancellationToken pickingCancellation;
    /// <summary>Tests visible rendered ink in a screen-space rectangle, using bounded raster tiles.</summary>
    public bool IntersectsElementInk(SceneDocument document, AssetLibrary assets, CanvasElement element, RectD rectangle,
        CancellationToken cancellationToken = default, bool circular = false)
    {
        (document, element) = WorldElement(document, element);
        if (!element.Visible || element.Style.Opacity <= 0 || document.LayerOpacity <= 0) return false;
        var previousCancellation = pickingCancellation; pickingCancellation = cancellationToken;
        BeginFrame(document);
        try { return IntersectsElementInkCore(document, assets, element, rectangle, cancellationToken, circular); }
        finally { EndFrame(); pickingCancellation = previousCancellation; }
    }

    private bool IntersectsElementInkCore(SceneDocument document, AssetLibrary assets, CanvasElement element, RectD rectangle,
        CancellationToken cancellationToken = default, bool circular = false)
    {
        var bounds = ProjectedBounds(document, element, includeStroke: true).Intersect(document.Viewport).Intersect(rectangle);
        if (bounds.IsEmpty || !double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height)) return false;
        if (!circular && element.EraseMask is null && element.Kind == ElementKind.Presentation) return PresentationIntersects(document, element, rectangle);
        // Live effects own their sampling region even when the desktop happens to be uniform.
        if (!circular && element.EraseMask is null && ElementGeometry.IsLiveEffect(element.Kind)) return true;
        int width = (int)Math.Clamp(Math.Ceiling(bounds.Width) + 1, 1, 256);
        int height = (int)Math.Clamp(Math.Ceiling(bounds.Height) + 1, 1, 256);
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("Cannot allocate the selection sample.");
        for (double top = Math.Floor(bounds.Top); top < bounds.Bottom; top += height)
        for (double left = Math.Floor(bounds.Left); left < bounds.Right; left += width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var canvas = surface.Canvas;
            canvas.RestoreToCount(1); canvas.ResetMatrix(); canvas.Clear(SKColors.Transparent);
            canvas.Save(); canvas.Translate((float)-left, (float)-top); canvas.ClipRect(ToRect(bounds));
            DrawPickingInk(canvas, document, assets, element);
            using var pixels = surface.PeekPixels();
            var bytes = pixels.GetPixelSpan();
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (bytes[y * pixels.RowBytes + x * 4 + 3] != 0 && (!circular || rectangle.Center.DistanceTo(new(left+x+.5,top+y+.5)) <= rectangle.Width/2)) return true;
        }
        return false;
    }

    // Live effects and presentation layers expose their authored region as editable ink,
    // even when the desktop is uniform or the live key log is empty.
    private void DrawPickingInk(SKCanvas canvas, SceneDocument document, AssetLibrary assets, CanvasElement element)
    {
        var mapping = ElementMapping(document, element);
        if (element.Kind != ElementKind.Presentation && !ElementGeometry.IsLiveEffect(element.Kind))
        { DrawElement(canvas, element, assets, mapping.PlaneToScreen, document); return; }
        int saved = canvas.Save();
        try
        {
            var m = ToMatrix(mapping.ElementToScreen(element)); canvas.Concat(in m);
            var bounds = ElementGeometry.LocalBounds(element);
            if (element.EraseMask is not null) canvas.SaveLayer(ToRect(bounds), null);
            using var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha(element.Style.Opacity)) };
            canvas.DrawRect(ToRect(bounds), paint);
            if (element.EraseMask is not null) ApplyEraseMask(canvas, element, bounds);
        }
        finally { canvas.RestoreToCount(saved); }
    }

    /// <summary>Spatial picking with the same element transforms and plane ink as screen composition.</summary>
    public CanvasElement? PickDepth(SceneDocument document, AssetLibrary assets, PointD point, double tolerance = 4,
        CancellationToken cancellationToken = default, RootCanvasKind? rootCanvas = null, bool circular = false)
    {
        document = WorldDocument(document);
        if (!(document.LayerOpacity > 0)) return null;
        var previousCancellation = pickingCancellation; pickingCancellation = cancellationToken;
        var mapping = CanvasMapping.Create(document);
        bool planeSafe = CanvasDepthOrder.TryPlaneDepth(mapping, point, out double planeDepth);
        using var surface = SKSurface.Create(new SKImageInfo(1, 1, SKColorType.Bgra8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("Cannot allocate the selection sample.");
        BeginFrame(document);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte Sample(Action<SKCanvas> draw)
            {
                var canvas = surface.Canvas;
                canvas.ResetMatrix(); canvas.Clear(SKColors.Transparent);
                canvas.Translate((float)(.5 - point.X), (float)(.5 - point.Y));
                draw(canvas);
                using var pixels = surface.PeekPixels();
                return pixels.GetPixelColor(0, 0).Alpha;
            }
            byte? groundAlpha = null;
            byte GroundAlpha() => groundAlpha ??= Sample(canvas =>
            {
                int saved = canvas.Save();
                try
                {
                    canvas.ClipRect(ToRect(document.Viewport));
                    DrawPlaneColor(canvas, document, assets, document.Background is not { Visible: true });
                    DrawGrid(canvas, document);
                }
                finally { canvas.RestoreToCount(saved); }
            });
            foreach (int index in CanvasDepthOrder.BackToFrontAt(document, mapping, point).Reverse())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var item = document.Elements[index];
                var root = RootOf(document, item);
                if (rootCanvas is { } activeRoot && root != activeRoot) continue;
                if (rootCanvas is null && root == RootCanvasKind.Background && planeSafe && GroundAlpha() == 255) return null;
                var itemMapping = root == RootCanvasKind.Main ? mapping : ElementMapping(document, item);
                if (!item.Visible || item.Style.Opacity <= 0) continue;
                if (root == RootCanvasKind.Main && !item.IsBillboard && !planeSafe) continue;
                if (item.IsBillboard && !itemMapping.IsElementSafe(item)) continue;
                double depth = planeDepth;
                if (item.IsBillboard && !CanvasDepthOrder.TryAnchorDepth(itemMapping, item.BillboardAnchor, out depth)) continue;
                if (root == RootCanvasKind.Main && CanvasDepthOrder.IsEnabled(document) && planeSafe && depth > planeDepth)
                {
                    // Ground is the lowest plane ink. Crossing its depth in this front-to-back
                    // walk must stop at opaque ground even when every nearer object missed.
                    if (GroundAlpha() == 255) return null;
                }
                bool hit = ElementGeometry.HitTestProjected(item, point, itemMapping.PlaneToScreen, tolerance);
                if (!hit) continue;
                byte alpha = item.EraseMask is not null && (item.Kind == ElementKind.Presentation || ElementGeometry.IsLiveEffect(item.Kind))
                    ? Sample(canvas => DrawPickingInk(canvas, document, assets, item)) : ElementGeometry.IsLiveEffect(item.Kind)
                    ? ElementGeometry.HitTestProjected(item, point, itemMapping.PlaneToScreen, 0)
                        ? Alpha(item.Style.Opacity) : (byte)0
                    : Sample(canvas => DrawElement(canvas, item, assets, itemMapping.PlaneToScreen, document));
                // A presentation's empty authored region is an editing target. Its
                // locked region is not imaginary opaque ink covering lower objects.
                bool ink = item.Kind == ElementKind.Presentation && item.EraseMask is null || alpha > 0 || tolerance > 0 && IntersectsElementInkCore(document, assets, item,
                    new(point.X - tolerance, point.Y - tolerance, tolerance * 2, tolerance * 2), cancellationToken, circular);
                if ((SceneEvaluation.RuntimeView(document)?.IsPickableOccurrence(item.Id) ?? !item.Locked) && ink) return item;
                if (alpha == 255) return null;
            }
            return null;
        }
        finally { EndFrame(); pickingCancellation = previousCancellation; }
    }
}
