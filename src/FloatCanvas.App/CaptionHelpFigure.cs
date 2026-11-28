using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace FloatCanvas.App;

internal static class CaptionHelpFigure
{
    internal static FrameworkElement? Create(string key, string description)
    {
        // Every illustration is local vector artwork and uses the active palette.
        (string Outline, string Highlight) art = key switch
        {
            "layers" => ("M62,8 H186 V22 H62 Z M76,33 H186 V47 H76 Z M90,58 H186 V72 H90 Z M69,22 V40 H76 M83,47 V65 H90",
                "M241,58 H292 V72 H241 Z M236,65 H211 Q201,65 201,55 V48 Q201,40 193,40 H187 M193,35 L187,40 L193,45"),
            "canvas" => ("M88,18 L248,8 L267,66 L69,70 Z M82,36 L254,27 M76,53 L260,46 M139,15 L134,69 M193,12 L200,67",
                "M84,14 H92 V22 H84 Z M244,4 H252 V12 H244 Z M263,62 H271 V70 H263 Z M65,66 H73 V74 H65 Z M158,39 H178 M168,29 V49 M98,60 H114 M106,52 V68"),
            "stamps" => ("M87,11 H143 Q148,11 148,16 V62 Q148,67 143,67 H87 Q82,67 82,62 V16 Q82,11 87,11 Z M177,11 H233 Q238,11 238,16 V62 Q238,67 233,67 H177 Q172,67 172,62 V16 Q172,11 177,11 Z",
                "M102,27 H130 V51 H102 Z M146,7 L154,15 M154,7 L146,15 M151,39 H168 M161,34 L168,39 L161,44"),
            "resources" => ("M47,20 H81 L93,32 V56 H47 Z M81,20 V32 H93 M212,7 H263 V29 H212 Z M212,48 H263 V70 H212 Z",
                "M99,38 H147 M147,38 V18 H208 M147,38 V59 H208 M202,13 L208,18 L202,23 M202,54 L208,59 L202,64"),
            "calibration" => ("M31,20 L152,11 L167,66 H15 Z M26,35 L157,28 M20,50 L162,46 M70,17 L65,66 M110,14 L116,66 M201,20 L296,11 L311,66 H185 Z M196,35 L301,28 M190,50 L306,46 M233,17 L225,66 M262,14 L271,66",
                "M31,20 L152,11 L167,66 H15 Z M211,26 L286,20 L297,58 L201,59 Z"),
            _ => default
        };
        if (art.Outline is null) return null;
        var diagram = new Canvas { Width = 336, Height = 80, IsHitTestVisible = false };
        AddPath(art.Outline, "CanvasMuted", 1.35);
        AddPath(art.Highlight, "CanvasAccent", 2);
        var panel = new DockPanel { Margin = new Thickness(8, 6, 8, 7) };
        var label = new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new(2, 4, 2, 0) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "CanvasMuted");
        DockPanel.SetDock(label, Dock.Bottom);
        panel.Children.Add(label);
        panel.Children.Add(new Viewbox { Child = diagram, Height = 72, StretchDirection = StretchDirection.DownOnly });
        var card = new RoundedSurfaceBorder { CornerRadius = new(6), BorderThickness = new(1), Child = panel };
        card.SetResourceReference(Border.BackgroundProperty, "CanvasInput");
        card.SetResourceReference(Border.BorderBrushProperty, "CanvasBorder");
        AutomationProperties.SetName(card, description);
        return card;

        void AddPath(string geometry, string brush, double width)
        {
            var path = new Path { Data = Geometry.Parse(geometry), StrokeThickness = width, StrokeLineJoin = PenLineJoin.Round };
            path.SetResourceReference(Shape.StrokeProperty, brush);
            diagram.Children.Add(path);
        }
    }
}
