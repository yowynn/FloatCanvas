using FloatCanvas.Core;
using FloatCanvas.Windows;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal sealed partial class EditorController
{
    private sealed class MaskTarget(CanvasElement source, CanvasElement shown, EraseMaskStroke stroke, RectD localInk)
    {
        public readonly CanvasElement Source = source, Shown = shown;
        public readonly LayerEraseMask? Original = source.EraseMask;
        public readonly RectD LocalInk = localInk;
        public EraseMaskStroke Stroke = stroke;
    }
    private readonly Dictionary<Guid, MaskTarget> maskTargets = [];
    internal bool LocalEraserActive => gesture == "local-erase" && OwnsPointerTransaction;
    private SceneDocument? maskPickScene;
    private EditorSession? lastMaskSession;
    private Guid[] lastMaskIds = [];
    private bool maskFollowsHit, maskGroupHint;
    private long maskRevision, maskScope, lastMaskGeneration;
    private PointD previousMaskPoint;
    private double nextMaskDistance;

    private void StartMask()
    {
        Cancel();
        if (Session.IsTransactionActive || CanvasContentHidden || !Session.CanInsertInEditScope || Eraser.Flow <= 0) return;
        gesture = "local-erase";
        maskPickScene = PickingDocument;
        maskRevision = Session.PreviewRevision; maskScope = Session.EditScopeVersion;
        maskFollowsHit = Session.Selection.Count == 0;
        IEnumerable<Guid> ids = Session.Selection;
        if (maskFollowsHit && Eraser.Restore && ReferenceEquals(lastMaskSession, Session) && lastMaskGeneration == Session.DocumentGeneration)
            ids = lastMaskIds;
        foreach (var id in ids) AddMaskTarget(id);
        if (maskTargets.Count != 0 || Session.Selection.Count != 0) maskFollowsHit = false;
        previousMaskPoint = pointerScreen;
        nextMaskDistance = Math.Max(.25, Eraser.Size * .12);
        AdvanceMask(pointerScreen, first: true);
    }

    private void AddMaskTarget(Guid id)
    {
        var graph = SceneGraph.Read(Session.Document);
        if (graph.FindElement(id) is not { } source || graph.ParentId(id) != Session.EditScopeId)
        {
            if (!maskGroupHint) { maskGroupHint = true; Message?.Invoke(L.Get("Eraser.EnterGroup")); }
            return;
        }
        if (!graph.IsVisible(id) || graph.IsLocked(id) || Eraser.Restore && source.EraseMask is null ||
            SceneCanvasRoots.Resolve(Session.Document, id, graph) != Session.ActiveRootCanvas) return;
        var document = maskPickScene!;
        var shown = document.Elements.FirstOrDefault(e => e.Id == id);
        if (shown is not { Visible: true } || shown.Style.Opacity <= 0) return;
        var mapping = CanvasMapping.Create(document, PickingRootCanvas);
        var matrix = Projective2D.FromAffine(canvasView.Matrix).Compose(mapping.ElementToScreen(shown));
        if (!matrix.Compose(LayerEraseMask.UnitToLocal(shown)).TryInverse(out var inverse)) return;
        var stroke = new EraseMaskStroke(inverse, Eraser.Size / 2, Eraser.Hardness / 100, Eraser.Flow / 100, Eraser.Restore, []);
        var localInk = ElementGeometry.StrokedLocalBounds(shown);
        if (!LayerEraseMask.UnitToLocal(shown).Inverse().TryTransformBounds(localInk, out var unitBounds)) return;
        maskTargets[id] = new(source, shown, stroke, unitBounds);
    }

    private void AdvanceMask(PointD point, bool first = false)
    {
        if (maskScope != Session.EditScopeVersion || !OwnsPointerTransaction &&
            (maskRevision != Session.PreviewRevision || Session.IsTransactionActive)) { Cancel(); return; }
        double distance = previousMaskPoint.DistanceTo(point);
        if (!first && distance == 0) return;
        var changed = new HashSet<Guid>();
        bool overCapacity = false;
        double spacing = Math.Max(.25, Eraser.Size * .12);
        // Pointer coordinates come from the desktop. An impossible jump terminates this gesture
        // instead of allocating millions of brush impressions in a single input callback.
        if (!double.IsFinite(distance) || distance / spacing > 100000) { Cancel(); return; }
        if (first) Dab(point);
        else
        {
            var direction = (point - previousMaskPoint) * (1 / distance);
            for (; !overCapacity && nextMaskDistance <= distance; nextMaskDistance += spacing)
                Dab(previousMaskPoint + direction * nextMaskDistance);
            nextMaskDistance -= distance;
        }
        if (overCapacity) { Cancel(); Message?.Invoke(L.Get("Scene.PathCapacityExceeded")); return; }
        previousMaskPoint = point;
        foreach (var id in changed)
        {
            var target = maskTargets[id];
            target.Source.EraseMask = LayerEraseMask.WithStroke(target.Original, target.Stroke);
        }
        if (changed.Count > 0) Session.NotifyElementsChanged(changed);

        void Dab(PointD p)
        {
            if (maskFollowsHit && FindMaskHit(p) is { } hit)
            {
                AddMaskTarget(hit.Id);
                if (maskTargets.Count > 0) maskFollowsHit = false;
            }
            foreach (var target in maskTargets.Values)
            {
                double r = target.Stroke.Radius;
                if (!target.Stroke.BrushToUnit.TryTransformBounds(new(p.X-r,p.Y-r,2*r,2*r), out var footprint) ||
                    !footprint.Intersects(target.LocalInk)) continue;
                if (target.Stroke.Points.IsEmpty && !Eraser.Restore &&
                    !TouchesMaskInk(target.Shown, p, r)) continue;
                if ((target.Original?.PointCount ?? 0) + target.Stroke.Points.Count >= SceneLimits.MaximumPathPoints)
                { overCapacity = true; return; }
                if (!OwnsPointerTransaction) BeginPointerTransaction(L.Get(Eraser.Restore ? "Eraser.Restore" : "Eraser.Local"));
                target.Stroke = target.Stroke.Append(p);
                changed.Add(target.Source.Id);
            }
        }
    }

    private bool TouchesMaskInk(CanvasElement element, PointD screenPoint, double radius)
    {
        var point = canvasView.ToCanvas(screenPoint);
        double r = radius / canvasView.Zoom;
        return SelectionRenderer.IntersectsElementInk(maskPickScene!, PickingAssets, element,
            new(point.X-r, point.Y-r, 2*r, 2*r), circular: true);
    }

    private CanvasElement? FindMaskHit(PointD p)
    {
        var document = maskPickScene!;
        if (CanvasDepthOrder.IsEnabled(document)) return SelectionRenderer.PickDepth(document, PickingAssets,
            canvasView.ToCanvas(p), Eraser.Size / (2 * canvasView.Zoom), rootCanvas: PickingRootCanvas, circular: true);
        return document.Elements.LastOrDefault(e => IsShownInkSelectable(document, e) &&
            SceneCanvasRoots.Resolve(document, e.Id) == PickingRootCanvas && TouchesMaskInk(e, p, Eraser.Size / 2));
    }

    private void FinishMask()
    {
        if (OwnsPointerTransaction)
        {
            var ids = maskTargets.Values.Where(t => !t.Stroke.Points.IsEmpty).Select(t => t.Source.Id).ToArray();
            CommitPointerEdit();
            lastMaskSession = Session; lastMaskIds = ids; lastMaskGeneration = Session.DocumentGeneration;
        }
        CancelGesture(rollback: false, notify: false);
    }
}
