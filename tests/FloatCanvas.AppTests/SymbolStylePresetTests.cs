using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using FloatCanvas.App;
using FloatCanvas.Core;
using FloatCanvas.Windows;

internal static class SymbolStylePresetTests
{
    internal static void Run(Action<string, bool> check)
    {
        _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        AppTheme.Apply("light");
        string folder = Path.Combine(Path.GetTempPath(), "FloatCanvas-symbol-styles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var library = new ToolPresetLibrary(Path.Combine(folder, "presets.json"));
            var official = library.OfficialFor(EditorTool.Symbol);
            check("official symbol presets have five distinct shapes with a matching result pair in order", official.Select(p => (p.Id, p.Parameters.Symbol, p.Parameters.SymbolSize)).SequenceEqual(
                [("official.triangle", SymbolKind.Star, 72d), ("official.symbol-soft", SymbolKind.SpeechBubble, 160d),
                    ("official.symbol-filled", SymbolKind.Check, 48d), ("official.symbol-error", SymbolKind.Cross, 48d),
                    ("official.symbol-dashed", SymbolKind.LocationPin, 64d)]));
            check("official symbol presets have distinct styles and palette colors", official[0].Parameters.Style is
                { Variant: ElementAppearance.ShapeIndependent, PrimaryColor: BuiltInColors.Red, SecondaryColor: 0, StrokeWidth: 4, StrokePattern: StrokePattern.Solid } &&
                official[1].Parameters.Style is { Variant: ElementAppearance.ShapeIndependent, PrimaryColor: BuiltInColors.Blue, SecondaryColor: 0x99DCEEFF, StrokeWidth: 3, StrokePattern: StrokePattern.Solid } &&
                official[2].Parameters.Style is { Variant: ElementAppearance.ShapeUniform, PrimaryColor: BuiltInColors.Green } &&
                official[3].Parameters.Style is { Variant: ElementAppearance.ShapeUniform, PrimaryColor: BuiltInColors.Red } &&
                official[4].Parameters.Style is { Variant: ElementAppearance.ShapeUniform, PrimaryColor: BuiltInColors.Black });
            foreach (var preset in official)
            {
                var session = new EditorSession();
                var editor = new EditorController(session); editor.ApplyParameters(preset.Parameters);
                var panel = new ToolOptionsPanel(editor, library, new ColorLibrary(Path.Combine(folder, "colors.json")));
                panel.PrepareForShow();
                var gallery = (UniformGrid)typeof(ToolOptionsPanel).GetField("symbolGallery", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(panel)!;
                int index = 0;
                foreach (var symbol in SymbolGeometry.BuiltIns)
                {
                    var expected = preset.Parameters.Clone(); expected.Symbol = symbol;
                    expected.SetSymbolSize(preset.Parameters.SymbolSize);
                    gallery.Children.OfType<Button>().Single(button => Equals(button.Tag, symbol)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    check(preset.Id + " switches to " + symbol + " with one shape click while retaining the entire style", JsonSerializer.Serialize(editor.Parameters) == JsonSerializer.Serialize(expected));
                    double x = 90 + index++ * 180;
                    editor.Pointer(new(OverlayPointerKind.Down, new(x, 100), OverlayMouseButton.Left, OverlayModifiers.Control));
                    editor.Pointer(new(OverlayPointerKind.Up, new(x, 100), OverlayMouseButton.Left, OverlayModifiers.Control));
                    var inserted = session.Document.Elements.Last();
                    var bounds = ElementGeometry.Bounds(inserted, includeStroke: false);
                    check(preset.Id + " places an editable " + symbol + " at its click size and style", inserted.Kind == ElementKind.Symbol && inserted.Symbol == symbol &&
                        Math.Abs(bounds.Width - expected.DefaultWidth) < 1e-8 && Math.Abs(bounds.Height - expected.DefaultHeight) < 1e-8 &&
                        JsonSerializer.Serialize(inserted.Style) == JsonSerializer.Serialize(expected.Style));
                }
            }
            var personal = new ToolParameters { Tool = EditorTool.Symbol, Symbol = SymbolKind.Heart, Style = new() { Stroke = 0xFF123456, Fill = 0xAB654321 } };
            personal.NormalizeForCreation();
            var saved = library.Save("Personal shape", personal);
            string bytes = File.ReadAllText(Path.Combine(folder, "presets.json"));
            var reloaded = new ToolPresetLibrary(Path.Combine(folder, "presets.json")); _ = reloaded.Official;
            check("official presets preserve saved personal geometry and paint without rewriting its file", JsonSerializer.Serialize(reloaded.Apply(saved.Id)) == JsonSerializer.Serialize(personal) &&
                File.ReadAllText(Path.Combine(folder, "presets.json")) == bytes);
        }
        finally { Directory.Delete(folder, true); }
    }
}
