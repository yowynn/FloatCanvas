using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FloatCanvas.App;
using FloatCanvas.Core;
using FloatCanvas.Rendering;
using FloatCanvas.Storage;
using FloatCanvas.Windows;
using SkiaSharp;
using L = FloatCanvas.Localization.AppText;

/// <summary>Public recipe ordering, useful appearance and one-step opt-ins through the production models.</summary>
internal static class OfficialPresetDesignTests
{
    private static readonly Dictionary<EditorTool, string> FirstIds = new()
    {
        [EditorTool.Select] = "select", [EditorTool.Freehand] = "freehand", [EditorTool.Highlighter] = "highlighter",
        [EditorTool.Line] = "line", [EditorTool.Rectangle] = "rectangle", [EditorTool.Ellipse] = "ellipse",
        [EditorTool.Text] = "text", [EditorTool.Number] = "number", [EditorTool.Image] = "image",
        [EditorTool.Eraser] = "eraser", [EditorTool.Crop] = "crop", [EditorTool.Blur] = "blur",
        [EditorTool.Pixelate] = "pixelate", [EditorTool.CaptureRegion] = "capture", [EditorTool.Symbol] = "triangle",
        [EditorTool.Emoji] = "emoji", [EditorTool.Stamp] = "stamp", [EditorTool.Presentation] = "presentation-keys",
        [EditorTool.PointerPresentation] = "presentation-pointer-halo"
    };

    internal static void Run(Action<string, bool> check, string? output = null)
    {
        _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        AppTheme.Apply("light");
        string folder = Path.Combine(Path.GetTempPath(), "FloatCanvas-official-design-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string preference = L.Preference;
        try
        {
            var library = new ToolPresetLibrary(Path.Combine(folder, "tools.json"));
            var canvas = new CanvasPresetLibrary(Path.Combine(folder, "canvas.json"));
            Ordering(library, check);
            Appearance(library, check);
            Shapes(library, check);
            Emoji(library, check, output);
            Palette(library, canvas, check);
            CropAspect(library, check);
            CanvasOptIns(canvas, check);
            PreservePersonalFiles(folder, check);
            foreach (string language in new[] { "zh-CN", "en" })
            {
                L.Initialize(language);
                foreach (var group in library.Official.GroupBy(p => ToolPresetLibrary.Family(p.Parameters.Tool)))
                    check(language + " " + group.Key + " names distinguish every official recipe", group.All(p => !string.IsNullOrWhiteSpace(p.Name)) &&
                        group.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() == group.Count());
                check(language + " canvas names distinguish every official recipe", canvas.Official.Select(p => p.Name).Distinct().Count() == canvas.Official.Count);
                if (output is not null) Export(output, language, library, canvas);
            }
            L.Initialize("zh-CN"); var chinese = library.Official.ToDictionary(p => p.Id, p => p.Name);
            var chineseCanvas = canvas.Official.ToDictionary(p => p.Id, p => p.Name);
            L.Initialize("en");
            check("all official tool names follow the current interface language", library.Official.All(p => chinese[p.Id] != p.Name));
            check("all official canvas names follow the current interface language", canvas.Official.All(p => chineseCanvas[p.Id] != p.Name));
        }
        finally { L.Initialize(preference); Directory.Delete(folder, true); }
    }

    private static void Ordering(ToolPresetLibrary library, Action<string, bool> check)
    {
        var official = library.Official;
        check("official preset IDs are unique and cover every executable non-canvas tool family", official.Select(p => p.Id).Distinct().Count() == official.Count &&
            official.Select(p => ToolPresetLibrary.Family(p.Parameters.Tool)).Distinct().Order().SequenceEqual(FirstIds.Keys.Order()));
        foreach (var (tool, id) in FirstIds)
        {
            var first = library.OfficialFor(tool).First();
            check(tool + " starts with its standard recipe", first.Id == "official." + id && first.Parameters.Style.Foreground == (tool == EditorTool.Presentation ? 0xFFFFFFFF : ColorLibrary.ForegroundRed));
        }
        check("the ellipse standard has equal default dimensions and allows free proportions", library.OfficialFor(EditorTool.Ellipse).First().Parameters is
            { ConstrainAspect: false, DefaultWidth: 108, DefaultHeight: 108 } && library.Apply("official.circle") is { ConstrainAspect: false, DefaultWidth: 108, DefaultHeight: 108 });
        check("tools without adjustable appearance have one useful standard each", new[] { EditorTool.Select, EditorTool.Eraser, EditorTool.Stamp }
            .All(tool => library.OfficialFor(tool).Count == 1));
    }

    private static void Appearance(ToolPresetLibrary library, Action<string, bool> check)
    {
        var lines = library.OfficialFor(EditorTool.Line);
        check("official lines list the standard, pointing, curved, double and reference styles in order",
            lines.Select(preset => preset.Id).SequenceEqual(
                ["official.line", "official.arrow", "official.arc-arrow", "official.double-arrow", "official.dashed-line"]));
        check("the line recipes have independent palette colors, widths, paths and ends",
            lines.Count == 5 &&
            lines[0].Parameters.Style is { PrimaryColor: BuiltInColors.Red, StrokeWidth: 4, StrokePattern: StrokePattern.Solid,
                StartArrowHead: ArrowHeadStyle.None, EndArrowHead: ArrowHeadStyle.None, LineArcBulge: null } &&
            lines[1].Parameters.Style is { PrimaryColor: BuiltInColors.Blue, StrokeWidth: 6, StrokePattern: StrokePattern.Solid,
                StartArrowHead: ArrowHeadStyle.None, EndArrowHead: ArrowHeadStyle.FilledTriangle, LineArcBulge: null } &&
            lines[2].Parameters.Style is { PrimaryColor: 0xFF9065B0, StrokeWidth: 4, StrokePattern: StrokePattern.Solid,
                StartArrowHead: ArrowHeadStyle.None, EndArrowHead: ArrowHeadStyle.Open, LineArcBulge: ElementGeometry.DefaultLineArcBulge } &&
            lines[3].Parameters.Style is { PrimaryColor: BuiltInColors.Green, StrokeWidth: 3, StrokePattern: StrokePattern.Solid,
                StartArrowHead: ArrowHeadStyle.Open, EndArrowHead: ArrowHeadStyle.Open, LineArcBulge: null } &&
            lines[4].Parameters.Style is { PrimaryColor: 0xFF252525, StrokeWidth: 2, StrokePattern: StrokePattern.Dashed,
                StartArrowHead: ArrowHeadStyle.None, EndArrowHead: ArrowHeadStyle.None, LineArcBulge: null });
        var brushes = library.OfficialFor(EditorTool.Freehand);
        check("the four pens keep their geometry and use red, blue, orange and purple",
            brushes.Select(preset => preset.Parameters.Style.PrimaryColor).SequenceEqual(
                new uint[] { BuiltInColors.Red, BuiltInColors.Blue, 0xFFD9730D, 0xFF9065B0 }) &&
            brushes.Select(preset => preset.Parameters.Style.StrokeWidth).SequenceEqual(new double[] { 6, 2, 16, 24 }) &&
            brushes.Select(preset => preset.Parameters.Style.StrokePattern).SequenceEqual(
                [StrokePattern.Solid, StrokePattern.Solid, StrokePattern.Solid, StrokePattern.Dotted]));
        var highlighters = library.OfficialFor(EditorTool.Highlighter);
        check("the original three highlighters keep their positions and solid strokes",
            highlighters.Take(3).Select(preset => preset.Id).SequenceEqual(
                ["official.highlighter", "official.highlighter-yellow", "official.highlighter-flat-blue"]) &&
            highlighters.Take(3).All(preset => preset.Parameters.Style.StrokePattern == StrokePattern.Solid));
        check("the third official highlighter uses the palette blue and a vertical flat tip at its original width",
            highlighters[2].Parameters.Style is { StrokeWidth: 32, Foreground: ColorLibrary.ForegroundBlue,
                HighlighterTip: HighlighterTip.Flat, HighlighterTipAngle: 0 });
        check("the previous third highlighter preset IDs resolve to the blue flat tip",
            new[] { "official.highlighter-green", "official.highlighter-dotted" }
                .All(id => ToolPresetLibrary.ResolveOfficialId(id) == highlighters[2].Id));
        check("the fourth highlighter is a green 16 px round dash-dot preset",
            highlighters.Count == 4 && highlighters[3].Id == "official.highlighter-dash-dot" &&
            highlighters[3].Parameters.Style is { PrimaryColor: BuiltInColors.Green, StrokeWidth: 16,
                HighlighterTip: HighlighterTip.Round, StrokePattern: StrokePattern.DashDot });
        DashDotHighlighter(library.Apply("official.highlighter-dash-dot"), check);
        foreach (var preset in library.Official)
        {
            var p = library.Apply(preset.Id);
            string snapshot = JsonSerializer.Serialize(p);
            check(preset.Id + " is a valid complete independent definition", p.IsValid() && snapshot == JsonSerializer.Serialize(preset.Parameters));
            bool painted = p.Tool is EditorTool.Freehand or EditorTool.Highlighter or EditorTool.Line or EditorTool.Rectangle or EditorTool.Ellipse or EditorTool.Symbol or EditorTool.Text or EditorTool.Number;
            check(preset.Id + " keeps visible paint and useful opt-in values", p.Style.Opacity > 0 && (!painted || (p.Style.Stroke >> 24) > 0 && p.Style.StrokeWidth > 0) &&
                p.EffectStrength > 0 && (p.Tool != EditorTool.CaptureRegion || (p.Style.PrimaryColor >> 24) > 0) && p.Style.ArrowHeadSize >= 0);
            if (p.Tool is EditorTool.CaptureRegion or EditorTool.Emoji)
                check(preset.Id + " renders visible preview pixels through the actual icon", VisibleIcon(ToolParameterIcon.Create(p, 32)));
            var dirty = new ToolParameters { Tool = EditorTool.Number, NumberStart = 91, NumberStep = 7,
                Style = new() { Stroke = 0, Fill = 0, StrokeWidth = 0, Opacity = .1, FontSize = 11 }, EffectStrength = 99,
                CaptureBorderWidth = 0, DefaultWidth = 7, DefaultHeight = 9, ConstrainAspect = true };
            var controller = new EditorController(new EditorSession()); controller.ApplyParameters(dirty); controller.ApplyParameters(p);
            var expected = new EditorController(new EditorSession()); expected.ApplyParameters(preset.Parameters);
            check(preset.Id + " replaces unrelated tool state through the editor", JsonSerializer.Serialize(controller.Parameters) == JsonSerializer.Serialize(expected.Parameters));
            p.Style.Stroke = 0; p.Style.Fill = 0; p.EffectStrength = 999;
            check(preset.Id + " cannot mutate the next official application", JsonSerializer.Serialize(library.Apply(preset.Id)) == snapshot);
        }
        check("common drawing recipes are distinct usable property combinations", library.Apply("official.freehand-fine").Style.StrokeWidth < library.Apply("official.freehand-bold").Style.StrokeWidth &&
            library.Apply("official.freehand-dotted").Style.StrokePattern == StrokePattern.Dotted && library.Apply("official.highlighter-yellow").Style.Stroke != ColorLibrary.ForegroundRed);
        check("common content recipes retain functional variations without tool opacity", library.Apply("official.image-half").Style.Opacity == 1 && library.OfficialFor(EditorTool.Image).Count == 1 && library.Apply("official.crop-square").ConstrainAspect &&
            library.Apply("official.capture-annotated").CaptureSource == CaptureSource.BackgroundAndCanvas && library.Apply("official.capture-bordered").CaptureBorderWidth > 0 &&
            library.Apply("official.blur-fine").EffectStrength < library.Apply("official.blur-strong").EffectStrength);
        foreach (var preset in library.OfficialFor(EditorTool.CaptureRegion).Where(p => p.Parameters.CaptureBorderWidth == 0))
        {
            var p = preset.Parameters.Clone(); p.CaptureBorderWidth = 4;
            check(preset.Id + " enables a visible screenshot border with one width change", p.IsValid() && (p.Style.PrimaryColor >> 24) != 0);
        }
        foreach (var preset in library.OfficialFor(EditorTool.Line).Where(p => p.Parameters.Style.EndArrowHead == ArrowHeadStyle.None))
        {
            var p = preset.Parameters.Clone(); p.Style.EndArrowHead = ArrowHeadStyle.FilledTriangle;
            check(preset.Id + " enables an arrowhead with one choice and automatic size", p.IsValid() && p.Style.ArrowHeadSize == 0 && Math.Max(10, p.Style.StrokeWidth * 4) > 0);
        }
    }

    private static void Shapes(ToolPresetLibrary library, Action<string, bool> check)
    {
        check("rectangle recipes are ordered from standard annotation to solid backing", library.OfficialFor(EditorTool.Rectangle).Select(p => p.Id).SequenceEqual(
            ["official.rectangle", "official.rounded-rectangle", "official.rectangle-soft", "official.rectangle-dashed", "official.rectangle-filled"]));
        check("ellipse recipes start with the free standard and end with the solid dot", library.OfficialFor(EditorTool.Ellipse).Select(p => p.Id).SequenceEqual(
            ["official.ellipse", "official.circle-outline", "official.circle-soft", "official.circle-filled"]));

        const uint orange = 0xFFD9730D, yellowFill = 0x66FFF2BB, darkGray = 0xFF252525;
        (string Id, uint Color, uint? Fill, double Stroke, StrokePattern Pattern, string Variant, double? Radius, bool Locked, double Width, double Height)[] recipes =
        [
            ("rectangle", BuiltInColors.Red, 0, 4, StrokePattern.Solid, ElementAppearance.ShapeIndependent, 0, false, 108, 108),
            ("rounded-rectangle", BuiltInColors.Blue, 0, 4, StrokePattern.Solid, ElementAppearance.ShapeIndependent, 12, false, 144, 96),
            ("rectangle-soft", orange, yellowFill, 3, StrokePattern.Solid, ElementAppearance.ShapeIndependent, 0, false, 108, 108),
            ("rectangle-dashed", darkGray, 0, 2, StrokePattern.Dashed, ElementAppearance.ShapeIndependent, 0, false, 108, 108),
            ("rectangle-filled", darkGray, null, 4, StrokePattern.Solid, ElementAppearance.ShapeUniform, 0, false, 144, 96),
            ("ellipse", BuiltInColors.Red, 0, 4, StrokePattern.Solid, ElementAppearance.ShapeIndependent, null, false, 108, 108),
            ("circle-outline", BuiltInColors.Blue, 0, 4, StrokePattern.Solid, ElementAppearance.ShapeIndependent, null, true, 108, 108),
            ("circle-soft", orange, yellowFill, 2, StrokePattern.Solid, ElementAppearance.ShapeIndependent, null, false, 144, 96),
            ("circle-filled", BuiltInColors.Green, null, 4, StrokePattern.Solid, ElementAppearance.ShapeUniform, null, true, 36, 36)
        ];
        foreach (var recipe in recipes)
        {
            var preset = library.Apply("official." + recipe.Id);
            var style = preset.Style;
            check(recipe.Id + " specifies the intended official shape appearance", style.PrimaryColor == recipe.Color &&
                (recipe.Fill is null || style.SecondaryColor == recipe.Fill) && style.StrokeWidth == recipe.Stroke &&
                style.StrokePattern == recipe.Pattern && style.Variant == recipe.Variant && preset.CornerRadius == recipe.Radius);
            check(recipe.Id + " renders visible gallery artwork", VisibleIcon(ToolPresetGallery.CreatePreview(preset, true)));

            var session = new EditorSession(new SceneDocument { Viewport = new(0, 0, 600, 400) });
            var controller = new EditorController(session);
            controller.ApplyParameters(preset);
            controller.Pointer(new(OverlayPointerKind.Down, new(100, 100), OverlayMouseButton.Left, OverlayModifiers.None));
            controller.Pointer(new(OverlayPointerKind.Up, new(100, 100), OverlayMouseButton.Left, OverlayModifiers.None));
            var clicked = session.Document.Elements.Single();
            check(recipe.Id + " places the expected size and aspect lock on click", clicked.Width == recipe.Width &&
                clicked.Height == recipe.Height && ElementGeometry.PreservesAspect(clicked) == recipe.Locked);

            controller.Pointer(new(OverlayPointerKind.Down, new(300, 100), OverlayMouseButton.Left, OverlayModifiers.None));
            controller.Pointer(new(OverlayPointerKind.Move, new(460, 180), OverlayMouseButton.Left, OverlayModifiers.None));
            controller.Pointer(new(OverlayPointerKind.Up, new(460, 180), OverlayMouseButton.Left, OverlayModifiers.None));
            var dragged = session.Document.Elements.Last();
            check(recipe.Id + " drag follows the preset aspect lock", session.Document.Elements.Count == 2 &&
                (recipe.Locked ? dragged.Width == dragged.Height : dragged.Width == 160 && dragged.Height == 80));
        }
    }

    private static void Emoji(ToolPresetLibrary library, Action<string, bool> check, string? output)
    {
        var official = library.OfficialFor(EditorTool.Emoji);
        check("the five emoji recipes use the intended ordered glyphs and click sizes", official.Select(p => (p.Parameters.Emoji, p.Parameters.Style.FontSize))
            .SequenceEqual([("😀", 72d), ("👀", 48d), ("💡", 64d), ("⚠️", 72d), ("🥳", 400d)]));
        foreach (var recipe in official)
        {
            var preset = library.Apply(recipe.Id);
            var session = new EditorSession(new SceneDocument { Viewport = new(0, 0, 480, 480) });
            var controller = new EditorController(session);
            controller.ApplyParameters(preset);
            var position = new OverlayPoint(240, 240);
            controller.Pointer(new(OverlayPointerKind.Down, position, OverlayMouseButton.Left, OverlayModifiers.None));
            controller.Pointer(new(OverlayPointerKind.Up, position, OverlayMouseButton.Left, OverlayModifiers.None));
            var element = session.Document.Elements.Single();
            check(recipe.Id + " uses a catalog glyph and the Windows style at the authored click size", EmojiCatalog.TryFind(preset.Emoji, out _) &&
                preset.Style.EmojiFontId == EmojiFontIds.SystemSegoe && element.Kind == ElementKind.Emoji && element.Text == preset.Emoji &&
                element.Style.EmojiFontId == EmojiFontIds.SystemSegoe && element.Width == preset.Style.FontSize && element.Height == preset.Style.FontSize);
            if (recipe.Id != "official.emoji-check")
            {
                check(recipe.Id + " uses the original unoutlined artwork", element.Style.EmojiOutlineWidth == 0);
                continue;
            }
            check("the celebration sticker is created with an opaque white 18 px outside border",
                element.Style.EmojiOutlineWidth == 18 && element.Style.PrimaryColor == 0xFFFFFFFF);
            if (output is not null)
            {
                using var renderer = new SceneRenderer();
                session.Document.Canvas.BackgroundColor = 0xFF465666;
                Directory.CreateDirectory(output);
                File.WriteAllBytes(Path.Combine(output,"celebration-sticker.png"), renderer.ExportPng(session.Document,session.Assets));
            }
        }
    }

    private static void DashDotHighlighter(ToolParameters preset, Action<string, bool> check)
    {
        var session = new EditorSession(new SceneDocument { Viewport = new(0, 0, 148, 96) });
        var controller = new EditorController(session);
        controller.ApplyParameters(preset);
        controller.Pointer(new(OverlayPointerKind.Down, new(24, 48), OverlayMouseButton.Left, OverlayModifiers.None));
        controller.Pointer(new(OverlayPointerKind.Move, new(124, 48), OverlayMouseButton.Left, OverlayModifiers.None));
        controller.Pointer(new(OverlayPointerKind.Up, new(124, 48), OverlayMouseButton.Left, OverlayModifiers.None));
        using var renderer = new SceneRenderer();
        using var bitmap = SKBitmap.Decode(renderer.ExportPng(session.Document, session.Assets, true));
        check("a 100 px drag with the new highlighter renders a green dash, gap, and round dot",
            bitmap.GetPixel(42, 48).Alpha > 0 && bitmap.GetPixel(72, 48).Alpha == 0 &&
            bitmap.GetPixel(88, 48).Alpha > 0 && bitmap.GetPixel(104, 48).Alpha == 0 &&
            bitmap.GetPixel(88, 48).Green > bitmap.GetPixel(88, 48).Red);
        check("the new preset also has visible gallery artwork", VisibleIcon(ToolPresetGallery.CreatePreview(preset, true)));
    }

    private static void Palette(ToolPresetLibrary tools, CanvasPresetLibrary canvases, Action<string, bool> check)
    {
        var palette = new[] { ColorRole.Foreground, ColorRole.Background }.SelectMany(ColorLibrary.Palette)
            .Select(color => color.Value & 0x00FFFFFF).ToHashSet();
        bool IsPaletteColor(uint color) => (color >> 24) == 0 || palette.Contains(color & 0x00FFFFFF);
        foreach (var recipe in tools.Official)
        {
            var preset = tools.Apply(recipe.Id);
            var style = preset.Style;
            check(recipe.Id + " uses palette RGB for configured style colors", IsPaletteColor(style.PrimaryColor) &&
                IsPaletteColor(style.SecondaryColor) && style.AdditionalColors.Values.All(IsPaletteColor));
            if (preset.PointerPresentation is { } pointer)
            {
                check(recipe.Id + " uses palette RGB for every pointer effect", new[] { pointer.CursorColor, pointer.TrailColor,
                    pointer.LeftClick.Color, pointer.RightClick.Color, pointer.MiddleClick.Color }.All(IsPaletteColor));
                check(recipe.Id + " uses a 30 percent yellow halo, blue trail, and yellow blue purple click rings",
                    pointer is { CursorColor: 0x4DCB912F, TrailColor: 0xE62383E2, LeftClick.Color: BuiltInColors.Yellow,
                        RightClick.Color: BuiltInColors.Blue, MiddleClick.Color: 0xFF9065B0 });
            }
            if (preset.Tool == EditorTool.Presentation)
                check(recipe.Id + " uses white over the original keyboard background alpha", style.PrimaryColor == 0xFFFFFFFF && style.SecondaryColor == 0xDD252525);
        }
        foreach (var recipe in canvases.Official)
            check(recipe.Id + " uses palette RGB for background and grid", IsPaletteColor(recipe.Parameters.BackgroundColor) && IsPaletteColor(recipe.Parameters.GridColor));
        var graph = canvases.Official.Single(recipe => recipe.Id == "official.canvas-graph").Parameters;
        check("diagram grid uses white with a light blue grid at 48 px", graph.BackgroundColor == 0xFFFFFFFF && graph.FlatCellSize == 48 && graph.GridColor == (0x40000000 | (BuiltInColors.Blue & 0x00FFFFFF)));
    }

    private static void CanvasOptIns(CanvasPresetLibrary library, Action<string, bool> check)
    {
        var viewport = new RectD(0, 0, 320, 240);
        check("canvas starts with the classic transparent standard", library.Official.First().Id == "official.canvas-transparent" && library.Official.First().Parameters.BackgroundColor == 0);
        var standard = library.Official[0].Parameters;
        check("the standard overlay has no texture, grid or perspective", standard.Texture is null && !standard.GridVisible && !standard.ProjectionEnabled);
        foreach (var (id, kind, scale) in new[] { ("blackboard",CanvasTextureKind.Pastel,1d), ("notes",CanvasTextureKind.Ruled,1d), ("storyboard",CanvasTextureKind.Storyboard,1.5) })
        {
            var applied = library.Apply("official.canvas-" + id, new(), viewport, viewport);
            check(id + " uses its natural full-opacity tiled material without a second grid", !applied.Grid.Visible && !applied.Projection.Enabled &&
                applied.Texture is { Enabled:true, Opacity:1, Fit:CanvasTextureFit.Tile, TintWithBaseColor:false } tex && tex.Kind == kind && tex.Scale == scale);
        }
        foreach (var reference in new[] { viewport, new RectD(-1920,130,1920,1080), new RectD(100,30,450,800) })
        {
            var ground = library.Apply("official.canvas-perspective", new(), reference, reference);
            var q = ground.Projection.Quad;
            check("the stage projects an editable ground on the chosen reference display " + reference, ground.BackgroundColor == 0 &&
                ground.Texture is null && ground.Grid.Visible && ground.Projection.Enabled && q.All(reference.Contains) &&
                q[0].Y < q[3].Y && q[0].DistanceTo(q[1]) < q[3].DistanceTo(q[2]) && ground.Projection.Matrix.M32 != 0);
        }
        foreach (var preset in library.Official)
        {
            var p = preset.Parameters;
            check(preset.Id + " keeps valid visible grid parameters while disabled", p.IsValid && p.GridWidth > 0 && p.Columns > 0 && p.Rows > 0 && (p.GridColor >> 24) != 0 &&
                (p.GridVisible || p.GridColor == ColorLibrary.ForegroundRed));
            var current = new CanvasSettings { BackgroundColor = 0xFF123456, Grid = new() { Visible = true, Color = 0, Width = 8 } };
            string before = JsonSerializer.Serialize(current);
            var applied = library.Apply(preset.Id, current, viewport, viewport);
            check(preset.Id + " applies its whole canvas recipe and leaves the source unchanged", applied.BackgroundColor == p.BackgroundColor && applied.Grid.Color == p.GridColor &&
                applied.Grid.Visible == p.GridVisible && applied.Grid.Width == p.GridWidth && applied.Grid.Pattern == p.GridPattern && JsonSerializer.Serialize(current) == before);
            if (!applied.Grid.Visible)
            {
                byte[] hidden = Render(applied, viewport);
                applied.Grid.Visible = true;
                check(preset.Id + " reveals grid pixels by toggling visibility only", !hidden.SequenceEqual(Render(applied, viewport)));
            }
            applied.Projection.Enabled = true;
            SceneValidation.Validate(new SceneDocument { Canvas = applied, Viewport = viewport });
            check(preset.Id + " enables perspective with one toggle and a valid reference", applied.Projection.Quad.Count == 4 &&
                applied.Projection.CellSize > 0 && CanvasCalibration.IsValidProjection(applied.Projection.Matrix));
        }
    }

    private static void CropAspect(ToolPresetLibrary library, Action<string, bool> check)
    {
        foreach (string id in new[] { "official.crop", "official.crop-square" })
        {
            var image = new CanvasElement { Kind = ElementKind.Image, AssetId = new string('a', 64), Width = 200, Height = 140,
                Transform = Affine2D.Translation(20, 20) };
            var session = new EditorSession(new SceneDocument { Viewport = new(0, 0, 400, 300), Elements = [image] });
            session.SetSelection([image.Id]);
            var controller = new EditorController(session); controller.ApplyParameters(library.Apply(id));
            foreach (var (kind, point) in new[] { (OverlayPointerKind.Down, new OverlayPoint(40, 40)),
                (OverlayPointerKind.Move, new OverlayPoint(120, 80)), (OverlayPointerKind.Up, new OverlayPoint(120, 80)) })
                controller.Pointer(new(kind, point, OverlayMouseButton.Left, OverlayModifiers.Control));
            var cropped = session.Document.Elements.Single();
            check(id + " uses its advertised aspect constraint in an actual crop gesture", session.UndoCount == 1 &&
                (id == "official.crop-square" ? cropped.Width == cropped.Height : cropped.Width == 80 && cropped.Height == 40));
        }
    }

    private static byte[] Render(CanvasSettings settings, RectD viewport)
    {
        using var bitmap = new SKBitmap((int)viewport.Width, (int)viewport.Height); using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent); using var renderer = new SceneRenderer();
        renderer.Draw(canvas, new SceneDocument { Canvas = settings, Viewport = viewport }, new AssetLibrary());
        return bitmap.Bytes;
    }

    private static bool VisibleIcon(UIElement icon)
    {
        var root = new Border { Child = icon, Width = 40, Height = 40, Padding = new(4) };
        root.Measure(new Size(40, 40)); root.Arrange(new Rect(0, 0, 40, 40)); root.UpdateLayout();
        var bitmap = new RenderTargetBitmap(40, 40, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
        var pixels = new byte[40 * 40 * 4]; bitmap.CopyPixels(pixels, 40 * 4, 0);
        return Enumerable.Range(0, 40 * 40).Count(i => pixels[i * 4 + 3] != 0) > 20;
    }

    private static void PreservePersonalFiles(string folder, Action<string, bool> check)
    {
        string toolPath = Path.Combine(folder, "legacy-personal-tools.json"), canvasPath = Path.Combine(folder, "legacy-personal-canvas.json");
        const string tools = "{\"Version\":1,\"Presets\":[{\"Id\":\"user-example\",\"Name\":\"User example\",\"Parameters\":{\"Tool\":1,\"Style\":{\"Stroke\":4294116870,\"Fill\":0,\"StrokeWidth\":27.651}}}]}";
        const string canvases = "{\"Version\":1,\"Presets\":[{\"Id\":\"user-canvas\",\"Name\":\"My canvas\",\"Parameters\":{\"GridVisible\":false,\"GridColor\":0}}]}";
        File.WriteAllText(toolPath, tools); File.WriteAllText(canvasPath, canvases);
        var toolLibrary = new ToolPresetLibrary(toolPath); var canvasLibrary = new CanvasPresetLibrary(canvasPath);
        _ = toolLibrary.Official; _ = canvasLibrary.Official;
        check("reading official recipes leaves older personal files and explicit values untouched", File.ReadAllText(toolPath) == tools && File.ReadAllText(canvasPath) == canvases &&
            toolLibrary.User.Single().Parameters.Style.StrokeWidth == 27.651 && toolLibrary.User.Single().Parameters.Style.Stroke == 4294116870 &&
            canvasLibrary.User.Single().Parameters.GridColor == 0 && !canvasLibrary.User.Single().Parameters.GridVisible);
    }

    private static void Export(string output, string language, ToolPresetLibrary tools, CanvasPresetLibrary canvases)
    {
        Directory.CreateDirectory(output);
        var groups = tools.Official.GroupBy(p => ToolPresetLibrary.Family(p.Parameters.Tool)).Select(group => new
        {
            Tool = group.Key.ToString(), Name = ToolDisplayName.Get(group.Key), Presets = group.Select((p, i) => new
            { p.Id, p.Name, Category = i == 0 ? "standard" : "common", p.Parameters }).ToArray()
        }).ToArray();
        File.WriteAllText(Path.Combine(output, "official-presets-" + language + ".json"), JsonSerializer.Serialize(new
        {
            Language = language, Tools = groups, Canvas = canvases.Official.Select((p, i) => new
            { p.Id, p.Name, Category = i == 0 ? "standard" : "common", p.Parameters })
        }, new JsonSerializerOptions { WriteIndented = true }));
        var root = new StackPanel { Width = 1200, Background = Brushes.White };
        foreach (var group in tools.Official.GroupBy(p => ToolPresetLibrary.Family(p.Parameters.Tool)))
        {
            root.Children.Add(new TextBlock { Text = ToolDisplayName.Get(group.Key), FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new(12, 10, 12, 6), Foreground = Brushes.Black });
            var row = new WrapPanel { Width = 1200 };
            foreach (var preset in group) row.Children.Add(PreviewTile(preset.Name, ToolParameterIcon.Create(preset.Parameters, 32)));
            root.Children.Add(row);
        }
        root.Children.Add(new TextBlock { Text = ToolDisplayName.Get(EditorTool.Canvas), FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new(12, 10, 12, 6), Foreground = Brushes.Black });
        var canvasRow = new WrapPanel { Width = 1200 };
        foreach (var preset in canvases.Official)
        {
            canvasRow.Children.Add(PreviewTile(preset.Name, new CanvasParameterIcon(preset.Parameters, 32)));
            if (language != "zh-CN") continue;
            var viewport = new RectD(0,0,960,540);
            var scene = new SceneDocument { Viewport = viewport, Canvas = canvases.Apply(preset.Id, new(), viewport, viewport) };
            using var renderer = new SceneRenderer();
            File.WriteAllBytes(Path.Combine(output, preset.Id + ".png"), renderer.ExportPng(scene, new AssetLibrary()));
        }
        root.Children.Add(canvasRow);
        root.Measure(new Size(1200, double.PositiveInfinity)); root.Arrange(new Rect(root.DesiredSize)); root.UpdateLayout();
        var bitmap = new RenderTargetBitmap(1200, (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(output, "official-presets-" + language + ".png")); encoder.Save(stream);
    }

    private static Border PreviewTile(string name, UIElement icon)
    {
        var body = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        body.Children.Add(icon); body.Children.Add(new TextBlock { Text = name, FontSize = 12, Foreground = Brushes.Black, TextAlignment = System.Windows.TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap, Margin = new(4, 5, 4, 0), MaxWidth = 184 });
        return new Border { Child = body, Width = 200, Height = 78, Padding = new(4), BorderBrush = Brushes.LightGray, BorderThickness = new(0, 0, 0, 1) };
    }
}
