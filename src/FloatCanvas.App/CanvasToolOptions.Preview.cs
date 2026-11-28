using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal sealed partial class CanvasToolOptions
{
    private static readonly Geometry DepthPriorityGlyph = CreateDepthPriorityGlyph();
    private readonly StackPanel headerActions = new() { Orientation = Orientation.Horizontal };
    private readonly CaptionModeSwitch depthPriorityOcclusion = new(DepthIcon);
    private readonly ToolbarOpacitySlider guideOpacity = new()
    {
        Width = AppWindowChrome.CaptionActionWidth(2), Height = AppWindowChrome.CaptionButtonSize,
        Margin = AppWindowChrome.CaptionActionMargin
    };
    private bool depthPreview, previewAllowed = true;

    private void InitializePreviewControls()
    {
        headerActions.Children.Add(depthPriorityOcclusion); headerActions.Children.Add(guideOpacity);
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(headerActions, true);
        depthPriorityOcclusion.Click += (_, _) =>
        {
            if (!refreshing && current.Projection.Enabled && previewAllowed)
                DepthPriorityOcclusionChanged?.Invoke(!depthPreview);
        };
        AutomationProperties.SetName(guideOpacity, L.Get("Canvas.GuideOpacity"));
        guideOpacity.ValueChanged += (_, _) =>
        {
            UpdateOpacityDescription();
            if (!refreshing) GuideOpacityChanged?.Invoke(guideOpacity.Value);
        };
        guideOpacity.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || !guideOpacity.IsPointerInteracting) return;
            guideOpacity.CancelPointerGesture(); e.Handled = true;
        };
        UpdateOpacityDescription(); SynchronizeDepthSwitch();
    }

    internal void RefreshPreviewControls(bool depth, double opacity, bool allowed = true)
    {
        depthPreview = depth; previewAllowed = allowed;
        SynchronizeDepthSwitch(); RefreshGuideOpacity(opacity);
    }

    internal void RefreshGuideOpacity(double opacity)
    {
        if (guideOpacity.IsPointerInteracting) return;
        bool wasRefreshing = refreshing; refreshing = true;
        try { guideOpacity.Value = Math.Clamp(opacity, 0, 1); UpdateOpacityDescription(); }
        finally { refreshing = wasRefreshing; }
    }

    private void SynchronizeDepthSwitch() => depthPriorityOcclusion.Synchronize(!depthPreview,
        current.Projection.Enabled && previewAllowed, L.Get("Canvas.OcclusionMode"),
        L.Get(depthPreview ? "Canvas.DepthPriorityOcclusion" : "Canvas.LayerOcclusion"),
        L.Get(depthPreview ? "Canvas.SwitchLayerOcclusion" : "Canvas.SwitchDepthOcclusion"),
        L.Get(!current.Projection.Enabled ? "Canvas.DepthRequiresPerspective" : "GroupCanvas.SwitchUnavailable"));

    private void UpdateOpacityDescription()
    {
        string value = L.Get("Canvas.GuideOpacity") + $" · {guideOpacity.Value:P0}";
        guideOpacity.ToolTip = value + "\n" + L.Get("Canvas.GuideOpacityHint");
        AutomationProperties.SetItemStatus(guideOpacity, value);
        AutomationProperties.SetHelpText(guideOpacity, L.Get("Canvas.GuideOpacityHint"));
    }

    private static FrameworkElement DepthIcon(bool layers, string foreground)
    {
        if (!layers)
        {
            var silhouette = new System.Windows.Shapes.Path { Data = DepthPriorityGlyph };
            silhouette.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, foreground);
            var artwork = new Canvas { Width = 24, Height = 24, Children = { silhouette } };
            return new Viewbox { Width = 16, Height = 16, IsHitTestVisible = false, Child = artwork };
        }

        var icon = CommandGlyphs.Create("M1,5 L8,1 L15,5 L8,9 Z M1,8 L8,12 L15,8 M1,11 L8,15 L15,11");
        icon.Width = icon.Height = 16;
        var path = ((Canvas)((Viewbox)icon).Child).Children.OfType<System.Windows.Shapes.Path>().Single();
        path.StrokeThickness = 1.3; path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, foreground);
        return icon;
    }

    private static Geometry CreateDepthPriorityGlyph()
    {
        var near = new RectangleGeometry(new Rect(4.5, 7.5, 8.5, 10.2), 1.4, 1.4);
        var far = new RectangleGeometry(new Rect(11.5, 3.5, 6.5, 8), 1.2, 1.2);
        var floor = Geometry.Parse("M6.2,14 H17.8 L21.2,20.2 H2.8 Z");
        var ink = new Pen(Brushes.Black, 2) { LineJoin = PenLineJoin.Round };
        var clearance = new Pen(Brushes.Black, 5) { LineJoin = PenLineJoin.Round };

        // Cut a transparent gap around each nearer object before coloring the glyph.
        Geometry Mask(Geometry shape) =>
            new CombinedGeometry(GeometryCombineMode.Union, shape, shape.GetWidenedPathGeometry(clearance));

        var nearMask = Mask(near);
        var bothMasks = new CombinedGeometry(GeometryCombineMode.Union, nearMask, Mask(far));
        var glyph = new GeometryGroup
        {
            FillRule = FillRule.Nonzero,
            Children =
            {
                new CombinedGeometry(GeometryCombineMode.Exclude, floor.GetWidenedPathGeometry(ink), bothMasks),
                new CombinedGeometry(GeometryCombineMode.Exclude, far.GetWidenedPathGeometry(ink), nearMask),
                near.GetWidenedPathGeometry(ink)
            }
        };
        glyph.Freeze();
        return glyph;
    }
}
