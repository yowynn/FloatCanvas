using FloatCanvas.Core;
using L = FloatCanvas.Localization.AppText;
using Wpf = System.Windows;
using Controls = System.Windows.Controls;
using Automation = System.Windows.Automation;

namespace FloatCanvas.App;

internal sealed partial class InspectorWindow
{
    private const string MixedEye = "M1,8 C5,2 11,2 15,8 C11,14 5,14 1,8 Z M5,8 H11";
    private const string MixedLock = "M4,7 V4 A4,4 0 0 1 12,4 V7 M3,7 H13 V15 H3 Z M6,11 H10";
    private readonly Controls.StackPanel layerActions = new() { Orientation = Controls.Orientation.Horizontal };
    private Controls.Button visibilityAction = null!, lockingAction = null!;
    private (EditorSession Session, long Revision, Guid? Scope, bool Editable)? layerActionsContext;
    private readonly HashSet<Guid> layerActionsSelection = [];
    internal Func<EditorCommand, bool>? CanRunHeaderCommand { get; set; }
    internal event Action<EditorCommand>? HeaderCommandRequested;
    internal event Action? LocateLayersRequested;

    private void InitializeLayerActions(Action<OverlayContextMenu, Wpf.Window, Guid?>? addLayerToolActions)
    {
        visibilityAction = AddButton(LayersWindow.Eye, "Layers.HideSelected", () => ToggleSelectionFlag(visibility: true));
        lockingAction = AddButton(LayersWindow.Unlock, "Layers.LockSelected", () => ToggleSelectionFlag(visibility: false));
        var menu = new OverlayContextMenu();
        var more = AddButton("M3,8 H3.1 M8,8 H8.1 M13,8 H13.1", "Inspector.LayerActions", () => menu.IsOpen = true);
        menu.PlacementTarget = more;
        menu.Placement = Controls.Primitives.PlacementMode.Bottom;
        more.ContextMenu = menu;
        contextMenus.Add(menu);
        menu.Closed += (_, _) => QueueFocusCheck();

        AddFlag("Layers.ShowSelected", LayerOperation.Show, visibility: true, value: true);
        AddFlag("Layers.HideSelected", LayerOperation.Hide, visibility: true, value: false);
        AddFlag("Layers.LockSelected", LayerOperation.Lock, visibility: false, value: true);
        AddFlag("Layers.UnlockSelected", LayerOperation.Unlock, visibility: false, value: false);
        menu.Items.Add(new Controls.Separator());
        AddCommand("Layers.Group", "Edit.Group");
        AddCommand("Layers.Ungroup", "Edit.Ungroup");
        AddCommand("Layers.Rename", "Selection.Rename");
        AddCommand("Inspector.Duplicate", "Edit.Duplicate");
        menu.Items.Add(new Controls.Separator());
        AddItem("Inspector.LocateLayers", () => LocateLayersRequested is not null && !getSession().IsTransactionActive,
            () => LocateLayersRequested?.Invoke());
        if (addLayerToolActions is not null)
        {
            menu.Items.Add(new Controls.Separator());
            addLayerToolActions(menu, this, null);
        }

        Controls.Button AddButton(string glyph, string label, Action action)
        {
            var button = ActionIconButton.Create(CommandGlyphs.Create(glyph), L.Get(label), action);
            button.Width = button.Height = AppWindowChrome.CaptionButtonSize;
            button.Margin = AppWindowChrome.CaptionActionMargin;
            button.Padding = new Wpf.Thickness(0);
            button.SetResourceReference(Controls.Control.BackgroundProperty, "CanvasButton");
            Controls.ToolTipService.SetShowOnDisabled(button, true);
            layerActions.Children.Add(button);
            return button;
        }

        void AddItem(string label, Func<bool> enabled, Action run, string? shortcut = null)
        {
            var item = new Controls.MenuItem { Header = L.Get(label) };
            menu.Items.Add(item);
            menu.Opened += (_, _) =>
            {
                item.IsEnabled = enabled();
                if (shortcut is not null) item.InputGestureText = EditorCommandCatalog.Hint(shortcut);
            };
            item.Click += (_, _) =>
            {
                CompletePendingEdit();
                if (getSession().Selection.Count > 0 && enabled()) run();
            };
        }

        void AddFlag(string label, LayerOperation operation, bool visibility, bool value) =>
            AddItem(label, () => canMutate() && getSession().AnalyzeLayerOperation(operation).CanExecute,
                () => ApplySelectionFlag(visibility, value));

        void AddCommand(string label, string id)
        {
            var command = EditorCommandCatalog.All.Single(command => command.Id == id);
            AddItem(label, () => CanRunHeaderCommand?.Invoke(command) == true,
                () => HeaderCommandRequested?.Invoke(command), id);
        }
    }

    private void RefreshLayerActions(EditorSession session)
    {
        var actions = session.Selection.Count > 0 ? layerActions : null;
        if (!ReferenceEquals(Resources["CanvasWindowActions"], actions)) AppWindowChrome.SetHeaderActions(this, actions);
        if (actions is null) { layerActionsContext = null; return; }

        var context = (Session: session, Revision: session.PreviewRevision, Scope: session.EditScopeId,
            Editable: canMutate() && !session.IsReadOnly && !session.IsTransactionActive);
        if (layerActionsContext == context && layerActionsSelection.SetEquals(session.Selection)) return;
        layerActionsContext = context;
        layerActionsSelection.Clear();
        layerActionsSelection.UnionWith(session.Selection);

        var graph = SceneGraph.Read(session.Document);
        var selected = graph.NormalizeSelection(session.Selection).ToArray();
        Update(visibilityAction, visibility: true, LayersWindow.Eye, LayersWindow.EyeOff, MixedEye,
            "Layers.ShowSelected", "Layers.HideSelected");
        Update(lockingAction, visibility: false, LayersWindow.Lock, LayersWindow.Unlock, MixedLock,
            "Layers.LockSelected", "Layers.UnlockSelected");

        void Update(Controls.Button button, bool visibility, string onGlyph, string offGlyph, string mixedGlyph, string onLabel, string offLabel)
        {
            var flags = selected.Select(id => LocalLayerFlag(graph, id, visibility)).ToArray();
            bool mixed = flags.Contains(true) && flags.Contains(false);
            bool value = visibility ? !flags.All(flag => flag) : flags.All(flag => !flag);
            string glyph = mixed ? mixedGlyph : flags.All(flag => flag) ? onGlyph : offGlyph;
            if (!Equals(button.Tag, glyph))
            {
                button.Tag = glyph;
                button.Content = CommandGlyphs.Create(glyph);
            }
            string label = L.Get(value ? onLabel : offLabel);
            var analysis = session.AnalyzeLayerOperation(FlagOperation(visibility, value));
            var inherited = selected.SelectMany(id => graph.AncestorIds(id)).Select(graph.FindGroup).FirstOrDefault(group =>
                group is not null && (group.Locked || (visibility && !group.Visible)));
            button.IsEnabled = context.Editable && analysis.CanExecute;
            Automation.AutomationProperties.SetName(button, label);
            string state = mixed ? L.Get("Feedback4.Inspector.Mixed") : "";
            Automation.AutomationProperties.SetItemStatus(button, state);
            string? reason = inherited is null ? null : L.Format(inherited.Locked ? "Inspector.SelectionAncestorLocked" : "LayerExperience.HiddenAncestor", inherited.Name);
            button.ToolTip = string.Join("\n", new[] { state, label, reason ?? (analysis.BlockReason is { } block ? L.Get(block) : "") }
                .Where(text => text.Length > 0));
        }
    }

    private void ToggleSelectionFlag(bool visibility)
    {
        CompletePendingEdit();
        var session = getSession();
        var graph = SceneGraph.Read(session.Document);
        var flags = graph.NormalizeSelection(session.Selection).Select(id => LocalLayerFlag(graph, id, visibility));
        ApplySelectionFlag(visibility, visibility ? !flags.All(flag => flag) : flags.All(flag => !flag));
    }

    private void ApplySelectionFlag(bool visibility, bool value)
    {
        var session = getSession();
        if (!canMutate() || !session.AnalyzeLayerOperation(FlagOperation(visibility, value)).CanExecute) return;
        var result = session.SetNodesFlagDetailed(session.Selection, visibility, value);
        SetStatus(L.Format("LayerExperience.FlagResult", result.Changed, result.Unchanged, result.Skipped), false);
    }

    private static LayerOperation FlagOperation(bool visibility, bool value) => (visibility, value) switch
    {
        (true, true) => LayerOperation.Show,
        (true, false) => LayerOperation.Hide,
        (false, true) => LayerOperation.Lock,
        _ => LayerOperation.Unlock
    };

    private static bool LocalLayerFlag(SceneGraph graph, Guid id, bool visibility)
    {
        var group = graph.FindGroup(id);
        var instance = graph.FindInstance(id);
        var element = graph.FindElement(id);
        return visibility ? group?.Visible ?? instance?.Visible ?? (element?.Visible == true) :
            group?.Locked ?? instance?.Locked ?? (element?.Locked == true);
    }
}
