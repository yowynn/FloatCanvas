using FloatCanvas.Core;
using SkiaSharp;

namespace FloatCanvas.Rendering;

public sealed partial class SceneRenderer
{
    private bool[] coveredLayers = [];

    // Only applied to the immutable, single-root partial repaint. Never cull an image,
    // input presentation or live effect whose draw also updates frame metadata.
    private bool MarkCoveredLayers(SKCanvas canvas, IReadOnlyList<CanvasElement> elements, int first, int end, Projective2D plane, RectD area)
    {
        if (!canvas.IsClipRect || _mapping is null || plane.M31 != 0 || plane.M32 != 0) return false;
        if (coveredLayers.Length < end) coveredLayers = new bool[end];
        var view = canvas.TotalMatrix;
        var clip = SKRect.Intersect(canvas.DeviceClipBounds, view.MapRect(ToRect(area)));
        if (clip.IsEmpty) return false;
        using var opaque = new SKRegion();
        for (int i = end - 1; i >= first; --i)
        {
            coveredLayers[i] = false;
            var item = elements[i];
            bool box = ElementGeometry.IsBoxShape(item.Kind);
            if (!item.Visible || item.IsBillboard || item.ProjectivePlacement is not null ||
                !(box || item.Kind is ElementKind.Emoji or ElementKind.Symbol or ElementKind.Line ||
                  item.Kind == ElementKind.Text && item.TextFrameFixed)) continue;
            if (!frozenBounds.TryGetValue(item, out var cached) || cached.Plane != plane)
            {
                cached = new(plane, _mapping.ProjectedBounds(item, includeStroke: true));
                frozenBounds.AddOrUpdate(item, cached);
            }
            var ink = view.MapRect(ToRect(cached.Bounds));
            ink.Inflate(4, 4);
            if (!((SKRect)clip).IntersectsWith(ink)) { coveredLayers[i] = true; continue; }
            var inside = SKRect.Intersect(clip, ink);
            var bounds = new SKRectI((int)Math.Floor(inside.Left), (int)Math.Floor(inside.Top),
                (int)Math.Ceiling(inside.Right), (int)Math.Ceiling(inside.Bottom));
            if (opaque.Contains(bounds)) { coveredLayers[i] = true; continue; }

            if (item.Kind is not (ElementKind.Rectangle or ElementKind.RoundedRectangle or ElementKind.Ellipse) ||
                item.EraseMask is not null || item.Style.Opacity != 1 || ElementAppearance.ShapeFill(item.Style) >> 24 != 255) continue;
            var transform = SKMatrix.Concat(view, ToMatrix(plane.Compose(Projective2D.FromAffine(item.Transform))));
            if (transform.SkewX != 0 || transform.SkewY != 0 || transform.Persp0 != 0 || transform.Persp1 != 0) continue;
            double inset = item.Style.StrokeWidth;
            bool square = item.Kind == ElementKind.Rectangle && ElementGeometry.CornerRadius(item) == 0;
            double x = square ? inset : item.Width * .16 + inset;
            double y = square ? inset : item.Height * .16 + inset;
            if (x * 2 >= item.Width || y * 2 >= item.Height) continue;
            var solid = transform.MapRect(new((float)x, (float)y, (float)(item.Width - x), (float)(item.Height - y)));
            solid.Inflate(-3, -3);
            solid = SKRect.Intersect(solid, clip);
            var interior = new SKRectI((int)Math.Ceiling(solid.Left), (int)Math.Ceiling(solid.Top),
                (int)Math.Floor(solid.Right), (int)Math.Floor(solid.Bottom));
            if (!interior.IsEmpty) opaque.Op(interior, SKRegionOperation.Union);
        }
        return true;
    }
}
