using FloatCanvas.Core;
using FloatCanvas.Rendering;
using FloatCanvas.Windows;

namespace FloatCanvas.App;

internal static class CapturedDesktopPixels
{
    internal static RectD RelativeBounds(this PixelBounds bounds, PointD origin, double scale = 1) =>
        new((bounds.Left - origin.X) * scale, (bounds.Top - origin.Y) * scale, bounds.Width * scale, bounds.Height * scale);

    internal static DesktopBackdrop CreateBackdrop(this CapturedDesktop desktop, PointD origin, double scale = 1) =>
        desktop.HasEncodedPixels
            ? DesktopBackdrop.FromEncoded(desktop.Bounds.RelativeBounds(origin, scale), desktop.PngBytes)
            : new(desktop.Tiles.Select(tile => new DesktopBackdrop.Tile(tile.Bounds.RelativeBounds(origin, scale), tile.Image)), ownsTiles: false);

    internal static IReadOnlyList<PixelBounds> DisplayBounds(this CapturedDesktop desktop) =>
        desktop.HasEncodedPixels ? [desktop.Bounds] : desktop.Tiles.Select(tile => tile.Bounds).ToArray();

    internal static PixelBounds DesktopSelectionBounds(CaptureSelection selection, PointD origin)
    {
        var bounds = selection.Bounds;
        if (selection.Points.Count > 0)
        {
            double left = selection.Points.Min(point => point.X), top = selection.Points.Min(point => point.Y);
            bounds = new(left, top, selection.Points.Max(point => point.X) - left, selection.Points.Max(point => point.Y) - top);
        }
        int x = checked((int)Math.Floor(bounds.Left + origin.X));
        int y = checked((int)Math.Floor(bounds.Top + origin.Y));
        return new(x, y, checked((int)Math.Ceiling(bounds.Right + origin.X) - x),
            checked((int)Math.Ceiling(bounds.Bottom + origin.Y) - y));
    }
}
