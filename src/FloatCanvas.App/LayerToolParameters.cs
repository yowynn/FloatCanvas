using FloatCanvas.Core;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal static class LayerToolParameters
{
    internal static EditorTool? Target(ElementKind kind) => kind switch
    {
        ElementKind.Freehand => EditorTool.Freehand,
        ElementKind.Highlighter => EditorTool.Highlighter,
        ElementKind.Line or ElementKind.Arrow or ElementKind.DoubleArrow => EditorTool.Line,
        ElementKind.Rectangle or ElementKind.RoundedRectangle => EditorTool.Rectangle,
        ElementKind.Ellipse => EditorTool.Ellipse,
        ElementKind.Symbol or ElementKind.Triangle => EditorTool.Symbol,
        ElementKind.Text => EditorTool.Text,
        ElementKind.Number => EditorTool.Number,
        ElementKind.Emoji => EditorTool.Emoji,
        ElementKind.Presentation => EditorTool.Presentation,
        ElementKind.LiveBlur => EditorTool.Blur,
        ElementKind.LivePixelate => EditorTool.Pixelate,
        _ => null
    };

    // Merge only fields supplied by this layer. A number label, for example,
    // cannot reconstruct the tool's sequence table or its next counter value.
    internal static ToolParameters Extract(CanvasElement layer, ToolParameters working)
    {
        var tool = Target(layer.Kind);
        if (tool is null || tool != ToolPresetLibrary.Family(working.Tool))
            throw new ArgumentException(nameof(layer));
        var next = working.Clone();
        var source = layer.Style;
        var style = next.Style;
        if (ElementGeometry.IsLiveEffect(layer.Kind))
        {
            next.EffectStrength = layer.Effects.FirstOrDefault()?.Amount ?? 12;
            next.ConstrainAspect = ElementGeometry.PreservesAspect(layer);
        }
        else
        {
            style.Variant = source.Variant;
            style.PrimaryColor = source.PrimaryColor;
            style.SecondaryColor = source.SecondaryColor;
            style.AdditionalColors = new(source.AdditionalColors, StringComparer.Ordinal);
        }
        if (ElementGeometry.IsBoxShape(layer.Kind) || ElementGeometry.IsLine(layer.Kind) ||
            layer.Kind is ElementKind.Freehand or ElementKind.Highlighter)
        {
            style.StrokeWidth = source.StrokeWidth;
            style.StrokePattern = source.StrokePattern;
        }
        if (ElementGeometry.IsLine(layer.Kind))
        {
            style.LineArcBulge = source.LineArcBulge;
            style.LineArcOffset = source.LineArcOffset;
            style.ArrowHeadSize = source.ArrowHeadSize;
            style.ArrowHeadStyle = source.ArrowHeadStyle;
            // Older layers encode their implicit heads in the layer kind.
            bool sameKind = next.Tool == EditorTool.Line && layer.Kind == ElementKind.Line;
            style.StartArrowHead = sameKind ? source.StartArrowHead : ElementGeometry.ArrowStyle(layer, reverse: true);
            style.EndArrowHead = sameKind ? source.EndArrowHead : ElementGeometry.ArrowStyle(layer);
        }
        if (ElementGeometry.IsBoxShape(layer.Kind))
        {
            var size = InspectorWindow.GeometricSize(layer);
            next.DefaultWidth = Math.Max(1, size.X);
            next.DefaultHeight = Math.Max(1, size.Y);
            next.ConstrainAspect = ElementGeometry.PreservesAspect(layer);
        }
        switch (tool)
        {
            case EditorTool.Rectangle:
                next.CornerRadius = layer.CornerRadius ?? ElementGeometry.CornerRadius(layer);
                break;
            case EditorTool.Symbol:
                next.Symbol = layer.Kind == ElementKind.Triangle ? SymbolKind.Triangle : layer.Symbol;
                if (layer.CustomSymbol is not null) next.CustomSymbol = layer.CustomSymbol;
                break;
            case EditorTool.Highlighter:
                style.HighlighterTip = source.HighlighterTip;
                style.HighlighterTipAngle = source.HighlighterTipAngle;
                style.HighlighterInkContrast = source.HighlighterInkContrast;
                break;
            case EditorTool.Text:
                style.FontSize = source.FontSize;
                style.FontFamily = source.FontFamily;
                style.TextAlignment = source.TextAlignment;
                style.TextOutlineWidth = source.TextOutlineWidth;
                style.HasTextOutlineColor = source.HasTextOutlineColor;
                break;
            case EditorTool.Number:
            case EditorTool.Emoji:
                var size = InspectorWindow.GeometricSize(layer);
                style.FontSize = Math.Max(size.X, size.Y);
                if (tool == EditorTool.Number)
                {
                    style.FontFamily = source.FontFamily;
                    next.NumberTextSizeMode = layer.NumberTextSizeMode;
                    var settings = (next.Numbering ?? NumberSequenceSettings.Default) with { Format = layer.NumberFormat };
                    next.Numbering = settings == NumberSequenceSettings.Default ? null : settings;
                }
                else
                {
                    next.Emoji = layer.Text;
                    style.EmojiFontId = source.EmojiFontId;
                    style.EmojiOutlineWidth = source.EmojiOutlineWidth;
                }
                break;
            case EditorTool.Presentation:
                style.FontSize = source.FontSize;
                style.FontFamily = source.FontFamily;
                next.Presentation = layer.Presentation?.Clone() ?? new();
                break;
        }
        next.NormalizeForCreation();
        if (!next.IsValid()) throw new ArgumentException(L.Get("LayerTool.OutOfRange"));
        return next;
    }
}
