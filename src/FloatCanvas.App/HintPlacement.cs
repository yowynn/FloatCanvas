using System.Globalization;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace FloatCanvas.App;

/// <summary>Placement shared by WPF hover hints, overlay hints and color copy receipts.</summary>
public sealed class HintPlacement : IValueConverter
{
    // WPF Popup passes screen-pixel sizes to its custom placement callback and adds
    // the returned offset to the target's screen origin. Bind to the actual tooltip
    // owner, including when WPF creates the ToolTip for a plain string.
    public object? Convert(object value, System.Type targetType, object parameter, CultureInfo culture) =>
        value is FrameworkElement target ? new CustomPopupPlacementCallback((size, _, _) =>
        {
            if (PresentationSource.FromVisual(target) is null) return [];
            var offset = OnScreen(target, size) - target.PointToScreen(new Point());
            return [new CustomPopupPlacement(new Point(offset.X, offset.Y), PopupPrimaryAxis.None)];
        }) : null;

    public object ConvertBack(object value, System.Type targetType, object parameter, CultureInfo culture) =>
        throw new System.NotSupportedException();

    internal static Point OnScreen(FrameworkElement target, Size pixels)
    {
        var bounds = new Rect(target.PointToScreen(new Point()), target.PointToScreen(new Point(target.ActualWidth, target.ActualHeight)));
        var center = new System.Drawing.Point((int)(bounds.Left + bounds.Width / 2), (int)(bounds.Top + bounds.Height / 2));
        var work = Forms.Screen.FromPoint(center).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(target);
        return Choose(bounds, pixels, new Rect(work.Left, work.Top, work.Width, work.Height), dpi);
    }

    internal static Point Choose(Rect target, Size size, Rect work, DpiScale dpi)
    {
        // Slide along the current side before considering a lower-priority side.
        double x = System.Math.Clamp(target.Left, work.Left, System.Math.Max(work.Left, work.Right - size.Width));
        double y = System.Math.Clamp(target.Top, work.Top, System.Math.Max(work.Top, work.Bottom - size.Height));
        double gapX = 4 * dpi.DpiScaleX, gapY = 4 * dpi.DpiScaleY;
        return OverlayPopupPlacement.Place([
            new(x, target.Top - gapY - size.Height),
            new(target.Left - gapX - size.Width, y),
            new(x, target.Bottom + gapY),
            new(target.Right + gapX, y)
        ], size, work, default);
    }
}
