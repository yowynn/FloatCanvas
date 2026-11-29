using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using FloatCanvas.Core;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

/// <summary>One transform contract for permanent groups and temporary node selections.</summary>
internal sealed class NodeTransformPanel : StackPanel
{
    private readonly Func<EditorSession> getSession;
    private readonly Func<bool> canMutate;
    private readonly Dictionary<string, NumericValueField> fields = [];
    private readonly SegmentedChoice mode = new();
    private readonly FrameworkElement pivotRow;
    private readonly SegmentedChoice placement = new();
    private readonly FrameworkElement placementRow;
    private readonly FrameworkElement heightRow;
    private readonly FrameworkElement flipRow;
    private readonly PropertyLabel angleLabel = new(L.Get("GroupTransform.RotationDelta"));
    private readonly AspectRatioButton aspect = new() { IsChecked = true };
    private readonly Button enter = new() { Height = PropertyPanelLayout.ControlHeight, Margin = PropertyPanelLayout.RowMargin };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11 };
    private EditorSession? editingSession;
    private SelectionTransformSnapshot? original;
    private Guid[] selection = [];
    private long transaction;
    private RectD bounds;
    private (double Angle, Affine2D Parent, PointD Pivot)? groupRotation;
    private bool refreshing;
    internal bool IsEditing => editingSession is not null;
    internal event Action<Guid>? EditPrefabRequested;
    internal bool HasCurrentContext => editingSession is { IsTransactionActive: true } session && ReferenceEquals(session, getSession()) &&
        session.TransactionId == transaction && session.Selection.SetEquals(selection);
    internal bool IsApplicable
    {
        get
        {
            var session = getSession();
            var targets = session.PropertyTargetIds();
            return targets.Length > 1 || targets is [var id] && SceneGraph.Read(session.Document).FindElement(id) is null;
        }
    }

    internal NodeTransformPanel(Func<EditorSession> getSession, Func<bool> canMutate, Action? completeInspectorEdit = null)
    {
        this.getSession = getSession; this.canMutate = canMutate;
        placement.Add(L.Get("Billboard.GroupSurface"), false, SegmentedChoicePreviews.Icon("surface"));
        placement.Add(L.Get("Billboard.Name"), true, SegmentedChoicePreviews.Icon("billboard"));
        placement.ToolTip = L.Get("Billboard.GroupModeHint");
        placementRow = PropertyPanelLayout.Row(new PropertyLabel(L.Get("Billboard.Placement")), placement);
        placement.SelectionChanged += (_, _) =>
        {
            if (refreshing || !canMutate() || placement.SelectedValue is not bool enabled || getSession().PropertyTargetIds(true) is not [var id]) return;
            CompletePendingEdit();
            try { getSession().SetContainerBillboard(id, enabled); Refresh(); }
            catch (InvalidOperationException error) { Refresh(); status.Text = error.Message; }
        };
        Visibility = Visibility.Collapsed;
        mode.Add(L.Get("GroupTransform.Overall"), false, SegmentedChoicePreviews.Icon("combined"));
        mode.Add(L.Get("GroupTransform.Individual"), true, SegmentedChoicePreviews.Icon("canvas"));
        pivotRow = PropertyPanelLayout.Row(new PropertyLabel(L.Get("GroupTransform.Pivot")), mode);
        Children.Add(pivotRow);
        mode.SelectionChanged += (_, _) => { if (!refreshing && mode.SelectedValue is bool value) { CompletePendingEdit(); getSession().TransformIndividually = value; Refresh(); } };
        foreach (var (key, label) in new[] { ("X", "X"), ("Y", "Y"), ("W", L.Get("Inspector.Width")), ("H", L.Get("Inspector.Height")), ("Angle", L.Get("GroupTransform.RotationDelta")), ("CardHeight", L.Get("Billboard.Height")), ("Opacity", L.Get("Inspector.Opacity")) })
        {
            var field = key == "Opacity" ? new NumericValueField(0, 100, sliderMinimum: 0, sliderMaximum: 100, step: 1) : key == "Angle" ? new NumericValueField(-360000, 360000, sliderMinimum: -180, sliderMaximum: 180) :
                key is "W" or "H" ? new NumericValueField(.01, 100_000_000, sliderMinimum: 1, sliderMaximum: 2000) :
                new NumericValueField(-100_000_000, 100_000_000, sliderMinimum: -1000, sliderMaximum: 1000);
            fields.Add(key, field); field.Unit = key == "Opacity" ? "%" : key == "Angle" ? "°" : "px";
            field.SetScrubAnchor(NumericPropertyIcon.ForProperty(key), label);
            AutomationProperties.SetName(field.Input, label); AutomationProperties.SetName(field.Slider, label);
            if (key is "Angle" or "Opacity")
            {
                var caption = key == "Angle" ? angleLabel : new PropertyLabel(label); field.SetLabel(caption);
                Children.Add(PropertyPanelLayout.Row(caption, field));
            }
            field.CanBeginGesture = BeginEdit;
            field.ValueChanged += _ => { if (!refreshing && field.IsInteracting) Publish(key); };
            field.GestureCompleted += commit => { if (commit) CompletePendingEdit(); else CancelEditing(); };
            field.SliderValueCommitted += () => { if (!refreshing) { Publish(key); CompletePendingEdit(); } };
            field.Input.LostKeyboardFocus += (_, _) => { if (!refreshing && !field.IsInteracting) { Publish(key); CompletePendingEdit(); } };
            field.Input.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && IsEditing) { CancelEditing(); Refresh(); e.Handled = true; }
            };
        }
        flipRow = CreateFlipRow(getSession, canMutate, completeInspectorEdit ?? CompletePendingEdit, message => status.Text = message);
        Children.Insert(2, flipRow); // After rotation and before opacity.
        Children.Insert(1, PropertyPanelLayout.Row(new PropertyLabel(L.Get("Property.Position")), PropertyPanelLayout.Pair(fields["X"], fields["Y"])));
        Children.Insert(2, PropertyPanelLayout.Row(new PropertyLabel(L.Get("Property.Size")), PropertyPanelLayout.Pair(fields["W"], fields["H"], aspect)));
        heightRow = PropertyPanelLayout.Row(new PropertyLabel(L.Get("Billboard.Height")), fields["CardHeight"]);
        Children.Add(placementRow); Children.Add(heightRow);
        enter.Content = L.Get("GroupTransform.Enter");
        enter.Click += (_, _) =>
        {
            CompletePendingEdit(); var session = getSession();
            if (!canMutate() || session.Selection.Count != 1 || !session.CanBrowseNode(session.Selection.First())) return;
            if (session.Selection.Count == 1 && session.Document.Instances.Any(instance => instance.Id == session.Selection.First()))
            { EditPrefabRequested?.Invoke(session.Selection.First()); return; }
            if (session.Selection.Count == 1 && session.Document.Groups.Any(group => group.Id == session.Selection.First())) session.EnterScope(session.Selection.First());
            Refresh();
        };
        Children.Add(enter); Children.Add(status);
        Unloaded += (_, _) => CompletePendingEdit();
    }
    internal void Refresh()
    {
        if (IsEditing) return;
        var session = getSession(); Visibility = IsApplicable ? Visibility.Visible : Visibility.Collapsed;
        if (!IsApplicable) return;
        refreshing = true;
        try
        {
            var graph = new SceneGraph(session.Document);
            var targets = session.PropertyTargetIds();
            pivotRow.Visibility = targets.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            bool editable = canMutate() && !session.IsReadOnly && !graph.IsLocked(targets[0]) && !session.IsTransactionActive;
            aspect.IsEnabled = mode.IsEnabled = editable;
            Guid? container = targets is [var id] && graph.FindElement(id) is null ? id : null;
            var card = container is { } node ? graph.ContainerBillboard(node) : null;
            placementRow.Visibility = container is not null ? Visibility.Visible : Visibility.Collapsed;
            heightRow.Visibility = card is not null ? Visibility.Visible : Visibility.Collapsed;
            placement.SelectedValue = card is not null; placement.IsEnabled = editable;
            placement.ToolTip = L.Get("Billboard.GroupModeHint") +
                (container is { } legacy && graph.FindGroup(legacy)?.OrderMode == GroupOrderMode.LegacyPassThrough ? "\n" + L.Get("Layers.CollectHint") : "");
            fields["CardHeight"].SetModelValue(card?.Height ?? 0);
            mode.SelectedValue = session.TransformIndividually;
            var current = Bounds(session);
            fields["X"].SetModelValue(current.X); fields["Y"].SetModelValue(current.Y);
            fields["W"].SetModelValue(Math.Max(.01, current.Width)); fields["H"].SetModelValue(Math.Max(.01, current.Height));
            var group = session.Selection.Count == 1 ? graph.FindGroup(session.Selection.First()) : null;
            var angle = fields["Angle"];
            string label = L.Get(group is null ? "GroupTransform.RotationDelta" : "Inspector.Angle");
            if (angleLabel.Text != label)
            {
                angleLabel.Text = label;
                angle.SetScrubAnchor(NumericPropertyIcon.ForProperty("Angle"), label);
                AutomationProperties.SetName(angle.Input, label); AutomationProperties.SetName(angle.Slider, label);
            }
            angle.SetModelValue(group?.Angle ?? 0);
            var opacity = targets.Select(graph.NodeOpacity).Distinct().ToArray();
            fields["Opacity"].SetModelValue(opacity.FirstOrDefault(1) * 100);
            if (opacity.Length > 1) fields["Opacity"].ShowPlaceholder("");
            flipRow.IsEnabled = editable && session.CanFlipSelection;
            foreach (var field in fields.Values) field.IsEnabled = editable;
            fields["W"].IsEnabled = fields["H"].IsEnabled = editable && current.Width > 0 && current.Height > 0;
            enter.Visibility = session.Selection.Count == 1 && (graph.FindGroup(session.Selection.First()) is not null || graph.FindInstance(session.Selection.First()) is not null) ? Visibility.Visible : Visibility.Collapsed;
            enter.IsEnabled = canMutate() && container is { } browse && session.CanBrowseNode(browse);
            status.Text = L.Get(group is not null ? "GroupTransform.GroupAngleHelp" : targets.Length > 1 ? "GroupTransform.LayoutHelp" : "GroupTransform.SingleLayoutHelp");
        }
        finally { refreshing = false; }
    }
    internal static FrameworkElement CreateFlipRow(Func<EditorSession> getSession, Func<bool> canMutate,
        Action completeEdit, Action<string> showError)
    {
        var buttons = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Columns = 2 };
        foreach (bool horizontal in new[] { true, false })
        {
            string label = L.Get(horizontal ? "GroupTransform.FlipHorizontal" : "GroupTransform.FlipVertical");
            var icon = CommandGlyphs.Create(horizontal ? CommandGlyphs.FlipHorizontal : CommandGlyphs.FlipVertical);
            icon.Margin = new Thickness(0, 0, 4, 0);
            var content = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(icon);
            content.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            var button = new Button { Content = content, MinHeight = PropertyPanelLayout.ControlHeight,
                HorizontalContentAlignment = HorizontalAlignment.Center, ToolTip = label,
                Padding = new Thickness(3, 0, 3, 0), Margin = new Thickness(horizontal ? 0 : 2, 0, horizontal ? 2 : 0, 0) };
            AutomationProperties.SetName(button, label);
            button.Click += (_, _) =>
            {
                completeEdit();
                if (!canMutate()) return;
                try { getSession().FlipSelection(horizontal); }
                catch (InvalidOperationException error) { showError(error.Message); }
            };
            buttons.Children.Add(button);
        }
        return PropertyPanelLayout.Row(new PropertyLabel(L.Get("GroupTransform.Flip")), buttons);
    }

    private static RectD Bounds(EditorSession session)
    {
        var targets = session.PropertyTargetIds();
        if (session.SelectionBounds(editableOnly: session.PropertyTargetIds(true).Length > 0) is { } bounds) return bounds;
        var graph = new SceneGraph(session.Document);
        return targets.Where(id => graph.FindGroup(id) is not null || graph.FindInstance(id) is not null)
            .Select(id => graph.NodeWorldPlacement(id).PlaneTransform.TransformPoint(default))
            .Select(point => new RectD(point.X, point.Y, 0, 0)).DefaultIfEmpty(default).Aggregate(RectD.Union);
    }
    private bool BeginEdit()
    {
        if (!canMutate()) { CancelEditing(); return false; }
        if (IsEditing) return ReferenceEquals(editingSession, getSession()) && editingSession!.Selection.SetEquals(selection);
        var session = getSession();
        if (!canMutate() || session.IsTransactionActive || !IsApplicable) return false;
        var graph = new SceneGraph(session.Document);
        if (session.IsReadOnly || session.Selection.All(graph.IsLocked)) return false;
        bounds = Bounds(session); selection = session.Selection.ToArray();
        groupRotation = null;
        if (selection is [var id] && graph.FindGroup(id) is { } group)
        {
            var parent = graph.ParentWorldPlacement(id).PlaneTransform;
            var world = graph.NodeWorldPlacement(id).PlaneTransform;
            var leaves = session.SelectedWorldElements().ToArray();
            var center = leaves.Length > 0 && leaves.All(element => !element.IsBillboard)
                ? world.TransformPoint(ElementGeometry.PlanarGroupBounds(leaves, world).Center) : bounds.Center;
            groupRotation = (group.Angle, parent, parent.Inverse().TransformPoint(center));
        }
        original = session.CaptureSelectionTransform();
        session.BeginTransaction(L.Get("Editor.History.Transform")); transaction = session.TransactionId; editingSession = session;
        return true;
    }
    private void Publish(string key)
    {
        if (refreshing || !fields[key].TryGetValue(out double value) || !BeginEdit()) return;
        var session = editingSession!;
        if (!ReferenceEquals(session, getSession()) || !session.Selection.SetEquals(selection) || !session.IsTransactionActive || session.TransactionId != transaction) { CancelEditing(); return; }
        if (key == "CardHeight")
        {
            if (session.PropertyTargetIds(true) is [var id] && !session.TryUpdateContainerBillboardHeight(id, value)) status.Text = L.Get("Perspective.InputOutsidePlane");
            return;
        }
        if (key == "Opacity") { session.TrySetSelectionOpacity(value / 100); return; }
        if (session.TransformIndividually && key is "X" or "Y")
        {
            if (!session.TrySetIndividualSelectionPosition(original!, key == "X" ? value : null, key == "Y" ? value : null))
                status.Text = L.Get("Perspective.InputOutsidePlane");
            return;
        }
        Affine2D delta; double elevation = 1;
        if (key == "X") delta = Affine2D.Translation(value - bounds.X, 0);
        else if (key == "Y") delta = Affine2D.Translation(0, value - bounds.Y);
        else if (key == "Angle" && groupRotation is { } group)
        {
            double degrees = Math.IEEERemainder(value - group.Angle, 360);
            delta = Math.Abs(degrees) < 1e-10 ? Affine2D.Identity :
                group.Parent.Compose(Affine2D.Around(group.Pivot, Affine2D.Rotation(degrees))).Compose(group.Parent.Inverse());
        }
        else if (key == "Angle") delta = Affine2D.Around(bounds.Center, Affine2D.Rotation(value));
        else
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            double sx = key == "W" ? value / bounds.Width : 1, sy = key == "H" ? value / bounds.Height : 1;
            if (aspect.IsChecked == true) sx = sy = key == "W" ? sx : sy;
            delta = Affine2D.Around(bounds.Center, Affine2D.Scale(sx, sy)); elevation = sy;
        }
        if (!session.TryApplySelectionTransform(original!, delta, elevation, key is "X" or "Y" || key == "Angle" && groupRotation.HasValue ? false : null))
            status.Text = L.Get("Perspective.InputOutsidePlane");
    }
    internal void CompletePendingEdit()
    {
        var session = editingSession; editingSession = null; original = null;
        if (session is not null && session.IsTransactionActive && session.TransactionId == transaction)
        {
            if (canMutate()) session.Commit(); else session.Cancel();
        }
        Refresh();
    }
    internal void CancelEditing()
    {
        var session = editingSession; editingSession = null; original = null;
        if (session is not null && session.IsTransactionActive && session.TransactionId == transaction) session.Cancel();
    }
}
