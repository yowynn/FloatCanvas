using System.Text.Json;
using FloatCanvas.Core;
using FloatCanvas.Rendering;
using FloatCanvas.Windows;

namespace FloatCanvas.App;

internal static class CanvasPreviewDamage
{
    internal static IReadOnlyList<PixelBounds>? Between(CanvasPreviewSnapshot? before, CanvasPreviewSnapshot after,
        SceneRenderer renderer, AssetLibrary assets, IReadOnlyList<RectD>? presentationDamage = null, IReadOnlyList<RectD>? windowDamage = null)
        => Between(before, after, renderer, assets, out _, presentationDamage, windowDamage);

    internal static IReadOnlyList<PixelBounds>? Between(CanvasPreviewSnapshot? before, CanvasPreviewSnapshot after,
        SceneRenderer renderer, AssetLibrary assets, out int firstChanged, IReadOnlyList<RectD>? presentationDamage, IReadOnlyList<RectD>? windowDamage)
    {
        var next = after.Document;
        firstChanged = next.Elements.Count;
        // Projected group views retain the live owner for picking. Damage needs
        // each frame's frozen author graph, not two aliases of that mutable owner.
        var previousSource = before?.FrozenEvaluation?.SourceDocument ?? before?.SourceDocument ?? before?.Document;
        var nextSource = after.FrozenEvaluation?.SourceDocument ?? after.SourceDocument ?? next;
        if (before is null || before.ScreenDraft is not null || after.ScreenDraft is not null || before.Context != after.Context || before.PreferGpu != after.PreferGpu ||
            next.RootCanvasAssignments.Count > 0 || before.Document.RootCanvasAssignments.Count > 0 ||
            before.Document.Kind != next.Kind || before.Document.Viewport != next.Viewport || before.Document.LayerOpacity != next.LayerOpacity ||
            before.Context.Calibration || after.Context.Calibration || after.Context.Placing ||
            !ReferenceEquals(previousSource?.Background, nextSource.Background) ||
            JsonSerializer.Serialize(before.Document.Canvas) != JsonSerializer.Serialize(next.Canvas) ||
            next.Canvas.Projection.Enabled && next.Elements.Any(item => item.IsBillboard) || SceneRenderer.HasLiveEffects(next) ||
            SceneRenderer.HasLiveEffects(before.Document) || next.Elements.Any(item => item.Effects.Count > 0) ||
            before.Document.Elements.Any(item => item.Effects.Count > 0)) return null;
        var damage = new List<PixelBounds>();
        bool rotation = before.RotatingGroup || after.RotatingGroup;
        if (ReferenceEquals(before.Document, next) && before.Revision == after.Revision && before.ContentRevision == after.ContentRevision)
        {
            AddTransientDamage(); return damage;
        }
        if (!ReferenceEquals(previousSource?.Definitions, nextSource.Definitions) &&
            JsonSerializer.Serialize(previousSource?.Definitions ?? before.Document.Definitions) !=
            JsonSerializer.Serialize(nextSource.Definitions)) return null;
        if (rotation)
        {
            if (before.Backdrop is not null || after.Backdrop is not null || before.PlacementScene is not null || after.PlacementScene is not null)
                return null;
            // A final, coalesced move can arrive with mouse-up. Compare the actual frozen
            // world placements and paint order, even when the committed DTOs are new.
            var previousElements = before.Document.Elements;
            if (previousElements.Count != next.Elements.Count) return null;
            // Both snapshots have the same viewport, settings and main root. Reuse their
            // mapping for every old and new footprint in this rotation.
            var rotationMapping = CanvasMapping.Create(next);
            var changedSlots = ReferenceEquals(next, after.Evaluation?.RenderDocument) &&
                ReferenceEquals(before.Document, before.Evaluation?.RenderDocument)
                ? after.Evaluation?.PlacementChangesSince(before.Evaluation) : null;
            for (int slot = 0; slot < (changedSlots?.Count ?? next.Elements.Count); slot++)
            {
                int i = changedSlots?[slot] ?? slot;
                var prior = previousElements[i];
                var item = next.Elements[i];
                if (prior.Id != item.Id) return null;
                if (ReferenceEquals(prior, item) || prior.Transform == item.Transform &&
                    Equals(prior.BillboardSurface, item.BillboardSurface) && item.ContentEquals(prior)) continue;
                firstChanged = Math.Min(firstChanged, i);
                if (item is { Kind: ElementKind.Text, TextFrameFixed: false } || prior is { Kind: ElementKind.Text, TextFrameFixed: false })
                {
                    // Automatic text frames can have font overhang beyond their authored bounds.
                    firstChanged = 0;
                    return after.Outputs;
                }
                else
                {
                    if (prior.Visible && prior.Style.Opacity > 0) AddBounds(rotationMapping.ProjectedBounds(prior));
                    if (item.Visible && item.Style.Opacity > 0) AddBounds(rotationMapping.ProjectedBounds(item));
                }
            }
            AddTransientDamage();
            return damage;
        }
        var oldSources = previousSource?.Elements.ToDictionary(item => item.Id);
        var newSources = nextSource.Elements.ToDictionary(item => item.Id);
        var oldLeaves = before.Evaluation?.Leaves.Select((leaf, index) => (leaf, index)).ToDictionary(pair => pair.leaf.RuntimeElementId);
        var newLeaves = after.Evaluation?.Leaves.Select((leaf, index) => (leaf, index)).ToDictionary(pair => pair.leaf.RuntimeElementId);
        var old = before.Document.Elements.ToDictionary(item => item.Id);
        foreach (var item in next.Elements)
        {
            if (old.Remove(item.Id, out var prior))
            {
                if (ReferenceEquals(prior, item)) continue;
                if (oldLeaves is not null && newLeaves is not null && oldLeaves.TryGetValue(item.Id, out var oldOccurrence) &&
                    newLeaves.TryGetValue(item.Id, out var newOccurrence) && oldOccurrence.leaf.Source.DefinitionId is not null &&
                    oldOccurrence.leaf.Source == newOccurrence.leaf.Source && oldOccurrence.index == newOccurrence.index &&
                    oldOccurrence.leaf.ParentWorld == newOccurrence.leaf.ParentWorld && prior.Visible == item.Visible && prior.Locked == item.Locked &&
                    prior.Style.Opacity == item.Style.Opacity && Equals(prior.BillboardSurface, item.BillboardSurface)) continue;
                if (oldSources is not null && newSources is not null && oldLeaves is not null && newLeaves is not null &&
                    oldSources.TryGetValue(item.Id, out var oldSource) && newSources.TryGetValue(item.Id, out var newSource) && ReferenceEquals(oldSource, newSource) &&
                    oldLeaves.TryGetValue(item.Id, out var oldLeaf) && newLeaves.TryGetValue(item.Id, out var newLeaf) &&
                    oldLeaf.index == newLeaf.index && oldLeaf.leaf.ParentWorld == newLeaf.leaf.ParentWorld && prior.Visible == item.Visible && prior.Locked == item.Locked &&
                    prior.Style.Opacity == item.Style.Opacity && Equals(prior.BillboardSurface, item.BillboardSurface)) continue;
                // A commit can publish fresh DTOs even when the last interactive frame
                // already contains the complete stroke. Check content and paint order before reuse.
                if (before.LocalEraserActive && !after.LocalEraserActive && before.Transaction == after.Transaction &&
                    ReferenceEquals(prior.EraseMask, item.EraseMask) && oldLeaves is not null && newLeaves is not null &&
                    oldLeaves.TryGetValue(item.Id, out var priorLeaf) && newLeaves.TryGetValue(item.Id, out var nextLeaf) &&
                    priorLeaf.index == nextLeaf.index && item.ContentEquals(prior)) continue;
                // The editor owns layer geometry during this mask transaction. Compare with
                // the last published snapshot so coalesced input and the first dab are both covered.
                if (after.LocalEraserActive && before.Revision == after.Revision &&
                    (before.Transaction == after.Transaction || !before.LocalEraserActive && before.Transaction + 1 == after.Transaction) &&
                    item.EraseMask is { } current && current.TryGetBrushDelta(prior.EraseMask, out var brushArea))
                {
                    var mapping = CanvasMapping.Create(next).ElementToScreen(item).Compose(LayerEraseMask.UnitToLocal(item)).Compose(current.Strokes[^1].BrushToUnit);
                    if (mapping.TryTransformBounds(brushArea, out var bounds)) { AddBounds(bounds); continue; }
                }
                Add(before.Document, prior);
            }
            Add(next, item);
        }
        foreach (var item in old.Values) Add(before.Document, item);
        AddTransientDamage();
        return damage;

        void AddTransientDamage()
        {
            if (presentationDamage is not null) foreach (var bounds in presentationDamage) AddBounds(bounds);
            if (windowDamage is not null) foreach (var bounds in windowDamage) AddBounds(bounds);
            if (after.PixelDamage is { } pixels) damage.AddRange(pixels);
            if (before.AnimationTime != after.AnimationTime)
                foreach (var bounds in renderer.AnimatedImageBounds(next, assets)) AddBounds(bounds);
        }

        void Add(SceneDocument document, CanvasElement item)
        {
            if (!item.Visible || item.Style.Opacity <= 0) return;
            AddBounds(SceneRenderer.ProjectedBounds(document, item, includeStroke: true));
        }
        void AddBounds(RectD bounds)
        {
            if (bounds.IsEmpty) return;
            var area = bounds.Inflate(3);
            if (after.Context.View is { } view && view != CanvasViewTransform.Identity)
                area = view.Matrix.TransformBounds(area).Inflate(2);
            double left = Math.Floor(area.Left + after.Context.Origin.X), top = Math.Floor(area.Top + after.Context.Origin.Y);
            double right = Math.Ceiling(area.Right + after.Context.Origin.X), bottom = Math.Ceiling(area.Bottom + after.Context.Origin.Y);
            if (!double.IsFinite(left + top + right + bottom) || right - left > int.MaxValue || bottom - top > int.MaxValue)
            { damage.AddRange(after.Outputs); return; }
            damage.Add(new((int)left, (int)top, (int)(right - left), (int)(bottom - top)));
        }
    }
}
