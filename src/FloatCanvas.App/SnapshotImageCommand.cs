using FloatCanvas.Core;
using FloatCanvas.Rendering;
using FloatCanvas.Windows;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal static class SnapshotImageCommand
{
    internal static CaptureRasterResult Render(SceneDocument committedScene, IEnumerable<AssetResource> resources,
        CaptureSelection selection, CapturedDesktop? desktop, IReadOnlyList<RectD> displays, TimeSpan animationTime = default,
        PointD screenOrigin = default, PresentationCaptureSnapshot? presentation = null, WindowRasterCapture? windows = null,
        CanvasViewTransform? viewing = null, bool preserveLayerOpacity = false, bool includeBorderInPng = false)
    {
        if (!double.IsFinite(selection.BorderWidth) || selection.BorderWidth < 0)
            throw new ArgumentException(L.Get("Capture.EmptyRegion"), nameof(selection));
        selection = selection with { Points = selection.Points.ToArray() };
        bool backgroundOnly = selection.Source == CaptureSource.Background;
        var scene = backgroundOnly ? new SceneDocument { Viewport = committedScene.Viewport } : committedScene.Clone();
        // The new Image receives canvas opacity in the ordinary render pass, exactly once.
        if(!preserveLayerOpacity)scene.LayerOpacity = 1;
        var assets = new AssetLibrary();
        if (!backgroundOnly) foreach (var resource in resources) assets.Add(resource);
        bool background = selection.Source != CaptureSource.CanvasOnly;
        if (background && desktop is null) throw new InvalidOperationException("Desktop pixels are required for this capture source.");
        using var backdrop = desktop?.CreateBackdrop(screenOrigin);
        // A snapshot samples the fresh desktop, never the previously frozen capture.
        scene.Background = null;
        if (backgroundOnly) { scene.Canvas.BackgroundColor = 0; scene.Canvas.Grid.Visible = false; }
        using var renderer = new SceneRenderer { AnimationTime = animationTime, ScreenBackdrop = backdrop };
        presentation?.ApplyTo(renderer);
        windows?.ApplyTo(renderer);
        // DrawBackground is disabled for CanvasOnly, but this complete backdrop remains
        // available to the dynamic mosaic's own sampling pass.
        if (includeBorderInPng)
            return renderer.ExportSelectionPng(scene, assets, selection, background, displays, viewing, borderOutsideDisplays: true);
        var raster = renderer.ExportSelectionPng(scene, assets, selection with { BorderWidth = 0 }, background, displays, viewing);
        // A perspective screenshot has transparent corners in its screen-aligned PNG.
        // Retain its actual contour separately so the plane edit frame excludes those corners,
        // while the original sampled pixels and their placement remain unchanged.
        var contour = selection.Points.Count > 0 ? selection.Points : EditorController.Corners(selection.Bounds);
        return raster with
        {
            ImageBorderWidth = selection.BillboardLogicalBorderWidth ?? selection.BorderWidth, ImageBorderColor = selection.BorderColor,
            ImageFrame = !selection.BillboardScreenFirst && selection.BillboardDepthLine is null &&
                (selection.PlaneToScreen ?? CanvasMapping.Create(committedScene).PlaneToScreen) != Projective2D.Identity
                ? contour.Select(point => new PointD(Math.Clamp((point.X - raster.Bounds.X) / raster.Bounds.Width, 0, 1),
                    Math.Clamp((point.Y - raster.Bounds.Y) / raster.Bounds.Height, 0, 1))).ToArray() : null
        };
    }

    internal static CapturedDesktop ComposeDesktop(SceneDocument scene, IEnumerable<AssetResource> resources,
        CapturedDesktop desktop, PointD origin, TimeSpan animationTime, PresentationCaptureSnapshot? presentation,
        WindowRasterCapture? windows, CanvasViewTransform viewing)
    {
        var assets = new AssetLibrary();
        foreach (var resource in resources) assets.Add(resource);
        scene.Background = null;
        using var backdrop = desktop.CreateBackdrop(origin);
        using var renderer = new SceneRenderer { AnimationTime = animationTime, ScreenBackdrop = backdrop };
        presentation?.ApplyTo(renderer);
        windows?.ApplyTo(renderer);
        var tiles = new List<CapturedDesktop.Tile>();
        try
        {
            foreach (var display in desktop.DisplayBounds())
            {
                var bounds = display.RelativeBounds(origin);
                var image = renderer.RenderDesktopTile(scene, assets, bounds, viewing);
                tiles.Add(new(display, image));
            }
            return new(desktop.Bounds, tiles);
        }
        catch
        {
            foreach (var tile in tiles) tile.Image.Dispose();
            throw;
        }
    }

    internal static CanvasElement Insert(EditorSession session, CaptureRasterResult raster, Projective2D? capturedPlaneToScreen = null,
        BillboardDepthLine? billboardDepth = null, bool billboardScreenFirst = false, CanvasMapping? capturedMapping = null)
    {
        session.RequireWritableScope();
        if (session.IsTransactionActive) throw new InvalidOperationException(L.Get("Text.ActionInProgress"));
        var mapping = capturedMapping ?? CanvasMapping.Create(session.Document, session.ActiveRootCanvas);
        var image = billboardScreenFirst || billboardDepth is not null
            ? CreateBillboardElement(session.Assets, raster, mapping, billboardDepth)
            : CreateElement(session.Assets, raster, capturedPlaneToScreen ?? mapping.PlaneToScreen);
        if (!mapping.IsElementSafe(image)) throw new InvalidOperationException(L.Get("Perspective.InputOutsidePlane"));
        image.Name = ToolDisplayName.Get(EditorTool.CaptureRegion);
        session.Add(image, L.Get("History.Snapshot"));
        return image;
    }

    internal static CanvasElement CreateBillboardElement(AssetLibrary assets, CaptureRasterResult raster,
        CanvasMapping mapping, BillboardDepthLine? depth)
    {
        var image = PrepareBillboardElement(raster, mapping, depth);
        image.AssetId = AddSnapshotAsset(assets, raster);
        return image;
    }

    internal static CanvasElement PrepareBillboardElement(CaptureRasterResult raster, CanvasMapping mapping, BillboardDepthLine? depth)
    {
        if (!raster.HasVisiblePixels) throw new InvalidOperationException(L.Get("Snapshot.Empty"));
        double scale = depth?.Scale ?? 1;
        var image = new CanvasElement { Kind = ElementKind.Image,
            Width = raster.Bounds.Width / scale, Height = raster.Bounds.Height / scale,
            Style = new() { StrokeWidth = 0 } };
        ConfigureBorder(image, raster, scale);
        var placement = Projective2D.FromAffine(Affine2D.Translation(raster.Bounds.X, raster.Bounds.Y)
            .Compose(Affine2D.Scale(scale, scale)));
        bool placed;
        if (depth is { } fixedDepth) placed = BillboardGeometry.TryPlaceFromScreen(image, mapping, fixedDepth, placement);
        else
        {
            placed = BillboardCreationGeometry.TryFromScreenContour(image, mapping, placement, out image, out _);
        }
        if (!placed || !mapping.IsElementSafe(image))
            throw new InvalidOperationException(L.Get("Perspective.SnapshotOutsidePlane"));
        return image;
    }

    internal static CanvasElement CreateElement(AssetLibrary assets, CaptureRasterResult raster, Projective2D planeToScreen)
    {
        if (!raster.HasVisiblePixels) throw new InvalidOperationException(L.Get("Snapshot.Empty"));
        var safety = new CanvasProjectionSafety(planeToScreen);
        if (!EditorController.Corners(raster.Bounds).All(safety.IsScreenSafe))
            throw new InvalidOperationException(L.Get("Perspective.InputOutsidePlane"));
        var screenPlacement = Affine2D.Translation(raster.Bounds.Left, raster.Bounds.Top);
        Projective2D? placement = null;
        if (planeToScreen != Projective2D.Identity)
        {
            if (!planeToScreen.TryInverse(out var inverse)) throw new InvalidOperationException(L.Get("Perspective.SnapshotOutsidePlane"));
            var candidate = inverse.Compose(Projective2D.FromAffine(screenPlacement));
            var corners = EditorController.Corners(new(0, 0, raster.Bounds.Width, raster.Bounds.Height));
            var denominators = corners.Select(candidate.Denominator).ToArray();
            if (denominators.Any(d => !double.IsFinite(d) || Math.Abs(d) < 1e-9) ||
                denominators.Any(d => Math.Sign(d) != Math.Sign(denominators[0])) ||
                corners.Any(p => !candidate.TryTransformPoint(p, out _)))
                throw new InvalidOperationException(L.Get("Perspective.SnapshotOutsidePlane"));
            placement = candidate;
        }
        string id = AddSnapshotAsset(assets, raster);
        var image = new CanvasElement { Kind = ElementKind.Image, AssetId = id,
            Width = raster.Bounds.Width, Height = raster.Bounds.Height,
            Transform = placement is null ? screenPlacement : Affine2D.Identity,
            ProjectivePlacement = placement, ImageFrame = raster.ImageFrame?.ToList(), Style = new() { StrokeWidth = 0 } };
        ConfigureBorder(image, raster);
        return image;
    }

    private static void ConfigureBorder(CanvasElement image, CaptureRasterResult raster, double scale = 1)
    {
        image.ImageBorderWidth = raster.ImageBorderWidth / scale;
        if (raster.ImageBorderColor is { } color) image.Style.Stroke = color;
    }

    private static string AddSnapshotAsset(AssetLibrary assets, CaptureRasterResult raster) =>
        assets.Add(raster.PngBytes, raster.Bounds.Width * raster.Bounds.Height > ImageDecodeBudget.MaximumPixels
            ? ImageDecodeBudget.SnapshotPngMediaType : "image/png");
}
