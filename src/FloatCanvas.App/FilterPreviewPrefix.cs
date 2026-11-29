using FloatCanvas.Core;
using FloatCanvas.Rendering;
using FloatCanvas.Windows;
using SkiaSharp;

namespace FloatCanvas.App;

/// <summary>Retain the exact lower composite when editing a top image filter. GPU pixels are
/// read back once, so the cache can be destroyed safely after a GL context loss.</summary>
internal sealed class FilterPreviewPrefix : IDisposable
{
    private SKImage? prefix;
    private bool gpu;
    internal long Hits { get; private set; }
    private const long MaximumBytes = 64L * 1024 * 1024;

    internal int Prepare(CanvasPreviewSnapshot? before, CanvasPreviewSnapshot after, bool filterWorkload,
        SceneRenderer renderer, AssetLibrary assets, out IReadOnlyList<PixelBounds>? damage)
    {
        damage = null;
        var doc = after.Document;
        int last = doc.Elements.Count - 1;
        if (!filterWorkload || after.FrozenEvaluation is null || after.Outputs.Length != 1 || last < 1 ||
            (long)after.Outputs[0].Width * after.Outputs[0].Height * 4 > MaximumBytes ||
            doc.Elements[last] is not { Kind: ElementKind.Image, Visible: true, Effects.Count: 1, WindowSource: null,
                IsBillboard: false, ProjectivePlacement: null, ImageCrop: null, ImageFrame: null, ImageBorderWidth: 0, EraseMask: null } image ||
            doc.LayerOpacity != 1 || doc.Background is not null || doc.Canvas.Projection.Enabled || doc.Canvas.Grid.Visible ||
            doc.Canvas.Texture is { Enabled: true } || doc.RootCanvasAssignments.Count != 0 ||
            after.Context.View is { } view && view != CanvasViewTransform.Identity ||
            after.Context.Calibration || after.Context.Placing || after.ScreenDraft is not null || after.PlacementScene is not null ||
            after.Backdrop is not null || after.PresentationFrame is not null || after.WindowFrames is not null ||
            after.FrozenEvaluation.SourceDocument.Instances.Count != 0 || SceneRenderer.HasLiveEffects(doc) ||
            doc.Elements.Any(e => e.Kind == ElementKind.Presentation || e.WindowSource is not null) ||
            renderer.HasAnimatedImages(doc, assets))
        {
            Dispose(); return -1;
        }
        var prior = before?.Document;
        if (prefix is null || before?.FrozenEvaluation is null || prior is null || before.Context != after.Context ||
            before.PreferGpu != after.PreferGpu || prior.Elements.Count != doc.Elements.Count || prior.Viewport != doc.Viewport ||
            !before.Outputs.SequenceEqual(after.Outputs) || prior.Canvas.BackgroundColor != doc.Canvas.BackgroundColor ||
            CanvasMapping.Create(prior).PlaneToScreen != CanvasMapping.Create(doc).PlaneToScreen ||
            !ReferenceEquals(after.SceneIdentity, before.SceneIdentity) || !before.Resources.SequenceEqual(after.Resources) ||
            !UnchangedPrefix(before, after, last)) Dispose();
        else
        {
            var previousImage = prior.Elements[last];
            if (previousImage.Id == image.Id && previousImage.AssetId == image.AssetId && previousImage.Transform == image.Transform &&
                previousImage.Width == image.Width && previousImage.Height == image.Height && previousImage.Style.Opacity == image.Style.Opacity)
            {
                var region = RectD.Union(previousImage.Effects[0].Bounds.Normalize(), image.Effects[0].Bounds.Normalize()).Intersect(new(0,0,1,1));
                if (region.IsEmpty) damage = [];
                else if (image.AssetId is { } id && renderer.DecodedImageSize(id) is { } size)
                {
                    // The filter writes only its source rectangle. Linear sampling can cross
                    // its edge by one source pixel; include that footprint at any magnification.
                    var local = new RectD(region.X * image.Width, region.Y * image.Height, region.Width * image.Width, region.Height * image.Height)
                        .Inflate(Math.Max(image.Width / size.Width, image.Height / size.Height) * 2);
                    var matrix = CanvasMapping.Create(doc).ElementToScreen(image);
                    if (matrix.TryTransformBounds(local, out var ink))
                    {
                        var output = after.Outputs[0];
                        var b = new RectD(ink.X + after.Context.Origin.X, ink.Y + after.Context.Origin.Y, ink.Width, ink.Height)
                            .Inflate(4).Intersect(new(output.Left, output.Top, output.Width, output.Height));
                        damage = b.IsEmpty ? [] : [new((int)Math.Floor(b.Left), (int)Math.Floor(b.Top),
                            (int)Math.Ceiling(b.Right) - (int)Math.Floor(b.Left), (int)Math.Ceiling(b.Bottom) - (int)Math.Floor(b.Top))];
                    }
                }
            }
        }
        return last;
    }

    private static bool UnchangedPrefix(CanvasPreviewSnapshot before, CanvasPreviewSnapshot after, int last)
    {
        var a = before.FrozenEvaluation!.SourceDocument.Elements;
        var b = after.FrozenEvaluation!.SourceDocument.Elements;
        if (a.Count != b.Count) return false;
        var filter = after.Document.Elements[last].Id;
        for (int i = 0; i < a.Count; i++)
            if (!ReferenceEquals(a[i], b[i]) && (a[i].Id != filter || b[i].Id != filter)) return false;
        for (int i = 0; i < last; i++)
        {
            var x = before.Document.Elements[i]; var y = after.Document.Elements[i];
            if (x.Id != y.Id || x.Transform != y.Transform || x.Visible != y.Visible || x.Style.Opacity != y.Style.Opacity ||
                x.IsBillboard || y.IsBillboard || x.ProjectivePlacement != y.ProjectivePlacement) return false;
        }
        return true;
    }

    internal void Draw(SKSurface surface, SceneRenderer renderer, SceneDocument doc, AssetLibrary assets, int last)
    {
        var canvas = surface.Canvas;
        bool hardware = surface.Context is not null;
        renderer.BeginFrame(doc);
        int saved = canvas.Save();
        try
        {
            var v = doc.Viewport;
            canvas.ClipRect(new SKRect((float)v.Left, (float)v.Top, (float)v.Right, (float)v.Bottom));
            if (prefix is null || gpu != hardware)
            {
                Dispose();
                renderer.DrawPlaneColor(canvas, doc, assets, true);
                renderer.DrawElements(canvas, doc.Elements, assets, 0, last);
                using var shot = surface.Snapshot();
                using var bitmap = SKBitmap.FromImage(shot);
                if (bitmap is not null) { bitmap.SetImmutable(); prefix = SKImage.FromBitmap(bitmap); gpu = hardware; }
            }
            else
            {
                Hits++;
                canvas.Save(); canvas.ResetMatrix();
                canvas.DrawImage(prefix, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
                canvas.Restore();
            }
            renderer.DrawElements(canvas, doc.Elements, assets, last, last + 1);
        }
        finally { canvas.RestoreToCount(saved); renderer.EndFrame(); }
    }
    public void Dispose() { prefix?.Dispose(); prefix = null; }
}
