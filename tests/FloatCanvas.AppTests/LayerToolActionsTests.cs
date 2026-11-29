using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using FloatCanvas.App;
using FloatCanvas.Core;
using L = FloatCanvas.Localization.AppText;

internal static class LayerToolActionsTests
{
    internal static void Run(DesktopSession desktop, EditorController editor, ToolPresetGallery gallery,
        ToolStateStore state, Action<string, bool> check)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        object? Invoke(string method, params object[] args) => typeof(DesktopSession).GetMethod(method, flags)!.Invoke(desktop, args);
        T Field<T>(string name) => (T)typeof(DesktopSession).GetField(name, flags)!.GetValue(desktop)!;
        void Activate(EditorTool tool) { Invoke("ActivateTool", tool); gallery.PrepareForShow(); }

        var library = Field<ToolPresetLibrary>("_toolPresets");
        Activate(EditorTool.Rectangle);
        gallery.SaveNamed("Original");
        string original = gallery.SelectedId, baseline = library.Apply(original).Fingerprint();
        Activate(EditorTool.Select);
        var active = editor.Parameters.Fingerprint();
        var source = new CanvasElement { Name = "Review frame", Kind = ElementKind.RoundedRectangle,
            Width = 180, Height = 60, CornerRadius = 18, ConstrainAspect = true,
            Style = new() { StrokeWidth = 7, StrokePattern = StrokePattern.Dotted, Opacity = .4 } };
        editor.Session.Add(source);
        editor.Session.SetSelection([source.Id]);

        // Build the same three menus as the application, keeping both tool windows hidden.
        typeof(DesktopSession).GetField("_layersWanted", flags)!.SetValue(desktop, true);
        Invoke("ToggleLayers");
        typeof(DesktopSession).GetField("_inspectorWanted", flags)!.SetValue(desktop, true);
        Invoke("ToggleInspector");
        var layers = Field<LayersWindow>("_layers");
        layers.PrepareForShow();
        var inspector = Field<InspectorWindow>("_inspector");
        var actions = (StackPanel)typeof(InspectorWindow).GetField("layerActions", flags)!.GetValue(inspector)!;
        var more = (OverlayContextMenu)actions.Children.OfType<Button>().Last().ContextMenu;
        var row = layers.CreateContextMenu(source.Id);
        var canvas = (OverlayContextMenu)Invoke("CreateCanvasContextMenu")!;
        string tool = ToolDisplayName.Get(EditorTool.Rectangle);
        var apply = L.Format("LayerTool.Apply", tool);
        var create = L.Format("LayerTool.Create", tool);
        foreach (var menu in new[] { canvas, row, more })
        {
            menu.PrepareForOpen();
            menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent, menu));
            check("single-layer menu offers both transfer commands", Item(menu, apply).IsEnabled && Item(menu, create).IsEnabled);
            menu.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent, menu));
        }
        Click(row, apply);
        var copied = state.Tools[EditorTool.Rectangle];
        check("row apply preserves active tool, layer selection and saved definition", editor.Parameters.Fingerprint() == active &&
            editor.Session.Selection.SetEquals([source.Id]) && state.Selections[EditorTool.Rectangle] == original &&
            library.Apply(original).Fingerprint() == baseline && copied is { CornerRadius: 18, DefaultWidth: 180, DefaultHeight: 60 } &&
            copied.Style.StrokePattern == StrokePattern.Dotted && copied.Style.Opacity == 1);
        Activate(EditorTool.Rectangle);
        check("revisiting copied tool shows its actual modified tile", gallery.UserTiles.Children.OfType<SelectionTileButton>()
            .Single(b => Equals(b.Tag, original)).IsModified);
        Activate(EditorTool.Select);
        _ = new WindowInteropHelper(inspector).EnsureHandle();
        string? initial = null;
        void Answer(bool accept)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            timer.Tick += (_, _) =>
            {
                var dialog = Application.Current.Windows.Cast<Window>().FirstOrDefault(w => w.IsVisible &&
                    w.Title.EndsWith(L.Format("LayerTool.Prompt", tool), StringComparison.Ordinal));
                if (dialog is null) return;
                timer.Stop();
                initial = ((Panel)dialog.Content).Children.OfType<TextBox>().Single().Text;
                SessionWindowCoordinator.SetModalResult(dialog, accept);
            };
            timer.Start();
            try { Click(more, create); }
            finally { timer.Stop(); }
        }
        Answer(false);
        check("cancel keeps working state, selected recipe and library intact", initial == source.Name && library.User.Count == 1 &&
            state.Selections[EditorTool.Rectangle] == original && state.Tools[EditorTool.Rectangle].Fingerprint() == copied.Fingerprint());
        Answer(true);
        string savedId = state.Selections[EditorTool.Rectangle];
        check("confirm saves the displayed layer name and selects its new recipe without switching", savedId != original &&
            library.User.Single(p => p.Id == savedId).Name == source.Name && editor.Parameters.Fingerprint() == active &&
            editor.Session.Selection.SetEquals([source.Id]));
        Activate(EditorTool.Rectangle);
        check("new preset is selected without a modified badge", gallery.SelectedId == savedId &&
            !gallery.UserTiles.Children.OfType<SelectionTileButton>().Single(b => Equals(b.Tag, savedId)).IsModified);
        editor.Session.Execute("Change radius", doc => SceneGraph.Read(doc).FindElement(source.Id)!.CornerRadius = 5);
        Click(canvas, apply);
        check("canvas apply updates the already active tool without overwriting its selected preset", editor.Tool == EditorTool.Rectangle &&
            editor.CornerRadius == 5 && library.Apply(savedId).CornerRadius == 18 && state.Selections[EditorTool.Rectangle] == savedId);
        var legacy = editor.Parameters;
        legacy.Tool = EditorTool.RoundedRectangle;
        editor.ApplyParameters(legacy);
        Answer(true);
        var legacyId = state.Selections[EditorTool.Rectangle];
        Activate(EditorTool.Select);
        Activate(EditorTool.Rectangle);
        check("new preset from an active legacy subtool stays clean after switching away and back",
            gallery.SelectedId == legacyId && !gallery.UserTiles.Children.OfType<SelectionTileButton>().Single(b => Equals(b.Tag, legacyId)).IsModified);
        var arrow = new CanvasElement { Kind = ElementKind.DoubleArrow, Style = new() { ArrowHeadStyle = ArrowHeadStyle.Diamond, LineArcBulge = .2 } };
        var line = LayerToolParameters.Extract(arrow, ToolPresetLibrary.OfficialDefault(EditorTool.Line));
        check("old double-arrow layers carry both implicit heads into the line tool", line.Style.StartArrowHead == ArrowHeadStyle.Diamond &&
            line.Style.EndArrowHead == ArrowHeadStyle.Diamond && line.Style.LineArcBulge == .2);
        var keyboard = new CanvasElement { Kind = ElementKind.Presentation, Presentation = new() { KeyHoldMilliseconds = 1550, HideWhileTyping = true } };
        var keys = LayerToolParameters.Extract(keyboard, ToolPresetLibrary.OfficialDefault(EditorTool.Presentation));
        check("keyboard parameters are a detached snapshot", keys.Presentation is { KeyHoldMilliseconds: 1550, HideWhileTyping: true } &&
            !ReferenceEquals(keyboard.Presentation, keys.Presentation));
        var marker = new CanvasElement { Kind = ElementKind.Number, Width = 64, Height = 64, Number = 7, NumberFormat = NumberFormat.Custom };
        var numbering = new ToolParameters { Tool = EditorTool.Number, NumberStart = 10, NumberStep = 3, Numbering = new() { Items = ["A", "B"] } };
        var number = LayerToolParameters.Extract(marker, numbering);
        check("marker extraction keeps table, start and step and takes the displayed format and size", number.NumberStart == 10 &&
            number.NumberStep == 3 && number.Numbering!.Items == numbering.Numbering!.Items && number.Numbering.Format == NumberFormat.Custom && number.Style.FontSize == 64);
        editor.Session.Add(marker);
        editor.Session.SetSelection([source.Id, marker.Id]);
        more.PrepareForOpen();
        more.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent, more));
        check("multi-selection disables both commands", !Item(more, L.Get("LayerTool.ApplyGeneric")).IsEnabled &&
            !Item(more, L.Get("LayerTool.CreateGeneric")).IsEnabled);
        more.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent, more));
    }

    private static MenuItem Item(ContextMenu menu, string header) =>
        menu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, header));

    private static void Click(OverlayContextMenu menu, string header)
    {
        menu.PrepareForOpen();
        menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent, menu));
        var item = Item(menu, header);
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));
        menu.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent, menu));
    }
}
