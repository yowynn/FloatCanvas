using System.Windows;
using System.Windows.Controls;

namespace FloatCanvas.App;

/// <summary>Content edges shared by framed windows and popup panels, excluding the 1 DIP window border.</summary>
internal static class WindowLayout
{
    internal const double ContentInset = 12;
    // Matches the ScrollBar style in AppTheme; do not reserve the OS scrollbar metric.
    internal const double ScrollBarWidth = 12;
    internal static Thickness ContentMargin(double top = ContentInset, double bottom = ContentInset)
        => new(ContentInset, top, ContentInset, bottom);

    internal static void ConfigureStatusText(TextBlock status, Thickness margin)
    {
        status.Margin = margin;
        status.SetResourceReference(TextBlock.ForegroundProperty, "CanvasMuted");
        var style = new Style(typeof(TextBlock));
        var empty = new Trigger { Property = TextBlock.TextProperty, Value = "" };
        empty.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed));
        style.Triggers.Add(empty);
        status.Style = style;
    }
}
