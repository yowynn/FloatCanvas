using System.Windows;
using System.Windows.Media;
using FloatCanvas.Core;

namespace FloatCanvas.App;

/// <summary>A four-by-four canvas sample; perspective changes its frame, not its calibration.</summary>
internal sealed class CanvasParameterIcon : FrameworkElement
{
    private static readonly DependencyProperty LightProperty = DependencyProperty.Register("Light", typeof(Brush), typeof(CanvasParameterIcon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty DarkProperty = DependencyProperty.Register("Dark", typeof(Brush), typeof(CanvasParameterIcon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty EdgeProperty = DependencyProperty.Register("Edge", typeof(Brush), typeof(CanvasParameterIcon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private readonly Geometry[] cells;
    private readonly Geometry outline, grid;
    private readonly Brush background;
    private readonly Brush? textureBrush;
    private readonly double backgroundOpacity;
    private readonly Pen? gridPen;

    internal CanvasParameterIcon(CanvasPresetParameters parameters, double size = 24, string? texturePath = null, AssetLibrary? assets = null)
    {
        Width = Height = size; IsHitTestVisible = false;
        SetResourceReference(LightProperty, "CanvasInput"); SetResourceReference(DarkProperty, "CanvasBorder"); SetResourceReference(EdgeProperty, "CanvasMuted");
        Point Map(double x, double y) => new(.5 + (parameters.ProjectionEnabled ? 3.5 * (1 - y) : 0) + x * (23 - (parameters.ProjectionEnabled ? 7 * (1 - y) : 0)), .5 + y * 23);
        Geometry Polygon(double left, double top, double right, double bottom)
        {
            var shape = new StreamGeometry();
            using (var context = shape.Open()) { context.BeginFigure(Map(left, top), true, true); context.LineTo(Map(right, top), true, false); context.LineTo(Map(right, bottom), true, false); context.LineTo(Map(left, bottom), true, false); }
            shape.Freeze(); return shape;
        }
        cells = Enumerable.Range(0, 16).Select(i => Polygon((i % 4) / 4d, (i / 4) / 4d, (i % 4 + 1) / 4d, (i / 4 + 1) / 4d)).ToArray();
        outline = Polygon(0, 0, 1, 1);
        var lines = new StreamGeometry();
        using (var context = lines.Open())
            for (int i = 1; i < 4; i++)
            {
                AddLine(context, Map(i / 4d, 0), Map(i / 4d, 1));
                AddLine(context, Map(0, i / 4d), Map(1, i / 4d));
            }
        lines.Freeze(); grid = lines;
        backgroundOpacity = parameters.Texture is { Enabled:true } texture ? texture.Opacity : 1;
        background = new SolidColorBrush(ColorValue(parameters.BackgroundColor)); background.Freeze();
        textureBrush = CanvasTexturePreview.Brush(parameters.Texture, CanvasTexturePreview.Get(parameters.Texture, assets, texturePath), parameters.BackgroundColor);
        if (parameters.GridVisible)
        {
            gridPen = new Pen(new SolidColorBrush(ColorValue(parameters.GridColor)), Math.Min(2, parameters.GridWidth))
            { DashStyle = parameters.GridPattern switch
                {
                    StrokePattern.Dashed => DashStyles.Dash,
                    StrokePattern.Dotted => DashStyles.Dot,
                    _ => DashStyles.Solid
                } };
            gridPen.Freeze();
        }

        void AddLine(StreamGeometryContext context, Point start, Point end)
        {
            if (parameters.GridPattern != StrokePattern.DashDot)
            {
                context.BeginFigure(start, false, false);
                context.LineTo(end, true, false);
                return;
            }
            // Keep the glyph legible in a 16-DIP toolbar button.
            var delta = end - start;
            double length = delta.Length;
            var unit = delta / length;
            for (double offset = 0; offset < length; offset += 12.5)
            {
                context.BeginFigure(start + unit * offset, false, false);
                context.LineTo(start + unit * Math.Min(length, offset + 6), true, false);
                if (offset + 8.5 >= length) continue;
                context.BeginFigure(start + unit * (offset + 8.5), false, false);
                context.LineTo(start + unit * Math.Min(length, offset + 10), true, false);
            }
        }
    }

    protected override void OnRender(DrawingContext drawing)
    {
        drawing.PushTransform(new ScaleTransform(ActualWidth / 24, ActualHeight / 24));
        for (int i = 0; i < cells.Length; i++) drawing.DrawGeometry((Brush)GetValue((i % 4 + i / 4) % 2 == 0 ? LightProperty : DarkProperty), null, cells[i]);
        drawing.PushOpacity(backgroundOpacity);
        drawing.DrawGeometry(background, null, outline);
        if (textureBrush is not null) drawing.DrawGeometry(textureBrush, null, outline);
        drawing.Pop();
        if (gridPen is not null) drawing.DrawGeometry(null, gridPen, grid);
        drawing.DrawGeometry(null, new Pen((Brush)GetValue(EdgeProperty), .75), outline);
        drawing.Pop();
    }

    private static Color ColorValue(uint color) => Color.FromArgb((byte)(color >> 24), (byte)(color >> 16), (byte)(color >> 8), (byte)color);
}
