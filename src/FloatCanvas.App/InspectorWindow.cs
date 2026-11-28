using System.Globalization;
using System.Text.Json;
using FloatCanvas.Core;
using L = FloatCanvas.Localization.AppText;
using FloatCanvas.Rendering;
using Wpf = System.Windows;
using Controls = System.Windows.Controls;
using Input = System.Windows.Input;
using Media = System.Windows.Media;
using Automation = System.Windows.Automation;

namespace FloatCanvas.App;

/// <summary>Live property edits for the current selection; layers live in their own window.</summary>
internal sealed partial class InspectorWindow : Wpf.Window
{
    private readonly Func<EditorSession> getSession;
    private readonly Func<bool> canMutate;
    private readonly Func<bool> hasSharedCardContext;
    private readonly Func<NumberSequenceSettings> numberSequence;
    private readonly NumberFormatPicker numberFormatPicker = new();
    private readonly PropertyChangeRegion numberSequenceRegion;
    private readonly Controls.TextBlock numberLabelReadout = new() { VerticalAlignment = Wpf.VerticalAlignment.Center, TextTrimming = Wpf.TextTrimming.CharacterEllipsis };
    private readonly Controls.Border numberLabelOverlay = new() { Margin = new(2), Padding = new(4, 0, 4, 0),
        IsHitTestVisible = false, Visibility = Wpf.Visibility.Collapsed };
    private Dictionary<Guid, (int Number, string Text)>? numberEditOrigins;
    private readonly Dictionary<string, Controls.TextBox> fields = [];
    private readonly Dictionary<string, NumericValueField> numericFields = [];
    private readonly Dictionary<string, ColorField> colorFields = [];
    private Dictionary<Guid, uint>? opacityDragColors;
    private readonly HashSet<OverlayContextMenu> contextMenus = [];
    private readonly Dictionary<string, Wpf.FrameworkElement> fieldContainers = [];
    private readonly HashSet<string> dirtyFields = [];
    private readonly Controls.StackPanel propertyPanel = new();
    private readonly NodeTransformPanel nodeTransforms;
    private readonly Controls.TextBlock insideCardHint = new() { TextWrapping = Wpf.TextWrapping.Wrap, FontSize = 11, Visibility = Wpf.Visibility.Collapsed };
    private readonly Controls.TextBlock selectionLabel = new() { TextWrapping = Wpf.TextWrapping.Wrap, FontWeight = Wpf.FontWeights.SemiBold };
    private readonly Controls.TextBlock status = new() { TextWrapping = Wpf.TextWrapping.Wrap, MinHeight = 28, FontSize = 11 };
    private readonly Controls.Border textSection;
    private readonly Controls.Border geometrySection;
    private readonly List<(Controls.Grid Row, string First, string Second)> pairedFieldRows = [];
    private readonly Controls.StackPanel linkedColorsGroup = new();
    private readonly PropertyChangeRegion linkedColorsRegion;
    private readonly PropertyChangeRegion highlighterAngleRegion;
    private readonly AspectRatioButton keepAspect = new();
    private readonly SegmentedChoice linkColors = SegmentedChoicePreviews.ColorStyle();
    private readonly SegmentedChoice appearanceStyle = new();
    private readonly SegmentedChoice highlighterTip = new();
    private readonly SegmentedChoice linePathMode = new();
    private ElementKind? colorStyleContext;
    private Controls.ComboBoxItem? customSymbolItem;
    private SymbolShape? customSymbolPreview;
    private readonly Controls.ComboBox fontPicker = ToolOptionPreviews.FontPicker();
    private readonly EmojiField emojiField = new();
    private readonly EmojiFontPicker emojiFontPicker = new();
    private readonly SegmentedChoice alignment = new(), arrowStyle = new(), startArrow = new(), endArrow = new(), strokePattern = new(), placement = new();
    private readonly Controls.CheckBox preservePlacementAppearance = new();
    private readonly Controls.ComboBox effectChoice = new OverlayComboBox { DisplayMemberPath = nameof(EffectOption.Label), SelectedValuePath = nameof(EffectOption.Index) },
        symbolChoice = new OverlayComboBox { SelectedValuePath = nameof(Controls.ComboBoxItem.Tag) };
    private sealed record EffectOption(int Index, string Label);
    private int effectIndex = -1;
    private int[] compatibleEffects = [];
    private string effectOptionsSignature = "";
    private readonly List<NumericScrubber> scrubbers = [];
    private EditorSession? formSession;
    private EditorSession? observedSession;
    private int preparingForShow;
    private bool pendingSelectionReload;
    private Guid[] formSelection = [];
    private EditorSession? editSession;
    private long editTransaction;
    private bool applying;
    private readonly System.Windows.Threading.DispatcherTimer editTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private string? formFingerprint;
    private bool? formProjectionEnabled;
    private bool refreshing = true;
    private bool invalidDraft; // Field validation can fail before an edit transaction exists.
    private EditorSession? scrubSession;
    private SceneRenderer? textMeasurements;
    private CanvasElement[] scrubSources = [];
    private double scrubStartValue;
    private long scrubTransaction;
    private Wpf.FrameworkElement? scrubCaption;
    private bool scrubUnsafe;
    private readonly Controls.Button pin;
    internal bool IsPinned { get; private set; }

    public event Action? Dismissed;
    public event Action<int>? CommandKey;
    public event Action<ColorField>? EyedropperRequested;
    internal event Action<Guid>? PrefabEditRequested;

    public InspectorWindow(Func<EditorSession> getSession, Func<bool>? canMutate = null, ColorLibrary? colorLibrary = null,
        Func<bool>? hasSharedCardContext = null, Func<NumberSequenceSettings>? numberSequence = null,
        Action<OverlayContextMenu, Wpf.Window, Guid?>? addLayerToolActions = null)
    {
        this.getSession = getSession;
        this.canMutate = canMutate ?? (() => true);
        this.hasSharedCardContext = hasSharedCardContext ?? (() => false);
        this.numberSequence = numberSequence ?? (() => NumberSequenceSettings.Default);
        Title = L.Get("Inspector.Heading");
        Width = PropertyPanelLayout.WindowWidth; Height = 700; MinWidth = 300; MinHeight = 420;
        FontSize = 14; FontFamily = new Media.FontFamily("Microsoft YaHei UI");
        Topmost = true; ShowInTaskbar = true;
        SetResourceReference(BackgroundProperty, Wpf.SystemColors.WindowBrushKey);
        SetResourceReference(ForegroundProperty, Wpf.SystemColors.WindowTextBrushKey);

        var layout = new Controls.Grid();
        layout.RowDefinitions.Add(new() { Height = new Wpf.GridLength(1, Wpf.GridUnitType.Star) });
        layout.RowDefinitions.Add(new() { Height = Wpf.GridLength.Auto });
        Content = layout;
        var body = new Controls.StackPanel();
        var scroll = PropertyChangeRegion.ReserveHighlightSpace(new Controls.ScrollViewer { Margin = WindowLayout.ContentMargin(4, 8), Content = body, VerticalScrollBarVisibility = Controls.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = Controls.ScrollBarVisibility.Disabled });
        layout.Children.Add(scroll);
        selectionLabel.FontSize = 12;
        selectionLabel.Margin = new(0, 2, 0, 8);
        body.Children.Add(selectionLabel);
        nodeTransforms = new(getSession, this.canMutate, CompletePendingEdit); nodeTransforms.EditPrefabRequested += id => PrefabEditRequested?.Invoke(id); body.Children.Add(nodeTransforms);
        body.Children.Add(propertyPanel);
        geometrySection = SectionHeading("Inspector.GeometrySection", L.Get("Inspector.GeometryHint"));
        propertyPanel.Children.Add(geometrySection);
        propertyPanel.Children.Add(FieldPair("X", "X", "Y", "Y"));
        propertyPanel.Children.Add(FieldPair("W", L.Get("Inspector.Width"), "H", L.Get("Inspector.Height")));
        propertyPanel.Children.Add(FieldPair("Angle", L.Get("Inspector.Angle"), null, null));
        var flipRow = NodeTransformPanel.CreateFlipRow(getSession, this.canMutate, CompletePendingEdit, message => SetStatus(message, true));
        fieldContainers.Add("Flip", flipRow); propertyPanel.Children.Add(flipRow);
        fieldContainers.Add("ConstrainAspect",keepAspect);
        keepAspect.Click += (_,_) => ChangeField("ConstrainAspect");
        var geometryRows = propertyPanel.Children.Cast<Wpf.UIElement>().ToArray();
        propertyPanel.Children.Add(SectionHeading("Inspector.AppearanceSection"));
        AddPicker("LinePathMode", L.Get("Color.Style"), linePathMode, [L.Get("Line.Straight"), L.Get("Line.Arc")]);
        InitializeWindowSourceFitControl();
        AddPicker("HighlighterTip", L.Get("Color.Style"), highlighterTip,
            [L.Get("Highlighter.TipRound"), L.Get("Highlighter.TipFlat")]);
        highlighterAngleRegion = new(new Controls.StackPanel
        {
            Children = { FieldPair("HighlighterTipAngle", L.Get("Highlighter.TipAngle"), null, null) }
        });
        propertyPanel.Children.Add(highlighterAngleRegion);
        propertyPanel.Children.Add(FieldPair("HighlighterInkContrast", L.Get("Highlighter.InkContrast"), null, null));
        propertyPanel.Children.Add(FieldPair("StrokeWidth", L.Get("Inspector.StrokeWidth"), null, null));
        propertyPanel.Children.Add(FieldPair("CornerRadius", L.Get("Inspector.CornerRadius"), null, null));
        foreach (var kind in SymbolGeometry.BuiltIns) symbolChoice.Items.Add(SymbolIcon.Option(kind));
        Automation.AutomationProperties.SetName(symbolChoice, L.Get("ToolOptions.Symbols"));
        symbolChoice.SelectionChanged += (_, _) => { if (!refreshing && symbolChoice.SelectedValue is SymbolKind) ChangeField("Symbol"); };
        var symbolRow = PropertyPanelLayout.Row(new PropertyLabel(L.Get("ToolOptions.Symbols")), symbolChoice);
        fieldContainers.Add("Symbol", symbolRow); propertyPanel.Children.Add(symbolRow);
        foreach (var (label, value) in new[] { (L.Get("Inspector.ArrowFilledTriangle"), ArrowHeadStyle.FilledTriangle), (L.Get("Inspector.ArrowOpen"), ArrowHeadStyle.Open), (L.Get("Inspector.ArrowDiamond"), ArrowHeadStyle.Diamond), (L.Get("Inspector.ArrowNone"), ArrowHeadStyle.None) })
            SegmentedChoicePreviews.Add(arrowStyle, label, value);
        Automation.AutomationProperties.SetName(arrowStyle, L.Get("Inspector.ArrowStyle"));
        arrowStyle.SelectionChanged += (_, _) =>
        {
            if (refreshing) return;
            ChangeField("ArrowHeadStyle");
        };
        var arrowRow = PropertyPanelLayout.Row(new PropertyLabel(L.Get("Inspector.ArrowStyle")), arrowStyle);
        fieldContainers.Add("ArrowHeadStyle", arrowRow); propertyPanel.Children.Add(arrowRow);
        AddPicker("StartArrowHead", L.Get("Inspector.StartArrow"), startArrow,
            [L.Get("Inspector.ArrowFilledTriangle"), L.Get("Inspector.ArrowOpen"), L.Get("Inspector.ArrowDiamond"), L.Get("Inspector.ArrowNone")]);
        AddPicker("EndArrowHead", L.Get("Inspector.EndArrow"), endArrow,
            [L.Get("Inspector.ArrowFilledTriangle"), L.Get("Inspector.ArrowOpen"), L.Get("Inspector.ArrowDiamond"), L.Get("Inspector.ArrowNone")]);
        AddPicker("StrokePattern", L.Get("Inspector.StrokePattern"), strokePattern,
            [L.Get("Inspector.PatternSolid"), L.Get("Inspector.PatternDashed"), L.Get("Inspector.PatternDotted"), L.Get("Inspector.PatternDashDot")]);
        propertyPanel.Children.Add(FieldPair("ArrowHeadSize", L.Get("Inspector.ArrowHeadSize"), null, null));
        var arrowHint = new Controls.TextBlock { Text = L.Get("Inspector.ArrowHeadSizeHint"), FontSize = 11, Opacity = .65 };
        fieldContainers.Add("ArrowHint", arrowHint); propertyPanel.Children.Add(arrowHint);
        var colors = new Controls.StackPanel();
        var strokeColor = CreateColorField("Stroke", L.Get("Inspector.Stroke"), ColorRole.Foreground, colorLibrary);
        strokeColor.Margin = new(0, 4, 0, 4);
        colors.Children.Add(strokeColor);
        var fillColor = CreateColorField("Fill", L.Get("Inspector.Fill"), ColorRole.Background, colorLibrary);
        colors.Children.Add(fillColor);
        foreach (string key in new[] { "StrokeWidth", "StrokePattern" })
        {
            var row = fieldContainers[key];
            propertyPanel.Children.Remove(row);
            colors.Children.Add(row);
        }
        var linkRow = PropertyPanelLayout.Row(new PropertyLabel(L.Get("Color.Style")), linkColors);
        Automation.AutomationProperties.SetName(linkColors, L.Get("Color.Style"));
        fieldContainers.Add("LinkColors", linkRow);
        SegmentedChoicePreviews.AddVariants(appearanceStyle, ElementKind.Number);
        SegmentedChoicePreviews.UpdateColorStyle(appearanceStyle, EditorTool.Number);
        var appearanceStyleRow = PropertyPanelLayout.Row(new PropertyLabel(L.Get("Color.Style")), appearanceStyle);
        Automation.AutomationProperties.SetName(appearanceStyle, L.Get("Color.Style"));
        fieldContainers.Add("StyleVariant", appearanceStyleRow);
        linkedColorsRegion = new(colors);
        appearanceStyle.SelectionChanged += (_, _) => { if (!refreshing && appearanceStyle.SelectedValue is string) ChangeField("StyleVariant"); };
        linkedColorsGroup.Children.Add(linkRow); linkedColorsGroup.Children.Add(appearanceStyleRow); linkedColorsGroup.Children.Add(linkedColorsRegion);
        propertyPanel.Children.Insert(propertyPanel.Children.IndexOf(fieldContainers["CornerRadius"]), linkedColorsGroup);
        linkColors.SelectionChanged += (_, _) => { if (!refreshing && linkColors.SelectedValue is string) ChangeField("LinkColors"); };
        propertyPanel.Children.Add(FieldPair("Opacity", L.Get("Inspector.Opacity"), null, null));
        var effectsSection = SectionHeading("Inspector.EffectsSection");
        fieldContainers.Add("EffectsSection", effectsSection); propertyPanel.Children.Add(effectsSection);
        var effectRow = PropertyPanelLayout.Row(new PropertyLabel(L.Get("Inspector.Effect")), effectChoice);
        fieldContainers.Add("EffectSelection", effectRow); propertyPanel.Children.Add(effectRow);
        Automation.AutomationProperties.SetName(effectChoice, L.Get("Inspector.Effect"));
        effectChoice.SelectionChanged += (_, _) =>
        {
            if (refreshing || effectChoice.SelectedValue is not int requested) return;
            CompleteEdit(); effectIndex = requested; LoadSelection(true);
        };
        propertyPanel.Children.Add(FieldPair("EffectStrength", L.Get("ToolOptions.EffectStrength"), null, null));
        textSection = SectionHeading("Inspector.TextSection",first:true);
        propertyPanel.Children.Add(textSection);
        var emojiFontRow = PropertyPanelLayout.Row(new PropertyLabel(L.Get("Emoji.Style")),emojiFontPicker);
        fieldContainers.Add("EmojiFont",emojiFontRow);propertyPanel.Children.Add(emojiFontRow);
        Automation.AutomationProperties.SetName(emojiFontPicker,L.Get("Emoji.Style"));
        emojiFontPicker.SelectionChanged += (_,_) =>
        {
            if(refreshing)return;
            emojiField.SetFontId(emojiFontPicker.Value);
            ChangeField("EmojiFont");
        };
        var emojiRow = PropertyPanelLayout.Row(new PropertyLabel(L.Get("Tool.Emoji")),emojiField);
        fieldContainers.Add("Emoji",emojiRow);propertyPanel.Children.Add(emojiRow);
        emojiField.Closed += QueueFocusCheck;
        emojiField.Committed += _ =>
        {
            var session=getSession();
            if(refreshing || !ReferenceEquals(formSession,session) || !session.Selection.SetEquals(formSelection)) return;
            ChangeField("Emoji");
            CompleteEdit();
        };
        propertyPanel.Children.Add(FieldPair("FontSize", L.Get("Inspector.FontSize"), null, null));
        propertyPanel.Children.Add(FieldPair("Number", L.Get("Editor.ElementKind.Number"), null, null));
        var formatRow = PropertyPanelLayout.Row(new PropertyLabel(L.Get("Numbering.Format")), numberFormatPicker);
        var manualLabel = Field("NumberLabel", L.Get("Numbering.CustomText"));
        manualLabel.MaxLength = NumberSequence.MaximumLabelLength;
        numberLabelOverlay.SetResourceReference(Controls.Border.BackgroundProperty, "CanvasInput");
        numberLabelOverlay.Child = numberLabelReadout;
        var labelRow = PropertyPanelLayout.Row(new PropertyLabel(L.Get("Numbering.CustomText")),
            new Controls.Grid { Children = { manualLabel, numberLabelOverlay } });
        formatRow.Margin = labelRow.Margin = PropertyPanelLayout.RowMargin; manualLabel.Margin = new(0);
        fieldContainers.Add("NumberFormat", formatRow); fieldContainers.Add("NumberLabel", labelRow);
        numberSequenceRegion = new(new Controls.StackPanel { Children = { formatRow, labelRow } });
        propertyPanel.Children.Add(numberSequenceRegion);
        numberFormatPicker.SelectionChanged += (_, _) =>
        {
            if (!refreshing && numberFormatPicker.SelectedValue is NumberFormat)
                ChangeField("NumberFormat");
        };
        numberFormatPicker.DropDownClosed += (_, _) => QueueFocusCheck();
        var fontRow = PropertyPanelLayout.Row(new PropertyLabel(L.Get("Inspector.FontFamily")), fontPicker);
        var fontValue = Field("FontFamily", L.Get("Inspector.FontFamilyName"));
        ((FontPickerControl)fontPicker).FontCommitted += name => { if (!refreshing) fontValue.Text = name; };
        fontValue.TextChanged += (_, _) => { if (!string.IsNullOrWhiteSpace(fontValue.Text)) ToolOptionPreviews.SelectFont(fontPicker, fontValue.Text); };
        Automation.AutomationProperties.SetName(fontPicker, L.Get("Inspector.FontFamily"));
        fieldContainers.Add("FontFamily", fontRow); propertyPanel.Children.Add(fontRow);
        foreach (var value in Enum.GetValues<FloatCanvas.Core.TextAlignment>())
            SegmentedChoicePreviews.Add(alignment, L.Get(value switch { FloatCanvas.Core.TextAlignment.Left => "Inspector.AlignLeft", FloatCanvas.Core.TextAlignment.Center => "Inspector.AlignCenter", _ => "Inspector.AlignRight" }), value);
        Automation.AutomationProperties.SetName(alignment, L.Get("Inspector.TextAlignment"));
        alignment.SelectionChanged += (_, _) =>
        {
            if (refreshing) return;
            ChangeField("TextAlignment");
        };
        var alignmentRow = PropertyPanelLayout.Row(new PropertyLabel(L.Get("Inspector.TextAlignment")), alignment);
        propertyPanel.Children.Add(alignmentRow);
        fieldContainers.Add("TextAlignment", alignmentRow);
        propertyPanel.Children.Add(LabeledField("Text", L.Get("Inspector.TextContent")));
        var text = fields["Text"];
        text.AcceptsReturn = true; text.TextWrapping = Wpf.TextWrapping.Wrap;
        text.Height = 76; text.VerticalScrollBarVisibility = Controls.ScrollBarVisibility.Auto;
        text.VerticalContentAlignment=Wpf.VerticalAlignment.Top; text.HorizontalContentAlignment=Wpf.HorizontalAlignment.Left;
        var textRows=propertyPanel.Children.Cast<Wpf.UIElement>().SkipWhile(row=>!ReferenceEquals(row,textSection)).ToArray();
        foreach(var row in geometryRows.Concat(textRows))propertyPanel.Children.Remove(row);
        foreach(var row in geometryRows)propertyPanel.Children.Add(row);
        propertyPanel.Children.Insert(0,textSection);
        propertyPanel.Children.Insert(1,fieldContainers["Text"]);
        int textIndex=2;
        foreach(var row in textRows.Where(row=>!ReferenceEquals(row,textSection)&&!ReferenceEquals(row,fieldContainers["Text"])))
            propertyPanel.Children.Insert(textIndex++,row);
        var placementSection=new Controls.StackPanel();
        placementSection.Children.Add(SectionHeading("Billboard.Placement"));
        placement.Add(L.Get("Billboard.Surface"), false, SegmentedChoicePreviews.Icon("surface"));
        placement.Add(L.Get("Billboard.Name"), true, SegmentedChoicePreviews.Icon("billboard"));
        Automation.AutomationProperties.SetName(placement,L.Get("Billboard.Placement"));
        placement.SelectionChanged+=(_,_)=>{if(!refreshing)ChangeField("Placement");};
        placementSection.Children.Add(PropertyPanelLayout.Row(new PropertyLabel(L.Get("Billboard.Placement")), placement));fieldContainers.Add("Placement",placementSection);
        insideCardHint.Text = L.Get("Billboard.InsideCard"); placementSection.Children.Add(insideCardHint);
        preservePlacementAppearance.IsChecked = true;
        placementSection.Children.Add(PropertyPanelLayout.BooleanRow(L.Get("Billboard.PreserveAppearance"), preservePlacementAppearance));
        propertyPanel.Children.Add(placementSection);
        placementSection.Children.Add(FieldPair("BillboardHeight",L.Get("Billboard.Height"),null,null));
        placementSection.ToolTip=L.Get("Billboard.AnchorHint");
        InitializePresentationControls(body);
        InitializeWindowSourcesControls(body);
        var footer = new Controls.StackPanel();
        var footerBorder = new Controls.Border { Child = footer, BorderThickness = new(0, 1, 0, 0), Padding = WindowLayout.ContentMargin(8, 8) };
        footerBorder.SetResourceReference(Controls.Border.BorderBrushProperty, "CanvasBorder");
        Controls.Grid.SetRow(footerBorder, 1);
        layout.Children.Add(footerBorder);
        status.Margin = new(0, 6, 0, 0);
        footer.Children.Add(status);
        editTimer.Tick += (_, _) => { if (!numericFields.Values.Any(field => field.IsInteracting)) CompleteEdit(); };
        Deactivated += (_, _) => {CancelNumericGestures();CompleteEdit();QueueFocusCheck();};
        propertyPanel.LostKeyboardFocus += (_, _) => { if (!propertyPanel.IsKeyboardFocusWithin) CompleteEdit(); };
        propertyPanel.AddHandler(Controls.ContextMenuService.ContextMenuOpeningEvent,
            new Controls.ContextMenuEventHandler(TrackContextMenu), true);
        Closing += (_, e) => { e.Cancel = true; CancelNumericGestures(); CompleteEdit(); CancelScrub(); CloseColorPickers(); SessionWindowCoordinator.Hide(this); Dismissed?.Invoke(); };
        IsVisibleChanged += (_, _) => { if (IsVisible) PrepareForShow(); else { ObserveSession(null); CancelNumericGestures(); CompleteEdit(); CloseColorPickers();
            if (SessionWindowCoordinator.Find(this)?.IsSuspendingWindows == true && IsPinned) return;
            IsPinned=false;UpdatePin();Dismissed?.Invoke(); } };
        AppInputPolicy.AttachToolbarToggle(this, () => CommandKey?.Invoke(0x09));
        PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Input.Key.System ? e.SystemKey : e.Key;
            var modifiers = Input.Keyboard.Modifiers;
            var source = e.OriginalSource as Wpf.DependencyObject;
            if (e.Handled || (modifiers & Input.ModifierKeys.Windows) != 0 || EditorShortcutPolicy.OwnsMenu(source)) return;
            if (key == Input.Key.Escape) { e.Handled = true; if (!AppInputPolicy.IsRepeat(e) && !FontPickerControl.TryCancelForInput(source) && !AppWindowChrome.TryCloseHelp(this)) HandleEscape(); return; }
            if (key == Input.Key.Enter && modifiers == Input.ModifierKeys.Control) { e.Handled = true; if (!AppInputPolicy.IsRepeat(e)) Apply(); return; }
            bool textInput = OwnsLocalEditingKeys(source);
            int command = Input.KeyInterop.VirtualKeyFromKey(key);
            bool control = (Input.Keyboard.Modifiers & Input.ModifierKeys.Control) != 0;
            if (!EditorShortcutPolicy.ShouldRoute(command, modifiers, source, localInput: textInput)) return;
            e.Handled = true;
            if (!AppInputPolicy.IsRepeat(e) || EditorShortcutPolicy.AllowsRepeat(command, (FloatCanvas.Windows.OverlayModifiers)modifiers)) RouteCommandKey(command, modifiers, textInput);
        };
        AppWindowChrome.Apply(this); Icon = AppIcon.WindowImage;
        pin=ActionIconButton.Create(PanelActionIcon.Pin,L.Get("ToolbarV2.PinOptions"),()=>{IsPinned=!IsPinned;UpdatePin();});
        AppWindowChrome.SetHeaderPin(this,pin);UpdatePin();
        InitializeLayerActions(addLayerToolActions);
        foreach(var color in colorFields.Values)color.PickerClosed+=QueueFocusCheck;
        fontPicker.DropDownClosed+=(_,_)=>QueueFocusCheck();
        Closed += (_, _) => textMeasurements?.Dispose();
        foreach (var (key, row) in fieldContainers) Automation.AutomationProperties.SetAutomationId(row, key);
        refreshing = false;
    }

    internal void Dismiss(WindowDismissReason reason=WindowDismissReason.Close)
    {
        CompletePendingEdit();CancelScrub();IsPinned=false;UpdatePin();
        SessionWindowCoordinator.Hide(this,reason);
    }
    private void UpdatePin()
    {
        if(pin is null)return;
        ActionIconButton.UpdatePin(pin,IsPinned);
    }
    private void QueueFocusCheck()=>Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,()=>
    {
        if(SessionWindowCoordinator.Find(this)?.IsInputMethodSwitchPending==true || SessionWindowCoordinator.HasModalChild(this))return;
        if(!IsVisible||IsPinned||IsActive||IsKeyboardFocusWithin||contextMenus.Any(menu=>menu.IsOpen)||emojiField.IsOpen||emojiFontPicker.IsDropDownOpen||colorFields.Values.Any(color=>color.IsPickerOpen)||
            fontPicker.IsDropDownOpen || numberFormatPicker.IsDropDownOpen)return;
        if(Wpf.Application.Current.Windows.Cast<Wpf.Window>().Any(window=>window.IsActive&&IsChildWindow(window)))return;
        Dismiss(WindowDismissReason.ExternalFocus);
    });
    private void TrackContextMenu(object sender, Controls.ContextMenuEventArgs args)
    {
        for(var source=args.OriginalSource as Wpf.DependencyObject;source is not null;
            source=source is Media.Visual?Media.VisualTreeHelper.GetParent(source)??Wpf.LogicalTreeHelper.GetParent(source):Wpf.LogicalTreeHelper.GetParent(source))
        {
            if(source is not Wpf.FrameworkElement {ContextMenu:OverlayContextMenu menu})continue;
            if(contextMenus.Add(menu))menu.Closed+=(_,_)=>QueueFocusCheck();
            return;
        }
    }
    private bool IsChildWindow(Wpf.Window window)
    {
        for(var owner=window.Owner;owner is not null;owner=owner.Owner)if(ReferenceEquals(owner,this))return true;
        return false;
    }

    /// <summary>Selection notifications replace the form; in-progress valid edits stay visible.</summary>
    public void Refresh()
    {
        if (!IsVisible) return;
        RefreshPresentationRuntime();
        RefreshWindowSourcesUi();
        RefreshSelection();
    }

    internal void PrepareForShow()
    {
        RefreshPresentationRuntime();
        RefreshWindowSourcesUi();
        if (editSession is not null) CompleteEdit();
        preparingForShow++;
        try { RefreshSelection(); }
        finally { preparingForShow--; }
    }

    private void RefreshSelection()
    {
        if (applying || scrubSession is not null) return;
        if (nodeTransforms.IsEditing)
        {
            if (nodeTransforms.HasCurrentContext) return;
            nodeTransforms.CompletePendingEdit();
        }
        var session = getSession();
        if (IsVisible) ObserveSession(session);
        if (!ReferenceEquals(session, formSession) || !session.Selection.SetEquals(formSelection))
        {
            var requestedSelection = session.Selection.ToArray();
            bool canceled = CancelNumericGestures();
            foreach (var color in colorFields.Values) canceled |= color.EndOpacityDrag(commit: false, restore: false);
            if (canceled && !session.Selection.SetEquals(requestedSelection)) session.SetSelection(requestedSelection);
            CompleteEdit();
            LoadSelection(true);
            return;
        }
        if (session.IsTransactionActive) return;
        if (editSession is not null) { editSession = null; editTimer.Stop(); }
        LoadSelection(false);
    }

    private void OnSessionChanged(object? sender, EventArgs e) => Refresh();

    private void ObserveSession(EditorSession? session)
    {
        if (ReferenceEquals(observedSession, session)) return;
        if (observedSession is not null) observedSession.Changed -= OnSessionChanged;
        observedSession = session;
        if (observedSession is not null) observedSession.Changed += OnSessionChanged;
    }

    private void LoadSelection(bool discardDraft)
    {
        if (!IsVisible && preparingForShow == 0) { pendingSelectionReload = true; return; }
        var session = getSession();
        if (IsVisible) ObserveSession(session);
        nodeTransforms.Refresh();
        RefreshLayerActions(session);
        fieldContainers["Flip"].IsEnabled = canMutate() && session.CanFlipSelection;
        var groupIds = session.Document.Groups.Select(group => group.Id).Concat(session.Document.Instances.Select(instance => instance.Id)).ToHashSet();
        if (session.Selection.Any(groupIds.Contains))
        {
            dirtyFields.Clear(); invalidDraft = false; editTimer.Stop(); pendingSelectionReload = false;
            formSession = session; formSelection = session.Selection.ToArray();
            formFingerprint = JsonSerializer.Serialize(new { Groups = session.Document.Groups.Where(group => session.Selection.Contains(group.Id)), Instances = session.Document.Instances.Where(instance => session.Selection.Contains(instance.Id)) });
            propertyPanel.Visibility = Wpf.Visibility.Collapsed;
            presentationSourceSelection = false; RefreshPresentationRuntime();
            selectionLabel.Text = L.Format("GroupTransform.Selection", session.Selection.Count); selectionLabel.Visibility = Wpf.Visibility.Visible;
            AppWindowChrome.SetHeaderDetail(this, L.Format("Feedback4.Inspector.MultipleHeader", session.Selection.Count)); return;
        }
        var selected = session.SelectedElements().ToArray();
        presentationSourceSelection = selected.Any(element => element.Kind == ElementKind.Presentation); RefreshPresentationRuntime();
        var element = selected.FirstOrDefault();
        if (element?.Kind == ElementKind.Number) numberFormatPicker.SetCustomExamples(numberSequence().Items);
        var fingerprint = JsonSerializer.Serialize(selected);
        if (!discardDraft && !pendingSelectionReload && ReferenceEquals(formSession, session) && fingerprint == formFingerprint && formProjectionEnabled==session.Document.Canvas.Projection.Enabled &&
            (!presentationSourceSelection || HasCurrentPresentationSettingsContext) &&
            (!invalidDraft || (IsVisible && propertyPanel.IsKeyboardFocusWithin) || !canMutate())) return;
        refreshing = true;
        try
        {
            if (!ReferenceEquals(formSession, session) || !session.Selection.SetEquals(formSelection))
            {
                ((FontPickerControl)fontPicker).ResetModelContext();
                emojiField.ResetContext();
            }
            bool cueChanges = IsVisible && preparingForShow == 0 && ReferenceEquals(formSession, session) && formSelection.Length > 0;
            formSession = session; formSelection = session.Selection.ToArray();
            pendingSelectionReload = false;
            formFingerprint = fingerprint;
            formProjectionEnabled=session.Document.Canvas.Projection.Enabled;
            dirtyFields.Clear();
            invalidDraft=false;
            propertyPanel.IsEnabled = selected.Length > 0 && selected.All(e => !e.Locked);
            PrepareEffectSelection(selected);
            RefreshNumericRanges(selected);
            SetPropertyVisibility(selected, cueChanges);
            selectionLabel.Text = selected.Length > 1 ? L.Format("Feedback4.Inspector.MultipleSelection", selected.Length) : element is null ? L.Get("Inspector.SelectElement")
                : L.Format("Inspector.ElementSelection", ElementName(element), element.Locked ? L.Get("Inspector.LockedSuffix") : "", !element.Visible ? L.Get("Inspector.HiddenSuffix") : "");
            selectionLabel.Visibility = selected.Length == 1 ? Wpf.Visibility.Collapsed : Wpf.Visibility.Visible;
            AppWindowChrome.SetHeaderDetail(this, selected.Length > 1 ? L.Format("Feedback4.Inspector.MultipleHeader", selected.Length) : selected.Length == 1 ? selectionLabel.Text : "");
            foreach (var (key, color) in colorFields)
                if (IsFieldVisible(key)) { color.Value = (uint)PropertyValue(element!, key)!; color.IsMixed = false; color.PrepareForShow(); }
            if (IsFieldVisible("LinkColors"))
            {
                if (element is not null)
                {
                    var context = element.Kind;
                    if (colorStyleContext != context)
                    { SegmentedChoicePreviews.UpdateColorStyle(linkColors, element.Kind); colorStyleContext = context; }
                }
                linkColors.SelectedValue = selected.Select(ShapeChoice).Distinct().Count() > 1 ? null : element is null ? null : ShapeChoice(element);
            }
            if (element is not null && IsFieldVisible("StyleVariant"))
            {
                SegmentedChoicePreviews.SetStyleFamily(appearanceStyle, element.Kind);
                string first = AppearanceRegistry.Resolve(element).Id;
                appearanceStyle.SelectedValue = selected.All(item => AppearanceRegistry.Resolve(item).Id == first) ? first : null;
            }
            if (element is null) { SetStatus(L.Get("Inspector.SelectHiddenOrLocked"), false); return; }
            var bounds = PropertyBounds(element);
            var size = GeometricSize(element);
            SetField("X", element.IsBillboard?element.BillboardAnchor.X:bounds.Left); SetField("Y", element.IsBillboard?element.BillboardAnchor.Y:bounds.Top); SetField("W", size.X); SetField("H", size.Y);
            SetField("BillboardHeight",element.BillboardHeight);
            if (IsFieldVisible("Placement")) placement.SelectedIndex=selected.Select(e=>e.IsBillboard).Distinct().Count()>1?-1:element.IsBillboard?1:0;
            SetField("Angle", ElementAngle(element)); SetField("StrokeWidth", (double)PropertyValue(element, "StrokeWidth")!);
            if (IsFieldVisible("ArrowHeadStyle")) arrowStyle.SelectedIndex = (int)element.Style.ArrowHeadStyle;
            SetField("ArrowHeadSize", element.Style.ArrowHeadSize);
            if (IsFieldVisible("StartArrowHead")) startArrow.SelectedIndex = (int)ElementGeometry.ArrowStyle(element, reverse: true);
            if (IsFieldVisible("EndArrowHead")) endArrow.SelectedIndex = (int)ElementGeometry.ArrowStyle(element);
            if (IsFieldVisible("StrokePattern")) strokePattern.SelectedIndex = (int)element.Style.StrokePattern;
            if (IsFieldVisible("LinePathMode")) linePathMode.SelectedValue = element.Style.LineArcBulge.HasValue ? LinePathMode.Arc : LinePathMode.Straight;
            if (IsFieldVisible("HighlighterTip")) highlighterTip.SelectedIndex = (int)element.Style.HighlighterTip;
            SetField("HighlighterTipAngle", element.Style.HighlighterTipAngle);
            SetField("HighlighterInkContrast", 100 * element.Style.HighlighterInkContrast);
            if (IsFieldVisible("Symbol"))
            {
                RefreshCustomSymbolChoice(selected);
                symbolChoice.SelectedValue = PropertyValue(element, "Symbol");
            }
            if (IsFieldVisible("WindowSourceFit")) windowSourceFit.SelectedValue = element.WindowSource!.Fit;
            if (IsFieldVisible("EffectSelection")) RefreshEffectChoices(element);
            SetField("CornerRadius", ElementGeometry.CornerRadius(element));
            if (IsFieldVisible("EffectStrength")) SetField("EffectStrength", SelectedEffect(element)!.Amount);
            SetField("Opacity", element.Style.Opacity * 100); SetField("FontSize", element.Style.FontSize);
            if (IsFieldVisible("Text")) { fields["Text"].Text = element.Text; fields["Text"].IsEnabled = true; }
            if (IsFieldVisible("EmojiFont"))
            {
                emojiFontPicker.SetValue(element.Style.EmojiFontId);
                emojiField.SetFontId(element.Style.EmojiFontId);
            }
            if (IsFieldVisible("Emoji")) emojiField.SetModel(selected.All(e=>e.Text==element.Text)?element.Text:null);
            if (IsFieldVisible("Number")) { SetField("Number", element.Number); fields["Number"].IsEnabled = true; }
            if (IsFieldVisible("NumberFormat"))
                numberFormatPicker.SelectedValue = selected.All(e => e.NumberFormat == element.NumberFormat) ? element.NumberFormat : null;
            if (IsFieldVisible("NumberLabel")) SetDisplayedNumberLabel(element.Text);
            if (IsFieldVisible("FontSize")) fields["FontSize"].IsEnabled = true;
            if (IsFieldVisible("FontFamily")) { fields["FontFamily"].Text = element.Style.FontFamily; fields["FontFamily"].IsEnabled = fontPicker.IsEnabled = true; }
            if (IsFieldVisible("TextAlignment")) { alignment.IsEnabled = true; alignment.SelectedIndex = (int)element.Style.TextAlignment; }
            if (IsFieldVisible("ConstrainAspect"))
            {
                keepAspect.IsThreeState=selected.Select(ElementGeometry.PreservesAspect).Distinct().Count()>1;
                keepAspect.IsChecked=keepAspect.IsThreeState?null:ElementGeometry.PreservesAspect(element);
            }

            if (selected.Length > 1)
            {
                foreach (var key in fields.Keys)
                    if (IsFieldVisible(key) && selected.Skip(1).Any(other => !Equals(PropertyValue(element, key), PropertyValue(other, key)))) SetMixedField(key, PropertyValue(element, key));
                if (IsFieldVisible("FontFamily") && selected.Skip(1).Any(other => other.Style.FontFamily != element.Style.FontFamily)) ToolOptionPreviews.ClearFontSelection(fontPicker);
                if (IsFieldVisible("EmojiFont") && selected.Skip(1).Any(other => other.Style.EmojiFontId != element.Style.EmojiFontId)) emojiFontPicker.ClearValue();
                foreach (var (key, picker) in new[] { ("ArrowHeadStyle", arrowStyle), ("StartArrowHead", startArrow), ("EndArrowHead", endArrow), ("StrokePattern", strokePattern), ("LinePathMode", linePathMode), ("HighlighterTip", highlighterTip), ("TextAlignment", alignment), ("WindowSourceFit", windowSourceFit) })
                    if (IsFieldVisible(key) && selected.Skip(1).Any(other => !Equals(PropertyValue(element, key), PropertyValue(other, key)))) picker.SelectedIndex = -1;
                if (IsFieldVisible("Symbol") && selected.Skip(1).Any(other => !Equals(PropertyValue(element, "Symbol"), PropertyValue(other, "Symbol")))) symbolChoice.SelectedIndex = -1;
                foreach (var (key, color) in colorFields)
                    if (IsFieldVisible(key)) { color.IsMixed = selected.Skip(1).Any(other => !Equals(PropertyValue(element, key), PropertyValue(other, key))); color.PrepareForShow(); }
            }
            SetStatus(selected.Any(item => item.Locked) ? L.Format("Audit.LockedSelection", selected.Count(item => item.Locked)) : L.Get("Feedback4.Inspector.LiveHint"), false);
        }
        finally { refreshing = false; }
    }

    private void ChangeField(string key)
    {
        string containerKey = key.StartsWith("Presentation.", StringComparison.Ordinal) ? "PresentationSettings" : key;
        if (refreshing || !fieldContainers.TryGetValue(containerKey, out var container) || container.Visibility != Wpf.Visibility.Visible) return;
        dirtyFields.Clear(); dirtyFields.Add(key);
        ApplyLive();
    }

    internal bool HasInvalidLayerDraft => invalidDraft;
    public void CompletePendingEdit()
    {
        CancelNumericGestures();
        CloseColorPickers();
        CompleteEdit();
    }

    private void CompleteEdit()
    {
        nodeTransforms.CompletePendingEdit();
        editTimer.Stop();
        var session = editSession;
        editSession = null;
        numberEditOrigins = null;
        if (session is not null && session.IsTransactionActive && session.TransactionId == editTransaction)
        {
            applying = true;
            try { session.Commit(); }
            finally { applying = false; }
            nodeTransforms.Refresh();
        }
        else if (!invalidDraft || !canMutate()) return;
        // Preserve the caret and intermediate input when completing an idle typing burst.
        if (!IsVisible || !propertyPanel.IsKeyboardFocusWithin) LoadSelection(true);
    }

    private void Apply()
    {
        ApplyLive();
        if (!invalidDraft) CompleteEdit();
    }

    private void ApplyLive()
    {
        bool validatingDraft=false;
        try
        {
            if (!canMutate()) throw new InvalidOperationException(L.Get("Inspector.BusyDraftRetained"));
            var session = getSession();
            var selected = session.SelectedElements().ToArray();
            if (!ReferenceEquals(session, formSession) || !session.Selection.SetEquals(formSelection) || selected.Length == 0)
                throw new InvalidOperationException(L.Get("Inspector.SelectionChanged"));
            var selectionGraph = new SceneGraph(session.Document);
            if (selected.Any(e => selectionGraph.IsLocked(e.Id))) throw new InvalidOperationException(L.Get("Inspector.ElementLocked"));
            bool ownsTransaction = ReferenceEquals(editSession, session) && session.IsTransactionActive && session.TransactionId == editTransaction;
            if (session.IsTransactionActive && !ownsTransaction) throw new InvalidOperationException(L.Get("Inspector.FinishDrawing"));
            if (dirtyFields.Count == 0) return;
            if (JsonSerializer.Serialize(selected) != formFingerprint) throw new InvalidOperationException(L.Get("Inspector.ElementChanged"));
            var changedKey = dirtyFields.Single();
            // Each marker has its own starting label. A scrub or partially typed
            // number can return to it without losing a manually authored word.
            if (changedKey != "Number") numberEditOrigins = null;
            else if ((!ownsTransaction || numberEditOrigins is null) && selected.Any(e => e.NumberFormat == NumberFormat.Custom))
                numberEditOrigins = selected.Where(e => e.NumberFormat == NumberFormat.Custom).ToDictionary(e => e.Id, e => (e.Number, e.Text));
            validatingDraft=true;
            var changes = selected.Select(source => (Source: source, Edited: EditElement(source))).ToArray();
            if (changedKey is "Number" or "NumberFormat" or "NumberLabel" &&
                changes.All(c => c.Source.Number == c.Edited.Number && c.Source.NumberFormat == c.Edited.NumberFormat && c.Source.Text == c.Edited.Text))
            {
                dirtyFields.Clear(); invalidDraft = false; SetStatus(L.Get("Feedback4.Inspector.LiveHint"), false);
                return;
            }
            var mapping = CanvasMapping.Create(session.Document, session.ActiveRootCanvas);
            var graph = new SceneGraph(session.Document);
            if (changes.Any(change => !mapping.IsElementSafe(graph.ToWorld(change.Edited))))
                throw new InvalidOperationException(L.Get("Perspective.InputOutsidePlane"));
            validatingDraft=false;invalidDraft=false;
            if (!ownsTransaction)
            {
                session.BeginTransaction(L.Get("Inspector.History.EditProperties"));
                editSession = session; editTransaction = session.TransactionId;
            }
            applying = true;
            try
            {
                foreach (var (source, edited) in changes)
                {
                    source.Transform = edited.Transform; source.Style = edited.Style;
                    source.Kind = edited.Kind; source.Symbol = edited.Symbol; source.Effects = edited.Effects;
                    source.Text = edited.Text; source.Number = edited.Number; source.NumberFormat = edited.NumberFormat;
                    source.Width = edited.Width; source.Height = edited.Height; source.CornerRadius = edited.CornerRadius;
                    source.ImageBorderWidth = edited.ImageBorderWidth;
                    source.ConstrainAspect = edited.ConstrainAspect; source.TextFrameFixed = edited.TextFrameFixed; source.TextAutoWidth = edited.TextAutoWidth;
                    source.NumberTextSizeMode = edited.NumberTextSizeMode;
                    source.Presentation = edited.Presentation;
                    source.WindowSource = edited.WindowSource;
                    source.IsBillboard=edited.IsBillboard;source.BillboardAnchor=edited.BillboardAnchor;source.BillboardHeight=edited.BillboardHeight;
                    source.ProjectivePlacement=edited.ProjectivePlacement;
                }
                formFingerprint = JsonSerializer.Serialize(selected);
                dirtyFields.Clear();
                SynchronizeOtherFields(selected, changedKey);
                session.NotifyElementsChanged(changes.Select(change => change.Item1.Id));
            }
            finally { applying = false; }
            editTimer.Stop();
            if (!numericFields.Values.Any(field => field.IsInteracting) && !colorFields.Values.Any(field => field.IsInteracting) && !presentationSettings.IsInteracting) editTimer.Start();
            SetStatus(L.Get("Inspector.PropertiesApplied"), false);
        }
        catch (Exception ex) { invalidDraft=validatingDraft;SetStatus(ex.Message, true); }
    }

    private void SynchronizeOtherFields(CanvasElement[] selected, string changedKey)
    {
        if (!IsVisible && preparingForShow == 0) { pendingSelectionReload = true; return; }
        refreshing = true;
        try
        {
            if(changedKey=="ConstrainAspect")
            {keepAspect.IsThreeState=false;keepAspect.IsChecked=selected.All(ElementGeometry.PreservesAspect);}
            if(changedKey=="Placement")SetPropertyVisibility(selected);
            if(changedKey is "LinkColors" or "StyleVariant" or "HighlighterTip")SetPropertyVisibility(selected);
            if(changedKey=="EmojiFont")emojiField.SetFontId(emojiFontPicker.Value);
            if (changedKey == "NumberFormat") SetPropertyVisibility(selected);
            if (changedKey.StartsWith("Presentation.", StringComparison.Ordinal)) RefreshPresentationSettings(selected);
            if(changedKey=="Symbol")
            {
                SetPropertyVisibility(selected);
                symbolChoice.SelectedValue = PropertyValue(selected[0], "Symbol");
            }
            foreach (var (key, color) in colorFields)
                if (key != changedKey && IsFieldVisible(key))
                {
                    color.Value = (uint)PropertyValue(selected[0], key)!;
                    color.IsMixed = selected.Skip(1).Any(element => !Equals(PropertyValue(element, key), PropertyValue(selected[0], key)));
                    color.PrepareForShow();
                }
            foreach (var (key, box) in fields)
            {
                if (key == changedKey || !IsFieldVisible(key)) continue;
                var value = PropertyValue(selected[0], key);
                if (key == "NumberLabel")
                {
                    SetDisplayedNumberLabel(selected.All(e => e.Text == selected[0].Text) ? selected[0].Text : "");
                    continue;
                }
                if (selected.Skip(1).Any(e => !Equals(PropertyValue(e, key), value))) { SetMixedField(key, value); continue; }
                if (value is double number) numericFields[key].SetModelValue(key == "Opacity" ? number * 100 : number);
                else if (value is int integer) numericFields[key].SetModelValue(integer);
                else box.Text = Convert.ToString(value, CultureInfo.CurrentCulture) ?? "";
            }
        }
        finally { refreshing = false; }
    }

    private static void SetStrokeWidth(CanvasElement element, double width)
    {
        switch (element.Kind)
        {
            case ElementKind.Image: element.ImageBorderWidth = width; break;
            case ElementKind.Emoji: element.Style.EmojiOutlineWidth = width; break;
            case ElementKind.Text: element.Style.TextOutlineWidth = width; break;
            default: element.Style.StrokeWidth = width; break;
        }
    }

    private void ReflowText(CanvasElement source, CanvasElement edited)
    {
        var renderer = textMeasurements ??= new SceneRenderer();
        if (edited.TextFrameFixed) TextFrameLayout.Fit(edited, edited.Style.FontSize, renderer);
        else TextFrameLayout.Reflow(edited, TextFrameLayout.UsesAutoWidth(source, renderer), renderer);
    }

    private CanvasElement EditElement(CanvasElement source)
    {
        var edited = source.Clone();
        foreach (string key in dirtyFields.Where(key => key.StartsWith("Presentation.", StringComparison.Ordinal)))
            presentationSettings.ApplyEdit(edited.Presentation ??= new(), key[13..]);
        if(dirtyFields.Contains("Placement"))
        {
            var graph = new SceneGraph(getSession().Document);
            bool withinCard = hasSharedCardContext() || graph.ScopeContainerPlacement(edited.GroupId).Surface is not null;
            var world = withinCard ? edited.Clone() : graph.ToWorld(edited);
            var mapping = CanvasMapping.Create(withinCard ? new SceneDocument() : getSession().Document, getSession().ActiveRootCanvas);
            if(!withinCard && (getSession().ActiveRootCanvas != RootCanvasKind.Main || !getSession().Document.Canvas.Projection.Enabled)||placement.SelectedIndex is <0 or >1||
                !(preservePlacementAppearance.IsChecked == true
                    ? BillboardPlacementConversion.TryPreserveScreen(world, placement.SelectedIndex == 1, mapping)
                    : BillboardGeometry.TrySetBillboard(world,placement.SelectedIndex==1,mapping)))
                throw new InvalidOperationException(L.Get("Billboard.ConversionFailed"));
            EditorSession.CopyPlacement(edited, withinCard ? world : graph.ToLocal(world, edited.GroupId));
        }
        if(dirtyFields.Contains("BillboardHeight"))edited.BillboardHeight=Number("BillboardHeight",L.Get("Billboard.Height"),-10000000,10000000);
        if(dirtyFields.Contains("ConstrainAspect"))edited.ConstrainAspect=keepAspect.IsChecked==true;
        if (dirtyFields.Contains("LinkColors") && linkColors.SelectedValue is string shapeVariant)
            ElementAppearance.SetVariant(edited, edited.Kind == ElementKind.Number
                ? shapeVariant == ElementAppearance.ShapeUniform ? ElementAppearance.NumberFilled : ElementAppearance.NumberOutline
                : shapeVariant);
        if(dirtyFields.Contains("StyleVariant") && appearanceStyle.SelectedValue is string variant)ElementAppearance.SetVariant(edited, variant);
        if (dirtyFields.Contains("Stroke")) ElementAppearance.SetPrimaryColor(edited, EditedColor("Stroke", source.Id));
        if (dirtyFields.Contains("Fill")) ElementAppearance.SetSecondaryColor(edited, EditedColor("Fill", source.Id));
        if (dirtyFields.Contains("StrokeWidth"))
        {
            double width = Number("StrokeWidth", L.Get("Inspector.StrokeWidth"), 0, source.Kind == ElementKind.Image ? 10000000 : 1024);
            SetStrokeWidth(edited, width);
        }
        if (dirtyFields.Contains("EffectStrength") && SelectedEffect(edited) is { } effect)
            effect.Amount = Number("EffectStrength", L.Get("ToolOptions.EffectStrength"), .01, 1024);
        if (dirtyFields.Contains("Symbol") && symbolChoice.SelectedValue is SymbolKind symbol &&
            (source.Kind != ElementKind.Symbol || source.Symbol != symbol) && (symbol != SymbolKind.Custom || source.CustomSymbol is not null))
        {
            edited.Kind = ElementKind.Symbol; edited.Symbol = symbol;
            var shift = SymbolGeometry.FitToBox(edited, ElementGeometry.StrokedLocalBounds(source, false));
            ShiftLocalFrame(source, edited, shift);
        }
        if (dirtyFields.Contains("WindowSourceFit") && edited.WindowSource is { } windowSource && windowSourceFit.SelectedValue is WindowSourceFit fit)
            windowSource.Fit = fit;
        if (source.Kind is ElementKind.Arrow or ElementKind.DoubleArrow)
        {
            if (dirtyFields.Contains("ArrowHeadStyle"))
            {
                if (arrowStyle.SelectedIndex is < 0 or > 3) throw new InvalidOperationException(L.Get("Inspector.InvalidArrowStyle"));
                edited.Style.ArrowHeadStyle = (ArrowHeadStyle)arrowStyle.SelectedIndex;
            }
        }
        if (source.Kind is ElementKind.Line or ElementKind.Arrow or ElementKind.DoubleArrow)
        {
            if (dirtyFields.Contains("LinePathMode") && linePathMode.SelectedValue is LinePathMode pathMode)
            {
                edited.Style.LineArcBulge = pathMode == LinePathMode.Arc ? source.Style.LineArcBulge ?? ElementGeometry.DefaultLineArcBulge : null;
                if (pathMode != LinePathMode.Arc) edited.Style.LineArcOffset = 0;
            }
            if (dirtyFields.Contains("StartArrowHead")) edited.Style.StartArrowHead = (ArrowHeadStyle)startArrow.SelectedIndex;
            if (dirtyFields.Contains("EndArrowHead")) edited.Style.EndArrowHead = (ArrowHeadStyle)endArrow.SelectedIndex;
            if (dirtyFields.Contains("ArrowHeadSize")) edited.Style.ArrowHeadSize = Number("ArrowHeadSize", L.Get("Inspector.ArrowSize"), 0, 512);
        }
        if (dirtyFields.Contains("StrokePattern")) edited.Style.StrokePattern = (StrokePattern)strokePattern.SelectedIndex;
        if (dirtyFields.Contains("HighlighterTip") && highlighterTip.SelectedValue is HighlighterTip tip) edited.Style.HighlighterTip = tip;
        if (dirtyFields.Contains("HighlighterTipAngle"))
            edited.Style.HighlighterTipAngle = Number("HighlighterTipAngle", L.Get("Highlighter.TipAngle"), -90, 90);
        if (dirtyFields.Contains("HighlighterInkContrast"))
            edited.Style.HighlighterInkContrast = Number("HighlighterInkContrast", L.Get("Highlighter.InkContrast"), 0, 100) / 100;
        if (dirtyFields.Contains("CornerRadius")) edited.CornerRadius = Number("CornerRadius", L.Get("Inspector.CornerRadius"), 0, 10000000);
        if (dirtyFields.Contains("Opacity")) edited.Style.Opacity = Number("Opacity", L.Get("Inspector.Opacity"), 0, 100) / 100;
        if (dirtyFields.Contains("FontSize") && source.Kind is ElementKind.Text or ElementKind.Number or ElementKind.Presentation)
            edited.Style.FontSize = Number("FontSize", L.Get("Inspector.FontSize"), 1, ElementStyle.MaximumFontSize);
        if (dirtyFields.Contains("FontFamily") && source.Kind is ElementKind.Text or ElementKind.Number or ElementKind.Presentation)
        {
            var family = fields["FontFamily"].Text.Trim();
            if (family.Length == 0 || family.Length > 200) throw new InvalidOperationException(L.Get("Inspector.InvalidFontFamily"));
            edited.Style.FontFamily = family;
        }
        if (dirtyFields.Contains("TextAlignment") && source.Kind == ElementKind.Text && alignment.SelectedIndex is >= 0 and <= 2)
            edited.Style.TextAlignment = (FloatCanvas.Core.TextAlignment)alignment.SelectedIndex;
        if (dirtyFields.Contains("Text") && source.Kind == ElementKind.Text) edited.Text = fields["Text"].Text;
        if (dirtyFields.Contains("EmojiFont") && source.Kind == ElementKind.Emoji) edited.Style.EmojiFontId = emojiFontPicker.Value;
        if (dirtyFields.Contains("Emoji") && source.Kind == ElementKind.Emoji && EmojiCatalog.TryFind(emojiField.Value,out var emoji)) edited.Text=emoji.Glyph;
        if (source.Kind == ElementKind.Text && dirtyFields.Overlaps(["Text", "FontFamily", "FontSize", "StyleVariant", "StrokeWidth"]))
            ReflowText(source, edited);
        if (source.Kind == ElementKind.Number && dirtyFields.Contains("FontSize"))
        {
            double diameter = Math.Max(12, edited.Style.FontSize / .58);
            edited.Transform = edited.Transform.Compose(Affine2D.Translation((edited.Width - diameter) / 2, (edited.Height - diameter) / 2));
            edited.Width = edited.Height = diameter;
        }
        if (source.Kind == ElementKind.Presentation && dirtyFields.Overlaps(["FontSize", "FontFamily", "Presentation.RecentChordLimit", "Presentation.DisplayStyle", "Presentation.KeyboardLayout"]))
        {
            if (dirtyFields.Contains("Presentation.KeyboardLayout") && PresentationFrameLayout.ReframeKeyboard(edited, source, out var shift))
            {
                ShiftLocalFrame(source, edited, shift);
            }
            else if (source.Presentation?.DisplayStyle == PresentationDisplayStyle.Keyboard &&
                     edited.Presentation?.DisplayStyle == PresentationDisplayStyle.Keyboard)
            {
                if (dirtyFields.Contains("FontSize"))
                    PresentationFrameLayout.Resize(edited, source, edited.Style.FontSize / source.Style.FontSize,
                        edited.Style.FontSize / source.Style.FontSize);
            }
            else
            {
                using var renderer = new SceneRenderer();
                var oldSize = PresentationLayout.NaturalSize(source.Presentation ?? new(), source.Style, renderer);
                var newSize = PresentationLayout.NaturalSize(edited.Presentation ?? new(), edited.Style, renderer);
                double oldWidth = edited.Width, oldHeight = edited.Height;
                edited.Width *= newSize.X / oldSize.X; edited.Height *= newSize.Y / oldSize.Y;
                var alignment = edited.Presentation?.KeyPanelAlignment ?? PresentationPanelAlignment.BottomLeft;
                double anchorDx = alignment is PresentationPanelAlignment.TopRight or PresentationPanelAlignment.BottomRight ? oldWidth - edited.Width :
                    alignment is PresentationPanelAlignment.TopCenter or PresentationPanelAlignment.BottomCenter ? (oldWidth - edited.Width) / 2 : 0;
                double anchorDy = alignment is PresentationPanelAlignment.BottomLeft or PresentationPanelAlignment.BottomCenter or PresentationPanelAlignment.BottomRight ? oldHeight - edited.Height : 0;
                edited.Transform = edited.Transform.Compose(Affine2D.Translation(anchorDx, anchorDy));
            }
        }
        if (dirtyFields.Contains("Number") && source.Kind == ElementKind.Number)
        {
            if (!int.TryParse(numericFields["Number"].DisplayedText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var value))
                throw new InvalidOperationException(L.Get("Inspector.InvalidNumber"));
            if (value != source.Number && source.NumberFormat == NumberFormat.Custom)
                edited.Text = numberEditOrigins is not null && numberEditOrigins.TryGetValue(source.Id, out var original) && value == original.Number
                    ? original.Text : numberSequence().Label(value);
            edited.Number = value;
        }
        if (dirtyFields.Contains("NumberFormat") && source.Kind == ElementKind.Number && numberFormatPicker.SelectedValue is NumberFormat format)
            NumberSequence.ChangeFormat(edited, format);
        if (dirtyFields.Contains("NumberLabel") && source.NumberFormat == NumberFormat.Custom)
        {
            string label = fields["NumberLabel"].Text;
            if (!NumberSequence.IsSingleLineLabel(label)) throw new InvalidOperationException(L.Get("Numbering.InvalidLabel"));
            edited.Text = label;
        }
        if (dirtyFields.Contains("Angle"))
        {
            var requested = Number("Angle", L.Get("Inspector.Angle"), -360000, 360000);
            var center = PropertyBounds(edited).Center;
            edited.Transform = Affine2D.Around(center, Affine2D.Rotation(requested - ElementAngle(edited))).Compose(edited.Transform);
        }
        var size = GeometricSize(edited);
        var resizeX = dirtyFields.Contains("W"); var resizeY = dirtyFields.Contains("H");
        if (resizeX || resizeY)
        {
            if ((resizeX && size.X < 1e-9) || (resizeY && size.Y < 1e-9))
                throw new InvalidOperationException(L.Get("Inspector.ZeroSize"));
            double sx = resizeX ? Number("W", L.Get("Inspector.Width"), .01, 10000000) / size.X : 1;
            double sy = resizeY ? Number("H", L.Get("Inspector.Height"), .01, 10000000) / size.Y : 1;
            if (ElementGeometry.PreservesAspect(edited))
            {
                if (resizeX && resizeY && Math.Abs(sx - sy) > Math.Max(sx, sy) * .005)
                    throw new InvalidOperationException(L.Get("Inspector.AspectMismatch"));
                sx = sy = resizeX ? sx : sy;
            }
            ResizeElement(edited, sx, sy);
        }
        var bounds = PropertyBounds(edited);
        double dx = dirtyFields.Contains("X") ? Number("X", "X", -10000000, 10000000) - (edited.IsBillboard?edited.BillboardAnchor.X:bounds.Left) : 0;
        double dy = dirtyFields.Contains("Y") ? Number("Y", "Y", -10000000, 10000000) - (edited.IsBillboard?edited.BillboardAnchor.Y:bounds.Top) : 0;
        if(edited.IsBillboard)edited.BillboardAnchor+=new PointD(dx,dy);
        else edited.Transform = Affine2D.Translation(dx, dy).Compose(edited.Transform);
        return edited;
    }


    private static Controls.Border SectionHeading(string key, string? hint = null, bool first = false)
    {
        var label = PropertyPanelLayout.SectionTitle(L.Get(key));
        label.SetResourceReference(Controls.TextBlock.ForegroundProperty, "CanvasText");
        var section = new Controls.Border { Child = label, Margin = new(0, first ? 0 : 10, 0, 5),
            Padding = new(0, first ? 2 : 9, 0, 0), BorderThickness = new(0, first ? 0 : 1, 0, 0) };
        section.SetResourceReference(Controls.Border.BorderBrushProperty, "CanvasBorder");
        if (hint is not null)
        {
            section.ToolTip = hint;
            Automation.AutomationProperties.SetHelpText(section, hint);
        }
        return section;
    }

    private Controls.Grid FieldPair(string first, string firstLabel, string? second, string? secondLabel)
    {
        var firstCell = Add(first, firstLabel);
        if (second is null) return firstCell;
        var pairedRow = PropertyPanelLayout.Row(new PropertyLabel(L.Get(first == "W" ? "Property.Size" : "Property.Position")),
            PropertyPanelLayout.Pair(firstCell, Add(second, secondLabel!), first == "W" ? keepAspect : null));
        pairedFieldRows.Add((pairedRow, first, second));
        return pairedRow;

        Controls.Grid Add(string key, string label)
        {
            var cell = new Controls.Grid { Margin = second is null ? new(0, 4, 0, 4) : new(0) };
            cell.ColumnDefinitions.Add(new() { Width = new(second is null ? PropertyPanelLayout.LabelWidth + PropertyPanelLayout.LabelGap : 0) });
            cell.ColumnDefinitions.Add(new() { Width = new Wpf.GridLength(1, Wpf.GridUnitType.Star) });
            fieldContainers.Add(key, cell);
            var caption = new PropertyLabel(label) { Margin = new(0, 0, PropertyPanelLayout.LabelGap, 0), VerticalAlignment = Wpf.VerticalAlignment.Center };
            if (second is null) cell.Children.Add(caption);
            bool geometryScrub = key is "X" or "Y" or "W" or "H" or "Angle" or "StrokeWidth" or "CornerRadius";
            var field = Field(key, label, numeric: true);
            var limits = key switch
            {
                "X" or "Y" => (-10000000d, 10000000d, -8192d, 8192d, 1d),
                "BillboardHeight" => (-10000000d, 10000000d, -1000d, 1000d, 1d),
                "W" or "H" => (.01d, 10000000d, 1d, 1000d, 1d),
                "Angle" => (-360000d, 360000d, -180d, 180d, 1d),
                "HighlighterTipAngle" => (-90d, 90d, -90d, 90d, 1d),
                "StrokeWidth" => (0d, 10000000d, 0d, 32d, .1d),
                "CornerRadius" => (0d, 10000000d, 0d, 64d, 1d),
                "ArrowHeadSize" => (0d, 512d, 0d, 64d, 1d),
                "Opacity" or "HighlighterInkContrast" => (0d, 100d, 0d, 100d, 1d),
                "FontSize" => (1d, ElementStyle.MaximumFontSize, 8d, 144d, 1d),
                "EffectStrength" => (.01d, 1024d, .1d, 64d, .1d),
                "Number" => ((double)int.MinValue, (double)int.MaxValue, 1d, 100d, 1d),
                _ => (1d, 1000000d, 1d, 100d, 1d)
            };
            var numeric = new NumericValueField(field, limits.Item1, limits.Item2, limits.Item3, limits.Item4, limits.Item5, integerOnly: key == "Number", customAnchorGesture: geometryScrub)
            { Unit = key switch { "Angle" or "HighlighterTipAngle" => "°", "Opacity" or "HighlighterInkContrast" => "%", "Number" => "#", _ => "px" } };
            numeric.KeyboardStep = NumericKeyboardSteps.ForProperty(key);
            numeric.SetScrubAnchor(NumericPropertyIcon.ForProperty(key), label);
            if (geometryScrub) scrubbers.Add(new NumericScrubber(numeric.DragAnchor, () => BeginScrub(key), delta => UpdateScrub(key, delta), FinishScrub, numeric.Slider));
            if (key == "Number") numeric.Slider.IsSnapToTickEnabled = true;
            Automation.AutomationProperties.SetName(numeric.Slider, label);
            numeric.CanBeginGesture = () => { CompleteEdit(); return !invalidDraft && canMutate() && !getSession().IsTransactionActive; };
            numeric.ValueChanged += _ => ChangeField(key);
            numeric.InvalidInput += () => ChangeField(key);
            numeric.ConfirmText = () => !invalidDraft;
            numeric.GestureStarted += () => ShowNumericDragReadouts(true);
            numeric.GestureCompleted += commit =>
            {
                ShowNumericDragReadouts(false);
                if (commit) { CompleteEdit(); return; }
                editTimer.Stop(); var session = editSession; editSession = null;
                if (session is not null && session.IsTransactionActive && session.TransactionId == editTransaction)
                {
                    applying = true;
                    try { session.Cancel(); }
                    finally { applying = false; }
                }
                LoadSelection(true);
            };
            numeric.SetLabel(caption);
            numericFields.Add(key, numeric);
            numeric.Margin = new(0); numeric.VerticalAlignment = Wpf.VerticalAlignment.Center;
            if (second is null)
            {
                cell.Children.Clear();
                var row = PropertyPanelLayout.Row(caption, numeric);
                fieldContainers[key] = row;
                return row;
            }
            Controls.Grid.SetColumn(numeric, 1); cell.Children.Add(numeric);
            return cell;
        }
    }

    private void AddPicker(string key, string label, SegmentedChoice picker, string[] options)
    {
        for (int index = 0; index < options.Length; index++)
        {
            object value = key switch
            {
                "StrokePattern" => (StrokePattern)index, "HighlighterTip" => (HighlighterTip)index,
                "LinePathMode" => (LinePathMode)index, _ => (ArrowHeadStyle)index
            };
            SegmentedChoicePreviews.Add(picker, options[index], value);
        }
        Automation.AutomationProperties.SetName(picker, label);
        picker.SelectionChanged += (_, _) =>
        {
            if (refreshing) return;
            ChangeField(key);
        };
        var row = PropertyPanelLayout.Row(new PropertyLabel(label), picker);
        fieldContainers.Add(key, row); propertyPanel.Children.Add(row);
    }

    private void SetColorLabel(string key, string resource)
    {
        var label = (Controls.TextBlock)((Controls.Grid)fieldContainers[key]).Children[0];
        colorFields[key].SetColorLabel(label, resource);
    }

    private static string ShapeChoice(CanvasElement element) => element.Kind == ElementKind.Number
        ? ElementAppearance.IsOutlineNumber(element) ? ElementAppearance.ShapeIndependent : ElementAppearance.ShapeUniform
        : AppearanceRegistry.Resolve(element).Id;

    private static string SelectionColorLabel(CanvasElement[] selected, bool secondary)
    {
        string generic = secondary ? "Color.Secondary" : "Color.Primary";
        if (selected.Length == 0) return generic;
        string label = AppearanceRegistry.ColorLabel(selected[0].Kind, selected[0].Style, secondary);
        return selected.All(e => AppearanceRegistry.ColorLabel(e.Kind, e.Style, secondary) == label) ? label : generic;
    }

    private Controls.Grid CreateColorField(string key, string label, ColorRole role, ColorLibrary? library)
    {
        var caption = new PropertyLabel(label);
        var field = new ColorField(role, library);
        var row = PropertyPanelLayout.Row(caption, field);
        Automation.AutomationProperties.SetLabeledBy(field, caption);
        field.ValueChanged += _ =>
        {
            if (refreshing) return;
            ChangeField(key);
        };
        field.EyedropperRequested += () => EyedropperRequested?.Invoke(field);
        field.CanBeginGesture = () =>
        {
            CompleteEdit();
            return !invalidDraft && canMutate() && !getSession().IsTransactionActive;
        };
        field.GestureStarted += () =>
        {
            if (field.OpacityDragDelta.HasValue)
                opacityDragColors = getSession().SelectedElements().ToDictionary(element => element.Id, element => (uint)PropertyValue(element, key)!);
        };
        field.GestureCompleted += commit =>
        {
            bool opacityDrag = field.OpacityDragDelta.HasValue;
            if (opacityDrag) opacityDragColors = null;
            if (commit)
            {
                CompleteEdit();
                if (opacityDrag) LoadSelection(true);
                return;
            }
            editTimer.Stop(); var previous = editSession; editSession = null;
            if (previous is not null && ReferenceEquals(previous, getSession()) && previous.IsTransactionActive && previous.TransactionId == editTransaction)
            {
                applying = true;
                try { previous.Cancel(); }
                finally { applying = false; }
            }
            LoadSelection(true);
        };
        field.PickerClosed += CompleteEdit;
        colorFields.Add(key, field); fieldContainers.Add(key, row);
        return row;
    }

    private uint EditedColor(string key, Guid elementId)
    {
        var field = colorFields[key];
        return field.OpacityDragDelta is int delta && opacityDragColors?.TryGetValue(elementId, out uint original) == true
            ? ColorField.AdjustAlpha(original, delta) : field.Value;
    }

    private void CloseColorPickers()
    {
        emojiField.Close();
        foreach (var field in colorFields.Values) field.ClosePicker();
    }

    private bool BeginScrub(string key)
    {
        if (invalidDraft) return false;
        CompleteEdit();
        if (!canMutate() || dirtyFields.Count > 0) return false;
        var session = getSession();
        var selected = session.SelectedElements().ToArray();
        if (session.IsTransactionActive || !ReferenceEquals(session, formSession) || selected.Length == 0 ||
            !session.Selection.SetEquals(formSelection) || selected.Any(e => e.Locked) || JsonSerializer.Serialize(selected) != formFingerprint) return false;
        var source = selected[0];
        var size = GeometricSize(source); var bounds = PropertyBounds(source);
        if (selected.Any(e => key == "W" && GeometricSize(e).X < 1e-9 || key == "H" && GeometricSize(e).Y < 1e-9)) return false;
        scrubStartValue = key switch
        {
            "X" => source.IsBillboard?source.BillboardAnchor.X:bounds.Left, "Y" => source.IsBillboard?source.BillboardAnchor.Y:bounds.Top, "W" => size.X, "H" => size.Y,
            "Angle" => ElementAngle(source), "StrokeWidth" => (double)PropertyValue(source, "StrokeWidth")!,
            "CornerRadius" => ElementGeometry.CornerRadius(source), _ => 0
        };
        scrubSources = selected.Select(e => e.Clone()).ToArray(); scrubSession = session;
        scrubCaption = numericFields[key].DragAnchor;
        scrubUnsafe = false;
        session.BeginTransaction(L.Get("Inspector.History.EditProperties")); scrubTransaction = session.TransactionId;
        return true;
    }

    private void UpdateScrub(string key, double delta)
    {
        var session = scrubSession;
        if (session is null || scrubSources.Length == 0) return;
        if (!canMutate() || !ReferenceEquals(session, getSession()) || !session.IsTransactionActive || session.TransactionId != scrubTransaction)
        { CancelScrub(); return; }
        double displayValue = scrubStartValue;
        var changes = new List<(CanvasElement Target, CanvasElement Edited)>();
        var targets = session.Document.Elements.ToDictionary(element => element.Id);
        foreach (var source in scrubSources)
        {
            if (!targets.TryGetValue(source.Id, out var target)) { CancelScrub(); return; }
            double value = Convert.ToDouble(PropertyValue(source, key), CultureInfo.InvariantCulture) + delta * (key == "StrokeWidth" ? .1 : 1);
            value = key switch
            {
                "W" or "H" => Math.Clamp(value, .01, 10000000), "StrokeWidth" => Math.Clamp(value, 0, source.Kind == ElementKind.Image ? 10000000 : 1024),
                "CornerRadius" => Math.Clamp(value, 0, 10000000), "Angle" => Math.Clamp(value, -360000, 360000),
                _ => Math.Clamp(value, -10000000, 10000000)
            };
            value = Math.Round(value, 3);
            var edited = source.Clone();
            switch (key)
            {
                case "X":
                    if(source.IsBillboard)edited.BillboardAnchor=new(value,source.BillboardAnchor.Y);
                    else edited.Transform = Affine2D.Translation(value - PropertyBounds(source).Left, 0).Compose(source.Transform);break;
                case "Y":
                    if(source.IsBillboard)edited.BillboardAnchor=new(source.BillboardAnchor.X,value);
                    else edited.Transform = Affine2D.Translation(0, value - PropertyBounds(source).Top).Compose(source.Transform);break;
                case "Angle": edited.Transform = Affine2D.Around(PropertyBounds(source).Center, Affine2D.Rotation(value - ElementAngle(source))).Compose(source.Transform); break;
                case "W": case "H":
                    var size = GeometricSize(source); double factor = value / (key == "W" ? size.X : size.Y);
                    bool constrainAspect = ElementGeometry.PreservesAspect(source);
                    double sx = key == "W" || constrainAspect ? factor : 1;
                    double sy = key == "H" || constrainAspect ? factor : 1;
                    ResizeElement(edited, sx, sy); break;
                case "StrokeWidth":
                    SetStrokeWidth(edited, value);
                    if (edited.Kind == ElementKind.Text) ReflowText(source, edited);
                    break;
                case "CornerRadius": edited.CornerRadius = value; break;
            }
            changes.Add((target, edited));
            if (source.Id == scrubSources[0].Id) displayValue = value;
        }
        var mapping = CanvasMapping.Create(session.Document, session.ActiveRootCanvas);
        var graph = new SceneGraph(session.Document);
        scrubUnsafe = changes.Any(change => !mapping.IsElementSafe(graph.ToWorld(change.Edited)));
        if (scrubCaption is not null) scrubCaption.Cursor = scrubUnsafe ? Input.Cursors.No : Input.Cursors.SizeWE;
        if (scrubUnsafe) { status.Text = L.Get("Perspective.InputOutsidePlane"); return; }
        status.Text = "";
        foreach (var (target, edited) in changes)
        {
            target.Transform = edited.Transform; target.Style = edited.Style; target.CornerRadius = edited.CornerRadius;
            target.ImageBorderWidth = edited.ImageBorderWidth;
            target.Width = edited.Width; target.Height = edited.Height;
            target.TextFrameFixed = edited.TextFrameFixed; target.TextAutoWidth = edited.TextAutoWidth;
            target.BillboardAnchor=edited.BillboardAnchor;target.BillboardHeight=edited.BillboardHeight;
        }
        session.NotifyElementsChanged(changes.Select(change => change.Item1.Id));
        refreshing = true;
        try
        {
            SetField(key, displayValue);
            string[] related = key switch
            {
                "W" => ["H"], "H" => ["W"],
                "StrokeWidth" when changes.Any(change => change.Target.Kind == ElementKind.Text) => ["X", "Y", "W", "H", "FontSize"],
                _ => []
            };
            foreach (string peer in related.Where(IsFieldVisible))
            {
                var value = PropertyValue(changes[0].Target, peer);
                if (changes.Skip(1).Any(change => !Equals(PropertyValue(change.Target, peer), value))) SetMixedField(peer, value);
                else SetField(peer, Convert.ToDouble(value, CultureInfo.InvariantCulture));
            }
        }
        finally { refreshing = false; }
    }

    private void FinishScrub(bool commit)
    {
        var session = scrubSession;
        bool unsafePlacement = commit && scrubUnsafe;
        if (scrubCaption is not null) scrubCaption.Cursor = Input.Cursors.SizeWE;
        scrubCaption = null; scrubUnsafe = false;
        scrubSession = null; scrubSources = [];
        if (session is null) return;
        if (session.IsTransactionActive && session.TransactionId == scrubTransaction)
        {
            if (commit && !unsafePlacement && canMutate() && ReferenceEquals(session, getSession())) session.Commit(); else session.Cancel();
        }
        LoadSelection(true);
        if (unsafePlacement) status.Text = L.Get("Perspective.InputOutsidePlane");
    }

    private void CancelScrub()
    {
        foreach (var scrubber in scrubbers) scrubber.End(false);
        FinishScrub(false);
    }

    private Controls.StackPanel LabeledField(string key, string label)
    {
        var row = new Controls.StackPanel { Margin = new(0, 6, 0, 0) };
        row.Children.Add(new Controls.TextBlock { Text = label, FontSize = 12, Margin = new(0, 0, 0, 4) });
        row.Children.Add(Field(key, key == "FontFamily" ? L.Get("Inspector.FontFamilyName") : label)); fieldContainers.Add(key, row); return row;
    }

    private void PrepareEffectSelection(CanvasElement[] selected)
    {
        compatibleEffects = selected.Length == 0 || selected.Any(element => element.Kind != ElementKind.Image && !ElementGeometry.IsLiveEffect(element.Kind))
            ? [] : Enumerable.Range(0, selected.Min(element => element.Effects.Count))
                .Where(index => selected.All(element => element.Effects[index].Kind == selected[0].Effects[index].Kind)).ToArray();
        if (!compatibleEffects.Contains(effectIndex)) effectIndex = compatibleEffects.FirstOrDefault(-1);
    }

    private void RefreshNumericRanges(CanvasElement[] selected)
    {
        numericFields["StrokeWidth"].SetInputRange(0, selected.Length > 0 && selected.All(element => element.Kind == ElementKind.Image) ? 10000000 : 1024);
        if (selected.Length > 0 && selected.All(element => element.Kind == ElementKind.Highlighter))
            numericFields["StrokeWidth"].SetSliderRange(16, 64);
        else numericFields["StrokeWidth"].SetSliderRange(0, selected.Any(element => element.Kind == ElementKind.Image) ? 16 : 32);
        var effect = selected.Length == 0 ? null : SelectedEffect(selected[0]);
        numericFields["EffectStrength"].SetSliderRange(effect?.Kind == ImageEffectKind.Pixelate ? 1 : .1, 64);
        numericFields["EffectStrength"].KeyboardStep = effect?.Kind == ImageEffectKind.Pixelate ? 1 : .1;
        bool largeGlyph = selected.Length > 0 && selected.All(element => element.Kind == ElementKind.Number);
        numericFields["FontSize"].SetSliderRange(largeGlyph ? 16 : 8, largeGlyph ? 256 : 144);
    }

    private ImageEffect? SelectedEffect(CanvasElement element) => compatibleEffects.Contains(effectIndex) && effectIndex < element.Effects.Count
        ? element.Effects[effectIndex] : null;

    private void RefreshEffectChoices(CanvasElement element)
    {
        string signature = string.Join(",", compatibleEffects.Select(index => index + ":" + element.Effects[index].Kind));
        if (signature != effectOptionsSignature)
        {
            effectOptionsSignature = signature;
            effectChoice.ItemsSource = compatibleEffects.Select(index => new EffectOption(index, (index + 1) + ". " +
                ToolDisplayName.Get(element.Effects[index].Kind == ImageEffectKind.Pixelate ? EditorTool.Pixelate : EditorTool.Blur))).ToArray();
        }
        effectChoice.SelectedValue = effectIndex;
    }

    private bool Supports(CanvasElement element, string key)
    {
        bool image = element.Kind == ElementKind.Image || ElementGeometry.IsLiveEffect(element.Kind), text = element.Kind == ElementKind.Text, number = element.Kind == ElementKind.Number;
        return key switch
        {
            "Stroke" => AppearanceRegistry.Resolve(element).ForegroundActive,
            "Fill" => AppearanceRegistry.Resolve(element).BackgroundActive,
            "LinkColors" => ElementGeometry.IsBoxShape(element.Kind) || number,
            "StyleVariant" => number || text,
            "StrokeWidth" when text => element.Style.Variant == ElementAppearance.TextOutline,
            "StrokeWidth" => !ElementGeometry.IsLiveEffect(element.Kind) && !number && element.Kind != ElementKind.Presentation &&
                (!ElementGeometry.IsBoxShape(element.Kind) || ElementAppearance.HasShapeStroke(element.Style)),
            "StrokePattern" => !image && !text && !number && element.Kind is not (ElementKind.Presentation or ElementKind.Emoji) &&
                (!ElementGeometry.IsBoxShape(element.Kind) || ElementAppearance.HasShapeStroke(element.Style)),
            "HighlighterTip" or "HighlighterInkContrast" => element.Kind == ElementKind.Highlighter,
            "HighlighterTipAngle" => ElementGeometry.HasFlatHighlighterTip(element),
            "CornerRadius" => element.Kind is ElementKind.Rectangle or ElementKind.RoundedRectangle,
            "FontFamily" => text || number || element.Kind == ElementKind.Presentation,
            "FontSize" => text || number || element.Kind == ElementKind.Presentation,
            "ConstrainAspect" => true,
            "PresentationSettings" => element.Kind == ElementKind.Presentation,
            "WindowSourceFit" => element.WindowSource is not null,
            "Text" or "TextAlignment" => text,
            "Emoji" or "EmojiFont" => element.Kind==ElementKind.Emoji,
            "Number" or "NumberFormat" => number,
            "NumberLabel" => number && element.NumberFormat == NumberFormat.Custom,
            "Symbol" => element.Kind is ElementKind.Symbol or ElementKind.Triangle,
            "EffectsSection" => SelectedEffect(element) is not null,
            "EffectSelection" => compatibleEffects.Length > 1,
            "EffectStrength" => SelectedEffect(element)?.Kind is ImageEffectKind.Blur or ImageEffectKind.Pixelate,
            "BillboardHeight" => element.IsBillboard,
            "ArrowHeadStyle" => element.Kind is ElementKind.Arrow or ElementKind.DoubleArrow,
            "ArrowHeadSize" or "ArrowHint" or "StartArrowHead" or "EndArrowHead" => element.Kind is ElementKind.Line or ElementKind.Arrow or ElementKind.DoubleArrow,
            "LinePathMode" => ElementGeometry.IsLine(element.Kind) && element.Points.Count == 2,
            _ => true
        };
    }

    private object? PropertyValue(CanvasElement e, string key) => key switch
    {
        "X" => e.IsBillboard?e.BillboardAnchor.X:PropertyBounds(e).Left, "Y" => e.IsBillboard?e.BillboardAnchor.Y:PropertyBounds(e).Top,
        "BillboardHeight" => e.BillboardHeight,
        "W" => GeometricSize(e).X, "H" => GeometricSize(e).Y, "Angle" => ElementAngle(e),
        "Stroke" => e.Style.PrimaryColor,
        "Fill" => e.Style.SecondaryColor,
        "StrokeWidth" => e.Kind switch
        {
            ElementKind.Image => e.ImageBorderWidth,
            ElementKind.Emoji => e.Style.EmojiOutlineWidth,
            ElementKind.Text => e.Style.TextOutlineWidthAt(e.Style.FontSize),
            _ => e.Style.StrokeWidth
        },
        "CornerRadius" => ElementGeometry.CornerRadius(e), "Opacity" => e.Style.Opacity,
        "ArrowHeadStyle" => e.Style.ArrowHeadStyle, "ArrowHeadSize" => e.Style.ArrowHeadSize,
        "StartArrowHead" => ElementGeometry.ArrowStyle(e, reverse: true), "EndArrowHead" => ElementGeometry.ArrowStyle(e),
        "StrokePattern" => e.Style.StrokePattern, "FontFamily" => e.Style.FontFamily,
        "EmojiFont" => e.Style.EmojiFontId,
        "LinePathMode" => e.Style.LineArcBulge.HasValue ? LinePathMode.Arc : LinePathMode.Straight,
        "HighlighterTip" => e.Style.HighlighterTip, "HighlighterTipAngle" => e.Style.HighlighterTipAngle,
        "HighlighterInkContrast" => e.Style.HighlighterInkContrast,
        "FontSize" => e.Style.FontSize, "Number" => e.Number, "Text" or "NumberLabel" => e.Text, "TextAlignment" => e.Style.TextAlignment,
        "Symbol" => e.Kind == ElementKind.Triangle ? SymbolKind.Triangle : e.Symbol,
        "WindowSourceFit" => e.WindowSource?.Fit,
        "EffectStrength" => SelectedEffect(e)?.Amount,
        _ => null
    };

    private void SetPropertyVisibility(CanvasElement[] selected, bool cueChanges = true)
    {
        if (cueChanges && IsVisible)
            PropertyChangeRegion.ChangeTogether(() => UpdatePropertyVisibility(selected), linkedColorsRegion, numberSequenceRegion, highlighterAngleRegion);
        else UpdatePropertyVisibility(selected);
    }

    private void UpdatePropertyVisibility(CanvasElement[] selected)
    {
        var element = selected.FirstOrDefault();
        var graph = new SceneGraph(getSession().Document);
        bool editable = selected.Length > 0 && selected.All(e => !graph.IsLocked(e.Id));
        foreach (var key in new[] { "W", "H" }) fieldContainers[key].ToolTip = selected.Any(e => e.ProjectivePlacement is not null)
            ? L.Get("Perspective.InspectorPlaneBounds") : null;
        propertyPanel.Visibility = editable ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
        textSection.Visibility = editable && (selected.All(e => Supports(e, "FontSize")) || selected.All(e => e.Kind==ElementKind.Emoji)) ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
        foreach (var (key, container) in fieldContainers)
            container.Visibility = editable && selected.All(e => Supports(e, key)) ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
        numberSequenceRegion.Visibility = fieldContainers["NumberFormat"].Visibility;
        if (selected.Any(e => e.Kind != element?.Kind)) fieldContainers["StyleVariant"].Visibility = Wpf.Visibility.Collapsed;
        if (selected.All(e => e.Kind == ElementKind.Number)) fieldContainers["LinkColors"].Visibility = Wpf.Visibility.Collapsed;
        RefreshPresentationSettings(selected);
        if (nodeTransforms.IsApplicable)
            foreach (var key in new[] { "X", "Y", "W", "H", "Angle", "Flip", "ConstrainAspect", "Opacity" }) fieldContainers[key].Visibility = Wpf.Visibility.Collapsed;
        linkedColorsGroup.Visibility = new[] { "Stroke", "Fill", "LinkColors", "StyleVariant", "StrokeWidth", "StrokePattern" }.Any(key => fieldContainers[key].Visibility == Wpf.Visibility.Visible) ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
        object paletteContext = selected.Length > 0 && selected.All(e => e.Kind == selected[0].Kind) ? selected[0].Kind : "mixed";
        colorFields["Stroke"].SetPaletteContext(paletteContext); colorFields["Fill"].SetPaletteContext(paletteContext);
        bool presentation = selected.Length > 0 && selected.All(e => e.Kind == ElementKind.Presentation);
        string sectionKey = presentation ? "Presentation.Text" : selected.All(e=>e.Kind==element?.Kind) ? element?.Kind switch
        {
            ElementKind.Text => "Editor.ElementKind.Text", ElementKind.Number => "Editor.ElementKind.Number",
            ElementKind.Emoji => "Tool.Emoji", _ => "Inspector.TextSection"
        } : "Inspector.TextSection";
        ((Controls.TextBlock)textSection.Child).Text = L.Get(sectionKey);
        SetColorLabel("Stroke", SelectionColorLabel(selected, secondary: false));
        SetColorLabel("Fill", SelectionColorLabel(selected, secondary: true));
        var placementGraph = SceneGraph.Read(getSession().Document);
        bool insideCard = hasSharedCardContext() || selected.Any(element => placementGraph.ScopeContainerPlacement(element.GroupId).Surface is not null);
        insideCardHint.Visibility = insideCard && selected.Any(element => element.IsBillboard) ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
        bool perspective=insideCard || getSession().ActiveRootCanvas == RootCanvasKind.Main && getSession().Document.Canvas.Projection.Enabled;
        if(!perspective){fieldContainers["Placement"].Visibility=Wpf.Visibility.Collapsed;fieldContainers["BillboardHeight"].Visibility=Wpf.Visibility.Collapsed;}
        foreach(var key in new[]{"X","Y"})fieldContainers[key].ToolTip=selected.Any(e=>e.IsBillboard)?L.Get("Billboard.AnchorHint"):null;
        foreach (var (row, first, second) in pairedFieldRows)
            row.Visibility = fieldContainers[first].Visibility == Wpf.Visibility.Visible || fieldContainers[second].Visibility == Wpf.Visibility.Visible
                ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
        geometrySection.Visibility = new[] { "X", "Y", "W", "H", "Angle" }.Any(key => fieldContainers[key].Visibility == Wpf.Visibility.Visible)
            ? Wpf.Visibility.Visible : Wpf.Visibility.Collapsed;
        bool firstSection = true;
        foreach (var section in propertyPanel.Children.OfType<Controls.Border>().Where(section => section.Visibility == Wpf.Visibility.Visible))
        {
            section.BorderThickness = new(0, firstSection ? 0 : 1, 0, 0);
            section.Padding = new(0, firstSection ? 2 : 9, 0, 0);
            section.Margin = new(0, firstSection ? 0 : 10, 0, 5);
            firstSection = false;
        }
    }

    private void ShowNumericDragReadouts(bool show)
    {
        // Updating several live TextBox documents per pointer move can synchronously
        // block in Windows text services. The number and its linked geometry still
        // update every move, with one editor synchronization when the gesture ends.
        foreach (var field in numericFields.Values) field.ShowDragReadout(show);
        if (!show && numberLabelOverlay.Visibility == Wpf.Visibility.Visible)
        {
            bool wasRefreshing = refreshing; refreshing = true;
            try { SetDisplayedNumberLabel(numberLabelReadout.Text); }
            finally { refreshing = wasRefreshing; }
        }
    }

    private void SetDisplayedNumberLabel(string value)
    {
        // The linked label previews every tick without writing a live WPF text document on each mouse move.
        if (IsVisible && numericFields["Number"].IsInteracting)
        {
            numberLabelReadout.Text = value;
            numberLabelOverlay.Visibility = Wpf.Visibility.Visible;
        }
        else
        {
            var input = fields["NumberLabel"];
            if (input.Text != value) input.Text = value;
            numberLabelOverlay.Visibility = Wpf.Visibility.Collapsed;
        }
    }

    private Controls.TextBox Field(string key, string label, bool numeric = false)
    {
        var box = new Controls.TextBox { MinHeight = 34, VerticalContentAlignment = Wpf.VerticalAlignment.Center,
            Padding = new Wpf.Thickness(5, 2, 5, 2), Margin = new Wpf.Thickness(0, 0, 5, 0) };
        Automation.AutomationProperties.SetName(box, label);
        if (!numeric) box.TextChanged += (_, _) => ChangeField(key);
        fields.Add(key, box);
        return box;
    }

    private bool IsFieldVisible(string key) => propertyPanel.Visibility == Wpf.Visibility.Visible &&
        fieldContainers.TryGetValue(key, out var container) && container.Visibility == Wpf.Visibility.Visible;
    private void SetField(string key, double value)
    { if (IsFieldVisible(key)) numericFields[key].SetModelValue(value); }
    private void SetMixedField(string key, object? representative)
    {
        if (!IsFieldVisible(key)) return;
        if (numericFields.TryGetValue(key, out var numeric))
        {
            double value = Convert.ToDouble(representative, CultureInfo.InvariantCulture);
            SetField(key, key == "Opacity" ? value * 100 : value);
            numeric.ShowPlaceholder("");
        }
        else if (key == "NumberLabel") SetDisplayedNumberLabel("");
        else fields[key].Text = "";
    }
    private double Number(string key, string label, double min, double max)
    {
        if (!numericFields[key].TryGetValue(out double value) || value < min || value > max)
            throw new InvalidOperationException(L.Format("Inspector.NumberRange", label, min, max));
        return value;
    }

    private void SetStatus(string text, bool error)
    {
        status.Text = text;
        if (error) { status.SetResourceReference(Controls.TextBlock.ForegroundProperty, "CanvasErrorText"); status.Text = "⚠ " + text; }
        else status.SetResourceReference(Controls.TextBlock.ForegroundProperty, Wpf.SystemColors.GrayTextBrushKey);
    }

    private void HandleEscape()
    {
        if (fontPicker is FontPickerControl fonts && fonts.CancelDraft()) return;
        if (CancelNumericGestures()) return;
        if (scrubSession is not null) { CancelScrub(); return; }
        CompleteEdit();
        foreach (var field in colorFields.Values) if (field.TryClosePicker()) return;
        SessionWindowCoordinator.Hide(this); Dismissed?.Invoke();
    }
    private bool CancelNumericGestures()
    {
        bool active = false;
        foreach (var field in numericFields.Values) active |= field.CancelGesture();
        active |= presentationSettings.CancelGestures();
        return active;
    }
    private bool RouteCommandKey(int key, Input.ModifierKeys modifiers, bool textInput)
    {
        if (!EditorShortcutPolicy.ShouldRoute(key,modifiers,null,localInput:textInput)) return false;
        if (!canMutate()) { SetStatus(L.Get("Inspector.BusyDraftRetained"), true); return true; }
        CompletePendingEdit();
        CommandKey?.Invoke(key); return true;
    }
    private static bool CanRouteCommandKey(int key, bool control, bool textInput) =>
        EditorShortcutPolicy.ShouldRoute(key, control ? Input.ModifierKeys.Control : Input.ModifierKeys.None, null, localInput: textInput);
    internal static bool OwnsLocalEditingKeys(Wpf.DependencyObject? source)
    {
        return EditorShortcutPolicy.OwnsLocalEditingKeys(source) || EditorShortcutPolicy.OwnsMenu(source);
    }
    private static RectD PropertyBounds(CanvasElement element) => ElementGeometry.Bounds(element, includeStroke: element.Kind is not (ElementKind.Image or ElementKind.Emoji));

    private void ShiftLocalFrame(CanvasElement source, CanvasElement edited, PointD shift)
    {
        var translation = Projective2D.FromAffine(Affine2D.Translation(shift.X, shift.Y));
        if (source.IsBillboard)
        {
            var graph = new SceneGraph(getSession().Document);
            bool withinCard = hasSharedCardContext() || graph.ScopeContainerPlacement(source.GroupId).Surface is not null;
            var world = withinCard ? source.Clone() : graph.ToWorld(source);
            var mapping = CanvasMapping.Create(withinCard ? new SceneDocument() : getSession().Document, getSession().ActiveRootCanvas);
            var placement = mapping.ElementToScreen(world).Compose(translation);
            var resized = withinCard ? edited.Clone() : graph.ToWorld(edited);
            if (!BillboardGeometry.TryEqualDepthLine(mapping, mapping.ToScreen(world.BillboardAnchor), out var depth) ||
                !BillboardGeometry.TryPlaceFromScreen(resized, mapping, depth, placement))
                throw new InvalidOperationException(L.Get("Perspective.InputOutsidePlane"));
            EditorSession.CopyPlacement(edited, withinCard ? resized : graph.ToLocal(resized, source.GroupId));
        }
        else if (source.ProjectivePlacement is { } projection) edited.ProjectivePlacement = projection.Compose(translation);
        else edited.Transform = edited.Transform.Compose(Affine2D.Translation(shift.X, shift.Y));
    }

    internal static PointD GeometricSize(CanvasElement element)
    {
        if (!element.IsBillboard&&element.ProjectivePlacement is not null)
        {
            var bounds = ElementGeometry.Bounds(element, includeStroke: false);
            return new(bounds.Width, bounds.Height);
        }
        var local = element.Kind == ElementKind.Symbol ? ElementGeometry.StrokedLocalBounds(element, false) : ElementGeometry.LocalBounds(element);
        var t = element.Transform;
        return new(local.Width * Math.Sqrt(t.M11 * t.M11 + t.M21 * t.M21), local.Height * Math.Sqrt(t.M12 * t.M12 + t.M22 * t.M22));
    }

    private static void ResizeElement(CanvasElement element, double x, double y)
    {
        if(element.Kind==ElementKind.Presentation)
        {
            PresentationFrameLayout.Resize(element, element.Clone(), x, y);
        }
        else if(element.Kind==ElementKind.Text)
        {
            using var renderer=new SceneRenderer();
            TextFrameLayout.Resize(element,element.Clone(),x,y,renderer);
        }
        else if (!element.IsBillboard&&element.ProjectivePlacement is not null)
            element.Transform = Affine2D.Around(ElementGeometry.Bounds(element, includeStroke: false).Center,
                Affine2D.Scale(x, y)).Compose(element.Transform);
        else if (ElementGeometry.IsBoxShape(element.Kind) || element.Kind==ElementKind.Emoji) ElementGeometry.ResizeShapeGeometry(element, x, y);
        else element.Transform = element.Transform.Compose(Affine2D.Around(ElementGeometry.LocalBounds(element).Center, Affine2D.Scale(x, y)));
    }

    private static double ElementAngle(CanvasElement element)
    {
        if (element.IsBillboard||element.ProjectivePlacement is null) return Angle(element.Transform);
        var mapping = ElementGeometry.LocalToPlane(element);
        var edge = mapping.TransformPoint(new(element.Width, 0)) - mapping.TransformPoint(new(0, 0));
        return Math.Atan2(edge.Y, edge.X) * 180 / Math.PI;
    }

    private void RefreshCustomSymbolChoice(CanvasElement[] selected)
    {
        bool eligible = selected.Length > 0 && selected.All(e => e.CustomSymbol is not null);
        var first = eligible ? selected[0].CustomSymbol : null;
        // Multiple saved outlines share the Custom command, even when their artwork differs.
        var preview = eligible && selected.All(e => e.CustomSymbol!.Fingerprint == first!.Fingerprint) ? first : null;
        if (eligible == (customSymbolItem is not null) && preview == customSymbolPreview) return;
        if (customSymbolItem is not null) symbolChoice.Items.Remove(customSymbolItem);
        customSymbolPreview = preview;
        customSymbolItem = eligible ? SymbolIcon.Option(SymbolKind.Custom, preview) : null;
        if (customSymbolItem is not null) symbolChoice.Items.Add(customSymbolItem);
    }

    private static double Angle(Affine2D transform) => Math.Atan2(transform.M21, transform.M11) * 180 / Math.PI;
    internal static string ElementTypeName(ElementKind kind) => kind switch
    {
        ElementKind.Freehand => ToolDisplayName.Get(EditorTool.Freehand),
        ElementKind.Highlighter => ToolDisplayName.Get(EditorTool.Highlighter),
        ElementKind.Line or ElementKind.Arrow or ElementKind.DoubleArrow => ToolDisplayName.Get(EditorTool.Line),
        ElementKind.Rectangle or ElementKind.RoundedRectangle => ToolDisplayName.Get(EditorTool.Rectangle),
        ElementKind.Ellipse => ToolDisplayName.Get(EditorTool.Ellipse),
        ElementKind.Triangle or ElementKind.Symbol => ToolDisplayName.Get(EditorTool.Symbol),
        ElementKind.Text => ToolDisplayName.Get(EditorTool.Text),
        ElementKind.Number => ToolDisplayName.Get(EditorTool.Number),
        ElementKind.Image => L.Get("Editor.ElementKind.Image"),
        ElementKind.LiveBlur => ToolDisplayName.Get(EditorTool.Blur),
        ElementKind.LivePixelate => ToolDisplayName.Get(EditorTool.Pixelate),
        ElementKind.Presentation => ToolDisplayName.Get(EditorTool.Presentation),
        ElementKind.Emoji => ToolDisplayName.Get(EditorTool.Emoji),
        _ => L.Get("Editor.ElementKind.Unknown")
    };

    internal static string ElementName(CanvasElement element)
    {
        if (!string.IsNullOrWhiteSpace(element.Name)) return element.Name;
        var type = ElementTypeName(element.Kind);
        if (element.Kind == ElementKind.Emoji) return string.IsNullOrEmpty(element.Text) ? type :
            L.Format("Inspector.TextName", type, element.Text);
        if (element.WindowSource is not null) return L.Get("WindowSource.DefaultName");
        if (element.Kind == ElementKind.Presentation)
            return L.Get(element.Presentation?.DisplayStyle switch
            {
                PresentationDisplayStyle.Keyboard => "Presentation.DisplayStyle.Keyboard",
                PresentationDisplayStyle.Keycaps => "Presentation.DisplayStyle.Keycaps",
                _ => "Presentation.DisplayStyle.Log"
            });
        if (ElementGeometry.IsLine(element.Kind))
        {
            bool startHead = ElementGeometry.ArrowStyle(element, reverse: true) != ArrowHeadStyle.None;
            bool endHead = ElementGeometry.ArrowStyle(element) != ArrowHeadStyle.None;
            bool curved = element.Style.LineArcBulge.HasValue;
            return (startHead, endHead, curved) switch
            {
                (true, true, true) => L.Get("Layers.CurvedDoubleArrow"),
                (true, true, false) => L.Get("Editor.ElementKind.DoubleArrow"),
                (false, false, true) => L.Get("Layers.Arc"),
                (false, false, false) => type,
                (_, _, true) => L.Get("Layers.CurvedArrow"),
                _ => L.Get("Editor.ElementKind.Arrow")
            };
        }
        if ((element.Kind is ElementKind.RoundedRectangle or ElementKind.Rectangle) && ElementGeometry.CornerRadius(element) > 0)
            return L.Get("Editor.ElementKind.RoundedRectangle");
        if (element.Kind == ElementKind.Ellipse)
        {
            var size = GeometricSize(element);
            return L.Get(Math.Abs(size.X - size.Y) <= Math.Max(size.X, size.Y) * 1e-6
                ? "Preset.Circle" : "Editor.ElementKind.Ellipse");
        }
        if (element.Kind is ElementKind.Symbol or ElementKind.Triangle)
        {
            var symbol = element.Kind == ElementKind.Triangle ? SymbolKind.Triangle : element.Symbol;
            return L.Get(symbol == SymbolKind.Custom ? "Symbol.CustomLayer" : "Symbol." + symbol);
        }
        if (element.Kind == ElementKind.Number)
        {
            string label = NumberSequence.Label(element);
            return L.Format("Inspector.NumberName", type, label.Length == 0 ? element.Number.ToString(CultureInfo.InvariantCulture) : label);
        }
        if (element.Kind != ElementKind.Text) return type;
        var text = element.Text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return text.Length == 0 ? type : L.Format("Inspector.TextName", type, text.Length > 18 ? text[..18] + "…" : text);
    }

}
