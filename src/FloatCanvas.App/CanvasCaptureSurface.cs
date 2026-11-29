using System.Windows;
using System.Windows.Input;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using L = FloatCanvas.Localization.AppText;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FloatCanvas.Core;
using FloatCanvas.Windows;

namespace FloatCanvas.App;

/// <summary>The selection lives in projected artwork coordinates. The camera maps it to monitor pixels.</summary>
internal sealed class CanvasCaptureSurface : FrameworkElement
{
    private readonly PixelBounds screen;
    private readonly bool editable;
    private readonly CanvasCaptureArtwork artwork;
    private static readonly Brush Checker = CreateChecker();
    private static readonly Brush Scrim = new SolidColorBrush(Color.FromArgb(132, 0, 0, 0));
    private BitmapSource? preview;
    private RectD previewArea, original;
    private PointD start;
    private CanvasViewTransform startingCamera;
    private (int X, int Y)? handle;
    private MouseButton? drag;
    private bool redraw, stopped;
    internal Task PendingPreview { get; private set; } = Task.CompletedTask;
    internal CanvasViewTransform Camera { get; private set; }
    internal RectD Selection { get; private set; }
    internal RectD VisibleArea => Camera.Matrix.Inverse().TransformBounds(new(0, 0, screen.Width, screen.Height));
    internal event Action? Changed;
    internal event Action<string>? Failed;

    internal CanvasCaptureSurface(PixelBounds screen, CanvasViewTransform camera, bool editable, CanvasCaptureArtwork artwork)
    {
        this.screen = screen; Camera = camera; this.editable = editable; this.artwork = artwork;
        if (!editable) Selection = VisibleArea;
        AutomationProperties.SetName(this, L.Get("ViewCapture.Selection"));
        AutomationProperties.SetHelpText(this, L.Get("ViewCapture.Keys"));
        KeyboardNavigation.SetIsTabStop(this, true);
        Focusable = true; ClipToBounds = true;
        Cursor = editable ? Cursors.Cross : Cursors.Arrow;
        Loaded += (_, _) => RefreshPreview();
        LostMouseCapture += (_, _) => drag = null;
    }

    internal void Stop() { stopped = true; if (IsMouseCaptured) ReleaseMouseCapture(); }

    private void RefreshPreview()
    {
        redraw = true;
        if (PendingPreview.IsCompleted && !stopped) PendingPreview = RenderPreviewAsync();
        InvalidateVisual();
    }

    private async Task RenderPreviewAsync()
    {
        while (redraw && !stopped)
        {
            redraw = false;
            var area = VisibleArea;
            try
            {
                var bitmap = await Task.Run(() => artwork.Preview(area, screen.Width, screen.Height));
                if (stopped) return;
                preview = bitmap; previewArea = area; InvalidateVisual();
            }
            catch (Exception error) { if (!stopped) Failed?.Invoke(error.Message); }
        }
    }

    private PointD Pixel(Point p) => new(p.X * screen.Width / ActualWidth, p.Y * screen.Height / ActualHeight);
    private Point Dip(PointD p)
    {
        var v = Camera.ToView(p);
        return new(v.X * ActualWidth / screen.Width, v.Y * ActualHeight / screen.Height);
    }
    private Rect Display(RectD area) => new(Dip(new(area.Left, area.Top)), Dip(new(area.Right, area.Bottom)));
    private static IEnumerable<(int X, int Y, Point Point)> Handles(Rect r)
    {
        for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++)
            if (x != 0 || y != 0)
                yield return (x, y, new Point(r.X + (x + 1) * r.Width / 2, r.Y + (y + 1) * r.Height / 2));
    }
    private (int X, int Y)? Hit(Point p)
    {
        if (Selection.IsEmpty) return null;
        var bounds = Display(Selection);
        foreach (var h in Handles(bounds).OrderBy(h => (p - h.Point).LengthSquared))
            if ((p - h.Point).LengthSquared <= 64) return (h.X, h.Y);
        return bounds.Contains(p) ? (0, 0) : null;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (EditSelection(e.Key, Keyboard.Modifiers)) e.Handled = true;
    }

    internal bool EditSelection(Key key, ModifierKeys modifiers)
    {
        if (!editable || !IsEnabled || drag.HasValue || (modifiers & ~(ModifierKeys.Control | ModifierKeys.Shift)) != 0) return false;
        if (key == Key.Home || (Selection.IsEmpty && key == Key.Enter))
        {
            var visible = VisibleArea;
            Selection = key == Key.Home ? visible :
                new(visible.X + visible.Width / 4, visible.Y + visible.Height / 4, visible.Width / 2, visible.Height / 2);
        }
        else
        {
            if (Selection.IsEmpty || key is not (Key.Left or Key.Right or Key.Up or Key.Down)) return false;
            double step = ((modifiers & ModifierKeys.Control) != 0 ? 10 : 1) / Camera.Zoom;
            double dx = key == Key.Left ? -step : key == Key.Right ? step : 0;
            double dy = key == Key.Up ? -step : key == Key.Down ? step : 0;
            Selection = (modifiers & ModifierKeys.Shift) != 0
                ? Selection with { Width = Math.Max(1 / Camera.Zoom, Selection.Width + dx), Height = Math.Max(1 / Camera.Zoom, Selection.Height + dy) }
                : Selection with { X = Selection.X + dx, Y = Selection.Y + dy };
        }
        Changed?.Invoke(); InvalidateVisual(); return true;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (!editable || drag.HasValue || e.ChangedButton is not (MouseButton.Middle or MouseButton.Left)) return;
        if (!CaptureMouse()) return;
        Focus();
        BeginDrag(e.ChangedButton, e.GetPosition(this)); e.Handled = true;
    }

    internal void BeginDrag(MouseButton button, Point p)
    {
        drag = button; start = Pixel(p); original = Selection; startingCamera = Camera;
        handle = Hit(p);
        if (drag == MouseButton.Left && handle is null) Selection = default;
        Changed?.Invoke(); InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!editable) return;
        var p = e.GetPosition(this);
        if (drag.HasValue) { UpdateDrag(p); e.Handled = true; return; }
        Cursor = Hit(p) switch
        {
            (0, 0) => Cursors.SizeAll, (0, _) => Cursors.SizeNS, (_, 0) => Cursors.SizeWE,
            (-1, -1) or (1, 1) => Cursors.SizeNWSE, null => Cursors.Cross, _ => Cursors.SizeNESW
        };
    }

    internal void UpdateDrag(Point point)
    {
        var p = Pixel(point);
        if (drag == MouseButton.Middle)
        {
            Camera = startingCamera.Pan(p - start); RefreshPreview();
        }
        else
        {
            var anchor = Camera.ToCanvas(start); var end = Camera.ToCanvas(p);
            var d = end - anchor;
            Selection = handle switch
            {
                null => RectD.FromPoints(anchor, end),
                (0, 0) => original with { X = original.X + d.X, Y = original.Y + d.Y },
                var (x, y) => RectD.FromPoints(
                    new(original.Left + (x == -1 ? d.X : 0), original.Top + (y == -1 ? d.Y : 0)),
                    new(original.Right + (x == 1 ? d.X : 0), original.Bottom + (y == 1 ? d.Y : 0)))
            };
        }
        Changed?.Invoke(); InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (drag != e.ChangedButton) return;
        EndDrag(e.GetPosition(this)); ReleaseMouseCapture(); e.Handled = true;
    }

    internal void EndDrag(Point point) { UpdateDrag(point); drag = null; }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!editable || drag.HasValue || !Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
        ZoomAt(e.GetPosition(this), e.Delta); e.Handled = true;
    }

    internal void ZoomAt(Point anchor, int wheelDelta)
    {
        Camera = Camera.ZoomAt(Camera.Zoom * Math.Pow(1.1, wheelDelta / 120d), Pixel(anchor));
        RefreshPreview(); Changed?.Invoke();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var bounds = new Rect(RenderSize);
        dc.DrawRectangle(Checker, null, bounds);
        if (preview is not null) dc.DrawImage(preview, Display(previewArea));
        if (!editable) return;
        var rect = Display(Selection);
        var outside = new GeometryGroup { FillRule = FillRule.EvenOdd };
        outside.Children.Add(new RectangleGeometry(bounds));
        outside.Children.Add(new RectangleGeometry(Rect.Intersect(bounds, rect)));
        dc.DrawGeometry(Scrim, null, outside);
        if (Selection.IsEmpty) return;
        dc.DrawRectangle(null, new Pen(Brushes.Black, 3), rect);
        dc.DrawRectangle(null, new Pen(Brushes.White, 1), rect);
        var pen = new Pen(Brushes.Black, 1);
        foreach (var h in Handles(rect))
            dc.DrawRectangle(Brushes.White, pen, new Rect(h.Point.X - 3.5, h.Point.Y - 3.5, 7, 7));
    }

    private static Brush CreateChecker()
    {
        var tile = new DrawingGroup();
        using (var dc = tile.Open())
        {
            dc.DrawRectangle(Brushes.LightGray, null, new Rect(0, 0, 16, 16));
            dc.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, 8, 8));
            dc.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(8, 8, 8, 8));
        }
        var brush = new DrawingBrush(tile) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, 16, 16) };
        brush.Freeze(); return brush;
    }
}
