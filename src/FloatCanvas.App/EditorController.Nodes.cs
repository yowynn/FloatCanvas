using FloatCanvas.Core;
using FloatCanvas.Windows;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal sealed partial class EditorController
{
    private SelectionTransformSnapshot? nodeTransform;
    private Dictionary<Guid, CanvasElement> nodeOriginalElements = [];
    private Dictionary<Guid, CanvasElement> nodeOriginalAuthoredElements = [];
    private CanvasMapping? nodeStartMapping;
    private sealed record CardResize(ContainerBillboard Card, LayerPlacement Parent, LayerPlacement Authored,
        LayerPlacement SurfaceParent, bool OwnsDepth);
    private CardResize? resizeCard;
    private readonly Dictionary<Guid, Guid?> drawingParents = [];
    private bool suppressGeometryNotifications;
    private bool geometryNotificationPending;

    private void InsertWorldDrawing()
    {
        if (drawing is null) return;
        if (screenBillboardDrawing) return;
        new SceneGraph(Session.Document).InsertElement(drawing, Session.EditScopeId, rootCanvas: Session.ActiveRootCanvas);
        drawingParents[drawing.Id] = Session.EditScopeId;
    }
    private void BeginWorldEndpoint(CanvasElement source)
    {
        drawingParents[source.Id] = source.GroupId;
        drawing = new SceneGraph(Session.Document).ToWorld(source);
    }
    private void PublishDrawing()
    {
        if (drawing is null || !drawingParents.TryGetValue(drawing.Id, out var parent)) return;
        var graph = new SceneGraph(Session.Document); var source = graph.FindElement(drawing.Id);
        if (source is null) return;
        var local = graph.ToLocal(drawing, parent);
        // Visibility and locking are source properties; resolving a parent's state must not bake it into its child.
        local.Visible = source.Visible; local.Locked = source.Locked;
        CopyGeometry(source, local);
    }
    private void NotifyGeometryChanged()
    {
        if (suppressGeometryNotifications) { geometryNotificationPending = true; return; }
        geometryNotificationPending = false;
        if (screenBillboardDrawing) { Changed?.Invoke(); return; }
        PublishDrawing(); Session.NotifyChanged();
    }
    private void CommitPointerEdit()
    {
        if (!OwnsPointerTransaction) return;
        bool screenDraft = screenBillboardDrawing;
        if (screenDraft) PublishScreenBillboard(); else PublishDrawing();
        publishingScreenBillboard = screenDraft;
        try { Session.Commit(); }
        finally { publishingScreenBillboard = false; }
        if (screenDraft)
        {
            ClearBillboardDepth();
            ScreenBillboardCommitted?.Invoke();
        }
    }
    internal bool RotatingGroup => gesture == "rotate" && nodeTransform is not null && HasNodeSelection;

    private bool HasNodeSelection
    {
        get
        {
            var graph = SceneGraph.Read(Session.Document);
            return Session.Selection.Any(id => graph.FindElement(id) is null && !graph.IsLocked(id));
        }
    }
    private bool UsesHierarchicalSelection => viewPlacement is not null || HasNodeSelection || Session.TransformIndividually || Session.SelectedElements().Any(element => element.GroupId is not null) ||
        Session.Selection.Count > 1 && Session.SelectedElements().Any(element => element.IsBillboard);

    private void PrepareNodeTransform()
    {
        nodeTransform = null; nodeOriginalElements.Clear(); nodeOriginalAuthoredElements.Clear();
        if (gesture != "move" && (!UsesHierarchicalSelection || gesture is not ("rotate" or "resize"))) return;
        nodeTransform = Session.CaptureSelectionTransform();
        nodeOriginalElements = SelectedEditingWorldElements(editableOnly: true).ToDictionary(element => element.Id, element => element);
        nodeOriginalAuthoredElements = Session.Document.Elements.Where(element => nodeOriginalElements.ContainsKey(element.Id)).ToDictionary(element => element.Id, element => element.Clone());
        nodeStartMapping = CurrentCanvasMapping;
    }
    private bool WriteWorldElement(CanvasElement candidate)
    {
        var graph = new SceneGraph(Session.Document); var source = graph.FindElement(candidate.Id);
        if (source is null || graph.IsLocked(source.Id)) return false;
        if (!CurrentCanvasMapping.IsElementSafe(candidate)) return false;
        var local = graph.ToLocal(candidate, source.GroupId);
        // The displayed snapshot includes inherited opacity. Resizing edits only the authored geometry.
        local.Style.Opacity = source.Style.Opacity;
        CopyGeometry(source, local); return true;
    }
    private static void CopyGeometry(CanvasElement target, CanvasElement source)
    {
        target.Width = source.Width; target.Height = source.Height; target.CornerRadius = source.CornerRadius;
        target.Points = source.Points.Snapshot(); target.TextFrameFixed = source.TextFrameFixed; target.TextAutoWidth = source.TextAutoWidth; target.Style = source.Style;
        target.Text = source.Text; target.Number = source.Number; target.NumberFormat = source.NumberFormat; target.NumberTextSizeMode = source.NumberTextSizeMode;
        target.ConstrainAspect = source.ConstrainAspect; EditorSession.CopyPlacement(target, source);
    }
    private bool MoveNodeSelection(PointD point, OverlayModifiers modifiers)
    {
        if (nodeTransform is null || gesture is not ("move" or "rotate" or "resize")) return false;
        var mapping = CurrentCanvasMapping;
        bool directLeaf = nodeOriginalElements.Count == 1 && !HasNodeSelection;
        if (directLeaf && nodeOriginalElements.Values.Single() is { BillboardSurface: not null } surfaceMember &&
            nodeOriginalAuthoredElements.TryGetValue(surfaceMember.Id, out var authored))
            return MoveSurfaceMember(surfaceMember, authored, modifiers);
        if (directLeaf && nodeOriginalElements.Values.Single() is { IsBillboard: true } billboard)
        {
            var candidate = billboard.Clone();
            if (gesture == "move")
            {
                if (!(nodeStartMapping ?? mapping).ElementToScreen(billboard).TryInverse(out var inverse) ||
                    !BillboardGeometry.TryMoveAnchor(billboard, mapping, inverse.TransformPoint(startScreen), pointerScreen, out var anchor)) { RejectPointer(); return true; }
                candidate.BillboardAnchor = billboard.BillboardAnchor + ConstrainViewMove(anchor - billboard.BillboardAnchor, modifiers);
            }
            else if (gesture == "rotate")
            {
                var center = mapping.ElementToScreen(billboard).TransformPoint(ElementGeometry.LocalBounds(billboard).Center);
                double angle = (Math.Atan2(pointerScreen.Y - center.Y, pointerScreen.X - center.X) - Math.Atan2(startScreen.Y - center.Y, startScreen.X - center.X)) * 180 / Math.PI;
                if ((modifiers & OverlayModifiers.Shift) != 0) angle = Math.Round(angle / 15) * 15;
                candidate.Transform = ViewDelta(Affine2D.Rotation(angle), linearOnly: true).Compose(billboard.Transform);
            }
            else
            {
                if (!TryResizeLeaf(candidate, billboard, modifiers)) { RejectPointer(); return true; }
            }
            if (!WriteWorldElement(candidate)) RejectPointer(); else NotifyGeometryChanged();
            return true;
        }
        if (directLeaf && gesture == "resize" && singleResize is { } drag)
        {
            var candidate = drag.Source.Clone();
            if (!TryResizeLeaf(candidate, drag.Source, modifiers) || !WriteWorldElement(candidate)) RejectPointer();
            else NotifyGeometryChanged();
            return true;
        }
        var pivot = gesture == "resize" ? ResizePivot(selectionBounds,start) : selectionBounds.Center; Affine2D delta; double elevation = 1;
        if (gesture == "move")
        {
            var displacement = ConstrainViewMove(point - start, modifiers);
            var grabbed = nodeOriginalElements.Values.FirstOrDefault(element => element.IsBillboard &&
                ElementGeometry.PointInPolygon(startScreen, Corners(ElementGeometry.LocalBounds(element)).Select((nodeStartMapping ?? mapping).ElementToScreen(element).TransformPoint).ToArray()));
            if (grabbed is not null && (nodeStartMapping ?? mapping).ElementToScreen(grabbed).TryInverse(out var inverse) &&
                BillboardGeometry.TryMoveAnchor(grabbed, mapping, inverse.TransformPoint(startScreen), pointerScreen, out var moved))
                displacement = ConstrainViewMove(moved - grabbed.BillboardAnchor, modifiers);
            delta = Affine2D.Translation(displacement.X, displacement.Y);
        }
        else if (gesture == "rotate")
        {
            if (activeGroupFrame is { Planar: true } group) pivot = group.World.TransformPoint(group.Bounds.Center);
            delta = RotationDelta(pivot, start, point, modifiers);
        }
        else if (activeGroupFrame is { } group && groupResize is { } axes)
        {
            if (!axes.TryScale(pointerScreen, (modifiers & OverlayModifiers.Shift) == 0, out var scale)) { RejectPointer(); return true; }
            delta = scale == Affine2D.Identity ? Affine2D.Identity :
                group.World.Compose(Affine2D.Around(axes.Pivot, scale)).Compose(group.World.Inverse());
            elevation = scale.M22;
            if (scale != Affine2D.Identity && resizeCard is { } card &&
                !TryResizeCard(card, group, axes.Pivot, scale, out delta, out elevation)) { RejectPointer(); return true; }
        }
        else if (singleResize is { Source.IsBillboard: false } frame && (frame.AfterProjection || frame.Source.ProjectivePlacement is null))
        {
            // A selected container with one visible leaf shows that leaf's frame,
            // but the transform belongs to the container, not its shared contents.
            bool uniform = (HasNodeSelection || nodeOriginalElements.Values.All(ElementGeometry.PreservesAspect)) ^ ((modifiers & OverlayModifiers.Shift) != 0);
            if (!frame.Axes.TryScale(pointerScreen, uniform, out var scale)) { RejectPointer(); return true; }
            var basis = frame.Source.Transform;
            delta = scale == Affine2D.Identity ? Affine2D.Identity : basis.Compose(Affine2D.Around(frame.Axes.Pivot, scale)).Compose(basis.Inverse());
            elevation = scale.M22;
        }
        else
        {
            var from = start - pivot; var to = point - pivot;
            double sx = Math.Abs(from.X) < 1 ? 1 : Math.Max(.02, to.X / from.X);
            double sy = Math.Abs(from.Y) < 1 ? 1 : Math.Max(.02, to.Y / from.Y);
            if ((HasNodeSelection || nodeOriginalElements.Values.All(ElementGeometry.PreservesAspect)) ^ ((modifiers & OverlayModifiers.Shift) != 0)) sx = sy = UniformScale(from, to);
            delta = Affine2D.Around(pivot, Affine2D.Scale(sx, sy)); elevation = sy;
        }
        if (!Session.TryApplySelectionTransform(nodeTransform, delta, elevation, individually: activeGroupFrame is null ? null : false, displayMapping: CurrentCanvasMapping)) RejectPointer();
        return true;
    }
    private bool TryResizeCard(CardResize card, GroupFrame frame, PointD pivot, Affine2D scale, out Affine2D delta, out double elevation)
    {
        delta = Affine2D.Identity; elevation = scale.M22;
        var placement = card.Parent.Compose(card.Authored);
        var original = placement.PlaneTransform;
        var reference = Affine2D.Around(pivot, scale).TransformPoint(card.Card.ReferencePoint);
        PointD anchor;
        double depthRatio = 1;
        if (card.OwnsDepth)
        {
            // The authored translation is the ground anchor. Place the resized reference
            // first, then recover its ground point and compensate for its new depth.
            var mapping = nodeStartMapping ?? CurrentCanvasMapping;
            double height = card.Card.Height * placement.ElevationScale;
            if (!mapping.TryGetDepthScale(new(original.OffsetX, original.OffsetY), out double before) ||
                !frame.ToScreen.TryTransformPoint(reference, out var screen) ||
                !mapping.TryToPlane(screen + new PointD(0, height * before * elevation), out anchor) ||
                !mapping.TryGetDepthScale(anchor, out double after)) return false;
            depthRatio = before / after;
            elevation *= depthRatio;
        }
        else
        {
            // A nested or independently viewed card is flattened in its parent plane.
            var inner = card.SurfaceParent.Compose(card.Authored);
            var body = card.Card.FlatPlacement(inner).TransformPoint(reference);
            var ground = body + new PointD(0, card.Card.Height * inner.ElevationScale * elevation);
            anchor = card.Parent.PlaneTransform.TransformPoint(card.SurfaceParent.PlaneTransform.Inverse().TransformPoint(ground));
        }
        var resized = (original.Compose(scale).Compose(Affine2D.Scale(depthRatio, depthRatio))) with { OffsetX = anchor.X, OffsetY = anchor.Y };
        delta = resized.Compose(original.Inverse());
        return true;
    }
    private bool MoveSurfaceMember(CanvasElement displayed, CanvasElement authored, OverlayModifiers modifiers)
    {
        var candidate = authored.Clone();
        if (gesture == "resize")
        {
            if (!TryResizeLeaf(candidate, authored, modifiers)) { RejectPointer(); return true; }
        }
        else
        {
            var mapping = nodeStartMapping ?? CurrentCanvasMapping;
            if (!mapping.ElementToScreen(displayed).TryInverse(out var inverse) ||
                !inverse.TryTransformPoint(startScreen, out var first) || !inverse.TryTransformPoint(pointerScreen, out var last))
            { RejectPointer(); return true; }
            var local = ElementGeometry.LocalToPlane(authored);
            if (gesture == "move")
            {
                var shift = local.TransformPoint(last) - local.TransformPoint(first);
                if ((modifiers & OverlayModifiers.Shift) != 0) shift = Math.Abs(shift.X) >= Math.Abs(shift.Y) ? new(shift.X, 0) : new(0, shift.Y);
                BillboardGeometry.ApplyPlaneTransform(candidate, Affine2D.Translation(shift.X, shift.Y));
            }
            else
            {
                var center = ElementGeometry.LocalBounds(authored).Center;
                var from = first - center; var to = last - center;
                double angle = (Math.Atan2(to.Y, to.X) - Math.Atan2(from.Y, from.X)) * 180 / Math.PI;
                if ((modifiers & OverlayModifiers.Shift) != 0) angle = Math.Round(angle / 15) * 15;
                if (authored.IsBillboard) candidate.Transform = Affine2D.Rotation(angle).Compose(authored.Transform);
                else BillboardGeometry.ApplyPlaneTransform(candidate, Affine2D.Around(local.TransformPoint(center), Affine2D.Rotation(angle)));
            }
        }
        var graph = new SceneGraph(Session.Document);
        if (!CurrentCanvasMapping.IsElementSafe(graph.ScopeContainerPlacement(candidate.GroupId).Resolve(candidate))) RejectPointer();
        else { CopyGeometry(graph.FindElement(candidate.Id)!, candidate); Session.NotifyChanged(); }
        return true;
    }
    private Affine2D ViewDelta(Affine2D delta, bool linearOnly = false)
    {
        if (viewPlacement is not { } placement) return delta;
        var transform = linearOnly ? placement.PlaneTransform with { OffsetX = 0, OffsetY = 0 } : placement.PlaneTransform;
        return transform.Inverse().Compose(delta).Compose(transform);
    }
    internal void TransformSelectionInCanvas(Affine2D delta) => Session.Execute(L.Get("History.TransformElements"), _ =>
    {
        if (!TryTransformSelectionInCanvas(Session.CaptureSelectionTransform(), delta))
            throw new InvalidOperationException(L.Get("Perspective.InputOutsidePlane"));
    });
    internal bool TryTransformSelectionInCanvas(SelectionTransformSnapshot original, Affine2D delta) =>
        Session.TryApplySelectionTransform(original, ViewDelta(delta), displayMapping: CurrentCanvasMapping);
    private Affine2D RotationDelta(PointD pivot, PointD first, PointD last, OverlayModifiers modifiers)
    {
        var transform = viewPlacement?.PlaneTransform ?? Affine2D.Identity;
        var center = transform.TransformPoint(pivot); var from = transform.TransformPoint(first) - center; var to = transform.TransformPoint(last) - center;
        double angle = (Math.Atan2(to.Y, to.X) - Math.Atan2(from.Y, from.X)) * 180 / Math.PI;
        if ((modifiers & OverlayModifiers.Shift) != 0) angle = Math.Round(angle / 15) * 15;
        return ViewDelta(Affine2D.Around(center, Affine2D.Rotation(angle)));
    }
    private PointD ConstrainViewMove(PointD delta, OverlayModifiers modifiers)
    {
        if (viewPlacement is not { } placement) return ConstrainMove(delta, modifiers);
        var linear = placement.PlaneTransform with { OffsetX = 0, OffsetY = 0 };
        return linear.Inverse().TransformPoint(ConstrainMove(linear.TransformPoint(delta), modifiers));
    }
}
