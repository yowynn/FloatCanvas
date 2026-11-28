using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using FloatCanvas.Core;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal sealed class ToolPreset
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public ToolParameters Parameters { get; set; } = new();
    [JsonIgnore] public bool IsOfficial { get; internal set; }
    public ToolPreset Clone() => new() { Id = Id, Name = Name, Parameters = Parameters.Clone(), IsOfficial = IsOfficial };
    public override string ToString() => Name;
}

/// <summary>Official and personal presets are complete independent tool snapshots.</summary>
internal sealed class ToolPresetLibrary
{
    internal const double StandardMarkerSize = 72;

    private sealed class State
    {
        public int Version { get; set; } = 3;
        public List<ToolPreset> Presets { get; set; } = [];
    }
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private readonly string path;
    private readonly CompatibleConfiguration compatibility;
    private List<ToolPreset> presets = [];
    private readonly PresetHistory<ToolPreset> history;
    internal Func<EditorSession>? HistorySession { get; set; }

    public ToolPresetLibrary(string? path = null)
    {
        this.path = Path.GetFullPath(path ?? Path.Combine(ApplicationPaths.ProfileDirectory, "tool-presets.json"));
        compatibility = new(this.path);
        history = new(this.path, preset => preset.Id, preset => preset.Clone(), JsonOptions);
        if (!File.Exists(this.path)) return;
        try
        {
            var state = compatibility.Read<State>(JsonOptions);
            if (state is null || state.Version is < 1 or > 3 || state.Presets is null || state.Presets.Count > 1000 ||
                state.Presets.Any(p => p is null || p.Id is not { Length: > 5 and <= 80 } || !p.Id.StartsWith("user-", StringComparison.Ordinal) ||
                    !ValidName(p.Name) || p.Parameters is null || !p.Parameters.IsValid(allowUnsupportedAppearance: true)) || state.Presets.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != state.Presets.Count)
                throw new InvalidDataException(L.Get("Preset.InvalidLibrary"));
            presets = state.Presets.Select(p => p.Clone()).ToList();
            foreach (var preset in presets) NormalizePointerPreset(preset.Parameters);
        }
        catch (JsonException ex) { throw new InvalidDataException(L.Get("Preset.InvalidLibrary"), ex); }
    }

    public IReadOnlyList<ToolPreset> Official => CreateOfficial();
    internal static ToolParameters OfficialDefault(EditorTool tool) => CreateOfficial()
        .First(preset => Family(preset.Parameters.Tool) == Family(tool)).Parameters.Clone();
    public IReadOnlyList<ToolPreset> User => presets.Where(p => p.Parameters.IsValid()).Select(p =>
    { var copy = p.Clone(); copy.Parameters.NormalizeForCreation(); return copy; }).ToArray();
    public IReadOnlyList<ToolPreset> All => Official.Concat(User).ToArray();
    internal static EditorTool Family(EditorTool tool) => tool switch
    {
        EditorTool.Arrow or EditorTool.DoubleArrow => EditorTool.Line,
        EditorTool.RoundedRectangle => EditorTool.Rectangle,
        EditorTool.Triangle => EditorTool.Symbol,
        _ => tool
    };
    public IReadOnlyList<ToolPreset> OfficialFor(EditorTool tool) => Official.Where(p => Family(p.Parameters.Tool) == Family(tool)).ToArray();
    public IReadOnlyList<ToolPreset> UserFor(EditorTool tool) => User.Where(p => Family(p.Parameters.Tool) == Family(tool)).ToArray();
    public void Move(string id, string beforeId, bool after = false)
    {
        var moving = FindUser(id); var target = FindUser(beforeId);
        if (id == beforeId || Family(moving.Parameters.Tool) != Family(target.Parameters.Tool)) return;
        var next = presets.ToList(); next.Remove(moving); next.Insert(next.IndexOf(target) + (after ? 1 : 0), moving);
        Persist(next, L.Format("PresetHistory.Move", moving.Name), id);
    }

    public ToolPreset Save(string name, ToolParameters parameters)
    {
        parameters = parameters.Clone(); parameters.NormalizeForCreation();
        NormalizePointerPreset(parameters);
        Validate(name, parameters);
        if (presets.Count >= 1000) throw new InvalidDataException(L.Get("Preset.InvalidLibrary"));
        var preset = new ToolPreset { Id = "user-" + Guid.NewGuid().ToString("N"), Name = name.Trim(), Parameters = parameters.Clone() };
        Persist(presets.Append(preset).ToList(), L.Format("PresetHistory.Create", preset.Name));
        return preset.Clone();
    }

    public ToolPreset Rename(string id, string name)
    {
        var preset = FindUser(id).Clone(); Validate(name, preset.Parameters); preset.Name = name.Trim();
        Replace(preset, L.Format("PresetHistory.Rename", preset.Name)); return preset.Clone();
    }

    public ToolPreset Update(string id, ToolParameters parameters)
    {
        parameters = parameters.Clone(); parameters.NormalizeForCreation();
        NormalizePointerPreset(parameters);
        var preset = FindUser(id).Clone(); Validate(preset.Name, parameters); preset.Parameters = parameters.Clone();
        Replace(preset, L.Format("PresetHistory.Update", preset.Name)); return preset.Clone();
    }

    public bool Delete(string id)
    {
        var preset = presets.FirstOrDefault(p => p.Id == id); if (preset is null) return false;
        Persist(presets.Where(p => p.Id != id).ToList(), L.Format("PresetHistory.Delete", preset.Name)); return true;
    }

    /// <summary>Apply every saved parameter; fields absent from older JSON use model defaults when loaded.</summary>
    public ToolParameters Apply(string id)
    {
        var parameters = (All.FirstOrDefault(p => p.Id == ResolveOfficialId(id)) ?? throw new KeyNotFoundException(id)).Parameters.Clone();
        parameters.NormalizeForCreation(); return parameters;
    }

    internal static string ResolveOfficialId(string id) => id switch
    {
        "official.dotted-line" => "official.dashed-line",
        "official.square" => "official.rectangle",
        "official.circle" => "official.ellipse",
        "official.symbol-green" => "official.triangle",
        "official.text-heading" => "official.text",
        "official.blur-fine" => "official.blur",
        "official.pixelate-fine" => "official.pixelate",
        "official.image-half" or "official.image-faint" => "official.image",
        "official.highlighter-green" or "official.highlighter-dotted" => "official.highlighter-flat-blue",
        "official.number-blue" => "official.number-outline",
        _ => id
    };

    private ToolPreset FindUser(string id) => presets.FirstOrDefault(p => p.Id == id) ?? throw new KeyNotFoundException(id);
    private void Replace(ToolPreset preset, string label) => Persist(presets.Select(p => p.Id == preset.Id ? preset : p).ToList(), label);
    private void Persist(List<ToolPreset> next, string label, string? movedId = null)
    {
        history.Execute(label, presets, next, HistorySession, () => presets, values =>
        {
            if (values.Count > 1000) throw new InvalidDataException(L.Get("Preset.InvalidLibrary"));
            compatibility.Save(new State { Presets = values }, JsonOptions); presets = values;
        }, movedId);
    }
    private static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 80;
    private static void NormalizePointerPreset(ToolParameters parameters)
    {
        if (parameters.Tool == EditorTool.PointerPresentation && parameters.PointerPresentation is { } pointer)
            pointer.Enabled = false; // The application master switch is not part of an effect recipe.
    }
    private static void Validate(string name, ToolParameters parameters)
    {
        if (!ValidName(name)) throw new ArgumentException(L.Get("Preset.InvalidName"), nameof(name));
        ArgumentNullException.ThrowIfNull(parameters);
        if (!parameters.IsValid()) throw new ArgumentException(L.Get("Preset.InvalidLibrary"), nameof(parameters));
    }

    private static IReadOnlyList<ToolPreset> CreateOfficial()
    {
        var result = new List<ToolPreset>();
        uint PaletteInk(string name) => BuiltInColors.Families.Single(family => family.Name == name).Ink;
        uint PaletteTint(uint ink) => BuiltInColors.Families.Single(family => family.Ink == ink).Tint;
        void Add(string id, string key, EditorTool tool, Action<ToolParameters>? configure = null)
        {
            var parameters = new ToolParameters { Tool = tool };
            if (tool is EditorTool.Rectangle or EditorTool.Ellipse) { parameters.DefaultWidth = parameters.DefaultHeight = 108; }
            if (tool is EditorTool.Number or EditorTool.Emoji) parameters.Style.FontSize = StandardMarkerSize;
            if (tool == EditorTool.Text) parameters.Style.FontSize = 36;
            if (tool == EditorTool.Number) parameters.Style.Background = 0xFFFFFFFF;
            if (tool == EditorTool.Highlighter) parameters.Style.StrokeWidth = 24;
            configure?.Invoke(parameters);
            parameters.NormalizeAppearance();
            if (tool == EditorTool.CaptureRegion) parameters.ConstrainAspect = false;
            result.Add(new() { Id = "official." + id, Name = L.Get("Recipe." + key), Parameters = parameters, IsOfficial = true });
        }
        // Each family starts with its standard form, followed by ready-to-use common combinations.
        // These remain complete snapshots; personal presets and legacy missing-field defaults are untouched.
        Add("freehand", "Freehand", EditorTool.Freehand, p => p.Style.StrokeWidth = 6);
        Add("freehand-fine", "FreehandFine", EditorTool.Freehand, p =>
        {
            p.Style.StrokeWidth = 2;
            p.Style.PrimaryColor = BuiltInColors.Blue;
        });
        Add("freehand-bold", "FreehandBold", EditorTool.Freehand, p =>
        {
            p.Style.StrokeWidth = 16;
            p.Style.PrimaryColor = PaletteInk("Orange");
        });
        Add("freehand-dotted", "FreehandDotted", EditorTool.Freehand, p =>
        {
            p.Style.StrokeWidth = 24;
            p.Style.StrokePattern = StrokePattern.Dotted;
            p.Style.PrimaryColor = PaletteInk("Purple");
        });
        Add("highlighter", "Highlighter", EditorTool.Highlighter);
        Add("highlighter-yellow", "HighlighterYellow", EditorTool.Highlighter, p => { p.Style.Foreground = ColorLibrary.ForegroundYellow; p.Style.StrokeWidth = 48; });
        Add("highlighter-flat-blue", "HighlighterFlatBlue", EditorTool.Highlighter, p =>
        {
            p.Style.StrokeWidth = 32;
            p.Style.HighlighterTip = HighlighterTip.Flat;
            p.Style.Foreground = ColorLibrary.ForegroundBlue;
        });
        Add("highlighter-dash-dot", "HighlighterDashDot", EditorTool.Highlighter, p =>
        {
            p.Style.PrimaryColor = BuiltInColors.Green;
            p.Style.StrokeWidth = 16;
            p.Style.HighlighterTip = HighlighterTip.Round;
            p.Style.StrokePattern = StrokePattern.DashDot;
        });
        void Line(string id, string label, uint color, double width, ArrowHeadStyle start, ArrowHeadStyle end,
            StrokePattern pattern = StrokePattern.Solid, double? bulge = null) =>
            Add(id, label, EditorTool.Line,
                p =>
                {
                    p.Style.PrimaryColor = color;
                    p.Style.StrokeWidth = width;
                    p.Style.StartArrowHead = start;
                    p.Style.EndArrowHead = end;
                    p.Style.StrokePattern = pattern;
                    p.Style.LineArcBulge = bulge;
                });
        Line("line", "Line", BuiltInColors.Red, 4, ArrowHeadStyle.None, ArrowHeadStyle.None);
        Line("arrow", "Arrow", BuiltInColors.Blue, 6, ArrowHeadStyle.None, ArrowHeadStyle.FilledTriangle);
        Line("arc-arrow", "ArcArrow", PaletteInk("Purple"),
            4, ArrowHeadStyle.None, ArrowHeadStyle.Open, bulge: ElementGeometry.DefaultLineArcBulge);
        Line("double-arrow", "DoubleArrow", BuiltInColors.Green, 3, ArrowHeadStyle.Open, ArrowHeadStyle.Open);
        Line("dashed-line", "DashedLine", PaletteInk("Black"),
            2, ArrowHeadStyle.None, ArrowHeadStyle.None, StrokePattern.Dashed);
        const uint highlightFill = 0x66000000 | (BuiltInColors.PaleYellow & 0x00FFFFFF);
        Add("rectangle", "Rectangle", EditorTool.Rectangle, p => p.CornerRadius = 0);
        Add("rounded-rectangle", "RoundedRectangle", EditorTool.Rectangle, p =>
        {
            p.CornerRadius = 12;
            p.DefaultWidth = 144;
            p.DefaultHeight = 96;
            p.Style.PrimaryColor = BuiltInColors.Blue;
        });
        Add("rectangle-soft", "RectangleSoft", EditorTool.Rectangle, p =>
        {
            p.CornerRadius = 0;
            p.Style.PrimaryColor = PaletteInk("Orange");
            p.Style.SecondaryColor = highlightFill;
            p.Style.StrokeWidth = 3;
        });
        Add("rectangle-dashed", "RectangleDashed", EditorTool.Rectangle, p =>
        {
            p.CornerRadius = 0;
            p.Style.PrimaryColor = PaletteInk("Black");
            p.Style.StrokeWidth = 2;
            p.Style.StrokePattern = StrokePattern.Dashed;
        });
        Add("rectangle-filled", "RectangleFilled", EditorTool.Rectangle, p =>
        {
            p.CornerRadius = 0;
            p.DefaultWidth = 144;
            p.DefaultHeight = 96;
            p.Style.PrimaryColor = PaletteInk("Black");
            p.Style.SecondaryColor = 0xFFE4E4E4;
            p.Style.Variant = ElementAppearance.ShapeUniform;
        });
        Add("ellipse", "Circle", EditorTool.Ellipse);
        Add("circle-outline", "CircleOutline", EditorTool.Ellipse, p =>
        {
            p.ConstrainAspect = true;
            p.Style.PrimaryColor = BuiltInColors.Blue;
        });
        Add("circle-soft", "CircleSoft", EditorTool.Ellipse, p =>
        {
            p.DefaultWidth = 144;
            p.DefaultHeight = 96;
            p.Style.PrimaryColor = PaletteInk("Orange");
            p.Style.SecondaryColor = highlightFill;
            p.Style.StrokeWidth = 2;
        });
        Add("circle-filled", "CircleFilled", EditorTool.Ellipse, p =>
        {
            p.DefaultWidth = p.DefaultHeight = 36;
            p.ConstrainAspect = true;
            p.Style.PrimaryColor = BuiltInColors.Green;
            p.Style.SecondaryColor = 0xFFDCEFE5;
            p.Style.Variant = ElementAppearance.ShapeUniform;
        });
        Add("triangle", "SymbolOutline", EditorTool.Symbol, p =>
        {
            p.Symbol = SymbolKind.Star;
            p.SetSymbolSize(72);
        });
        Add("symbol-soft", "SymbolCallout", EditorTool.Symbol, p =>
        {
            p.Symbol = SymbolKind.SpeechBubble;
            p.SetSymbolSize(160);
            p.Style.PrimaryColor = BuiltInColors.Blue;
            p.Style.SecondaryColor = 0x99000000 | (PaletteTint(BuiltInColors.Blue) & 0x00FFFFFF);
            p.Style.StrokeWidth = 3;
        });
        const double resultMarkSize = 48;
        Add("symbol-filled", "SymbolDone", EditorTool.Symbol, p =>
        {
            p.Symbol = SymbolKind.Check;
            p.SetSymbolSize(resultMarkSize);
            p.Style.Variant = ElementAppearance.ShapeUniform;
            p.Style.PrimaryColor = BuiltInColors.Green;
            p.Style.SecondaryColor = PaletteTint(BuiltInColors.Green);
        });
        Add("symbol-error", "SymbolError", EditorTool.Symbol, p =>
        {
            p.Symbol = SymbolKind.Cross;
            p.SetSymbolSize(resultMarkSize);
            p.Style.Variant = ElementAppearance.ShapeUniform;
            p.Style.PrimaryColor = BuiltInColors.Red;
            p.Style.SecondaryColor = BuiltInColors.PaleRed;
        });
        Add("symbol-dashed", "SymbolLocation", EditorTool.Symbol, p =>
        {
            p.Symbol = SymbolKind.LocationPin;
            p.SetSymbolSize(64);
            p.Style.Variant = ElementAppearance.ShapeUniform;
            p.Style.PrimaryColor = BuiltInColors.Black;
            p.Style.StrokeWidth = 3;
        });
        Add("text", "Text", EditorTool.Text);
        Add("text-body", "TextBody", EditorTool.Text, p => { p.Style.Foreground = 0xFF252525; p.Style.FontSize = 24; });
        Add("text-label", "TextLabel", EditorTool.Text, p => { p.Style.Foreground = 0xFF2383E2; p.Style.FontSize = 28; p.Style.TextAlignment = TextAlignment.Center; });
        Add("text-outlined", "TextOutlined", EditorTool.Text, p =>
        { p.Style.PrimaryColor = 0xFFFFFFFF; ElementAppearance.SetVariant(p.Style, ElementKind.Text, ElementAppearance.TextOutline); });
        Add("text-tag", "TextTag", EditorTool.Text, p =>
        { p.Style.Variant = ElementAppearance.TextLabel; p.Style.PrimaryColor = BuiltInColors.Blue; p.Style.FontSize = 28; });
        // Keep the released slot IDs so saved selections still point to the same level.
        Add("number", "NumberLevelOne", EditorTool.Number);
        Add("number-outline", "NumberLevelTwo", EditorTool.Number, p =>
        {
            p.Style.FontSize = 64;
            p.Style.PrimaryColor = BuiltInColors.Blue;
            p.Numbering = new() { Format = NumberFormat.LowerLatin };
        });
        Add("number-compact", "NumberLevelThree", EditorTool.Number, p =>
        {
            p.Style.FontSize = 56;
            p.Style.PrimaryColor = BuiltInColors.Green;
            p.Numbering = new() { Format = NumberFormat.LowerRoman };
        });
        Add("eraser", "Eraser", EditorTool.Eraser);
        Add("eraser-trim", "EraserTrim", EditorTool.Eraser, p =>
            p.Eraser = new(Local: true, Size: 12, Hardness: 100, Flow: 100));
        Add("eraser-fade", "EraserFade", EditorTool.Eraser, p =>
            p.Eraser = new(Local: true, Size: 80, Hardness: 0, Flow: 20));
        Add("eraser-restore", "EraserRestore", EditorTool.Eraser, p =>
            p.Eraser = new(Local: true, Restore: true, Size: 32, Hardness: 75, Flow: 100));
        Add("blur", "Blur", EditorTool.Blur);
        Add("blur-strong", "BlurStrong", EditorTool.Blur, p => p.EffectStrength = 24);
        Add("pixelate", "Pixelate", EditorTool.Pixelate);
        Add("pixelate-strong", "PixelateStrong", EditorTool.Pixelate, p => p.EffectStrength = 24);
        Add("select", "Select", EditorTool.Select);
        Add("image", "Image", EditorTool.Image);
        Add("crop", "Crop", EditorTool.Crop);
        Add("crop-square", "CropSquare", EditorTool.Crop, p => p.ConstrainAspect = true);
        Add("capture", "Capture", EditorTool.CaptureRegion);
        Add("capture-ellipse", "CaptureEllipse", EditorTool.CaptureRegion, p => p.CaptureShape = CaptureShape.Ellipse);
        Add("capture-annotated", "CaptureAnnotated", EditorTool.CaptureRegion, p => p.CaptureSource = CaptureSource.BackgroundAndCanvas);
        Add("capture-bordered", "CaptureBordered", EditorTool.CaptureRegion, p => p.CaptureBorderWidth = 4);
        Add("capture-lasso", "CaptureLasso", EditorTool.CaptureRegion, p => p.CaptureShape = CaptureShape.FreehandLasso);
        Add("capture-polygon", "CapturePolygon", EditorTool.CaptureRegion, p => p.CaptureShape = CaptureShape.PolygonLasso);
        Add("emoji", "Emoji", EditorTool.Emoji);
        Add("emoji-thumb", "EmojiLook", EditorTool.Emoji, p => { p.Emoji = "👀"; p.Style.FontSize = 48; });
        Add("emoji-tip", "EmojiTip", EditorTool.Emoji, p => { p.Emoji = "💡"; p.Style.FontSize = 64; });
        Add("emoji-warning", "EmojiWarning", EditorTool.Emoji, p => p.Emoji = "⚠️");
        Add("emoji-check", "EmojiCelebrate", EditorTool.Emoji, p =>
        {
            p.Emoji = "🥳";
            p.Style.FontSize = 400;
            p.Style.EmojiOutlineWidth = 18;
            p.Style.PrimaryColor = 0xFFFFFFFF;
        });
        Add("stamp", "Stamp", EditorTool.Stamp);
        const uint keyboardBackground = 0xDD000000 | (BuiltInColors.Black & 0x00FFFFFF);
        Add("presentation-keys", "PresentationKeys", EditorTool.Presentation, p =>
        {
            p.DefaultWidth = 360; p.DefaultHeight = 120; p.Style.Foreground = 0xFFFFFFFF; p.Style.Background = keyboardBackground; p.Style.FontSize = 22;
            p.Presentation = new() { KeyDisplay = PresentationKeyDisplayMode.ShortcutChords, RecentChordLimit = 2, KeyHoldMilliseconds = 1500 };
        });
        Add("presentation-keycaps", "PresentationKeycaps", EditorTool.Presentation, p =>
        {
            p.DefaultWidth = 360; p.DefaultHeight = 100; p.Style.Foreground = 0xFFFFFFFF; p.Style.Background = keyboardBackground; p.Style.FontSize = 22;
            p.Presentation = new() { DisplayStyle = PresentationDisplayStyle.Keycaps, KeyDisplay = PresentationKeyDisplayMode.AllPhysicalKeys,
                RecentChordLimit = 3, KeyHoldMilliseconds = 1200 };
        });
        Add("presentation-keyboard", "PresentationKeyboard", EditorTool.Presentation, p =>
        {
            p.DefaultWidth = 760; p.DefaultHeight = 260; p.Style.Foreground = 0xFFFFFFFF; p.Style.Background = keyboardBackground; p.Style.FontSize = 18;
            p.Presentation = new() { DisplayStyle = PresentationDisplayStyle.Keyboard, KeyDisplay = PresentationKeyDisplayMode.AllPhysicalKeys, KeyPanelMaximumWidth = 760 };
        });
        void Pointer(string id, string label, bool cursor, bool clicks, bool trail, double clickRadius = 24, double clickDuration = 450) =>
            Add("presentation-pointer-" + id, label, EditorTool.PointerPresentation, p =>
            {
                p.PointerPresentation = new()
                {
                    CursorEnabled = cursor, ClicksEnabled = clicks, TrailEnabled = trail,
                    CursorColor = 0x4D000000 | (BuiltInColors.Yellow & 0x00FFFFFF),
                    TrailColor = 0xE6000000 | (BuiltInColors.Blue & 0x00FFFFFF),
                    TrailMilliseconds = 600,
                    LeftClick = new() { Color = BuiltInColors.Yellow, RadiusPixels = clickRadius, DurationMilliseconds = clickDuration },
                    RightClick = new() { Color = BuiltInColors.Blue, RadiusPixels = clickRadius, DurationMilliseconds = clickDuration },
                    MiddleClick = new() { Color = PaletteInk("Purple"), RadiusPixels = clickRadius, DurationMilliseconds = clickDuration }
                };
            });
        Pointer("halo", "PresentationPointerHalo", cursor: true, clicks: true, trail: false);
        Pointer("clicks", "PresentationPointerClicks", cursor: false, clicks: true, trail: false, clickRadius: 30, clickDuration: 600);
        Pointer("trail", "PresentationPointerTrail", cursor: true, clicks: false, trail: true);
        return result;
    }
}
