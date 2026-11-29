using System.Text.Json.Serialization;

namespace FloatCanvas.Core;

public enum CanvasPinLocation { TopLeft, Top, TopRight, Left, Center, Right, BottomLeft, Bottom, BottomRight }
public enum CanvasTextureKind
{
    // Serialized numeric IDs remain stable when the material catalog changes.
    Paper = 0, Linen = 1, Custom = 3, Ruled = 4, Graph = 5, Dots = 6,
    Isometric = 7, WritingGrid = 8, Kraft = 10, RicePaper = 11, Concrete = 17,
    Storyboard = 19, Watercolor = 20, Sketch = 21, Grain = 22, Pastel = 23, Silk = 24
}
public enum CanvasTextureFit { Tile, Fill, Fit, Stretch, Center }

public sealed record CanvasTexture(CanvasTextureKind Kind, CanvasTextureFit Fit, double Opacity, string? AssetId = null) : IJsonOnDeserialized
{
    private CanvasTextureKind kind = Kind;
    public CanvasTextureKind Kind { get => kind; init => kind = value; }

    // A missing optional material must not prevent the entire canvas or preset
    // library from opening. Resolve the fallback once, at the read boundary.
    void IJsonOnDeserialized.OnDeserialized()
    {
        if (!Enum.IsDefined(kind) && AssetId is null) kind = CanvasTextureKind.Paper;
    }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TintWithBaseColor { get; init; }
    public bool Enabled { get; init; } = true;
    public double Scale { get; init; } = 1;
    public CanvasTexture() : this(CanvasTextureKind.Paper, CanvasTextureFit.Tile, 1) { }
    [JsonIgnore] public bool IsValid => Enum.IsDefined(Kind) && Enum.IsDefined(Fit) && Opacity is >= 0 and <= 1 &&
        double.IsFinite(Scale) && Scale > 0 &&
        (AssetId is null || Kind == CanvasTextureKind.Custom && AssetId is { Length: 64 } && AssetId.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'));
}

public sealed class CanvasSettings
{
    public uint BackgroundColor { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CanvasTexture? Texture { get; set; }
    [JsonIgnore] public bool HasBackgroundPaint => Texture is { Enabled: true } texture
        ? texture.Opacity > 0 && ((BackgroundColor >> 24) != 0 || texture.Kind != CanvasTextureKind.Custom || texture.AssetId is not null)
        : (BackgroundColor >> 24) != 0;
    [JsonIgnore] public RectD? TextureReference { get; private set; }
    /// <summary>Use canvas-plane depth for compositing while perspective is enabled. Retained when perspective is disabled.</summary>
    public bool DepthPriorityOcclusion { get; set; }
    public CanvasProjectionSettings Projection { get; set; } = new();
    public CanvasGridSettings Grid { get; set; } = new();
    public CanvasSettings Clone() => Clone(null);
    public CanvasSettings Clone(IReadOnlyDictionary<string,string>? assetIds) => new()
    {
        BackgroundColor = BackgroundColor, Texture = Texture?.AssetId is { } id && assetIds is not null ? Texture with { AssetId = assetIds[id] } : Texture,
        DepthPriorityOcclusion = DepthPriorityOcclusion, Projection = Projection.Clone(), Grid = Grid.Clone(), TextureReference = TextureReference
    };
    /// <summary>Freezes implicit grid/calibration values before a display-only viewport changes.</summary>
    public CanvasSettings ResolveReference(RectD reference)
    {
        var result = Clone();
        result.TextureReference ??= reference;
        double cell = CanvasGridGeometry.ResolveCellSize(this, reference);
        result.Grid.FlatOrigin ??= reference.Center;
        result.Grid.FlatCellSize ??= cell;
        if (Projection.Enabled)
        {
            if (Projection.Quad.Count == 0)
            { result.Projection = CanvasCalibration.CreateInitial(reference, Projection.Columns, Projection.Rows); result.Projection.Enabled = true; }
            result.Grid.PlaneOrigin ??= result.Projection.PinPoint;
            result.Grid.PlaneCellSize ??= cell;
        }
        return result;
    }
}

public sealed class CanvasProjectionSettings
{
    public bool Enabled { get; set; }
    public int Columns { get; set; } = 8;
    public int Rows { get; set; } = 6;
    /// <summary>Top-left of the reference grid in plane coordinates.</summary>
    public PointD Origin { get; set; }
    /// <summary>Persisted plane units per square cell; loading never recalibrates this value.</summary>
    public double CellSize { get; set; } = 1;
    /// <summary>Independent source rectangle in logical pixels. Null is the legacy count-based calibration.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RectD? PlaneBounds { get; set; }
    /// <summary>Fixed logical grid spacing while corners change; null follows the calibrated cell size.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? LockedGridCellSize { get; set; }
    public CanvasPinLocation PinLocation { get; set; } = CanvasPinLocation.BottomLeft;
    /// <summary>Unwarped reference captured at reset, never inferred from subsequent calibration results.</summary>
    public RectD? ReferenceBounds { get; set; }
    public PointD? PinPlanePoint { get; set; }
    [JsonIgnore]
    public PointD PinPoint => PlaneBounds is { } plane ? PinPlanePoint ?? CanvasProjectionGeometry.PinPoint(plane, PinLocation) : ReferenceBounds is { } bounds
        ? bounds.Center + new PointD((PinGridPoint.X - Columns / 2.0) * ReferenceCellSize, (PinGridPoint.Y - Rows / 2.0) * ReferenceCellSize)
        : PinPlanePoint ?? Origin + PinGridPoint * CellSize;
    [JsonIgnore]
    public double ReferenceCellSize => ReferenceBounds is { } bounds ? Math.Max(bounds.Width / Columns, bounds.Height / Rows) : CellSize;
    [JsonIgnore]
    public PointD PinGridPoint => new((int)PinLocation % 3 * Columns / 2.0, (int)PinLocation / 3 * Rows / 2.0);
    [JsonIgnore]
    public double GridCellSize => LockedGridCellSize ?? CellSize;
    [JsonIgnore]
    public double GridColumns => Columns * (CellSize / GridCellSize);
    [JsonIgnore]
    public double GridRows => Rows * (CellSize / GridCellSize);
    /// <summary>Screen corners in top-left, top-right, bottom-right, bottom-left order. Empty means not yet initialized.</summary>
    public List<PointD> Quad { get; set; } = [];
    public Projective2D Matrix { get; set; } = Projective2D.Identity;
    public int AlgorithmVersion { get; set; } = CanvasCalibration.AlgorithmVersion;
    public CanvasProjectionSettings Clone() => new()
    {
        Enabled = Enabled, Columns = Columns, Rows = Rows, Origin = Origin, CellSize = CellSize, PlaneBounds = PlaneBounds, LockedGridCellSize = LockedGridCellSize,
        Quad = [.. Quad], Matrix = Matrix, AlgorithmVersion = AlgorithmVersion, PinLocation = PinLocation, PinPlanePoint = PinPlanePoint, ReferenceBounds = ReferenceBounds
    };
}

public sealed class CanvasGridSettings
{
    public bool Visible { get; set; }
    public uint Color { get; set; } = 0x80FFFFFF;
    public double Width { get; set; } = 1;
    public StrokePattern Pattern { get; set; }
    /// <summary>Exact square-cell size used without perspective. Null retains the saved projection spacing.</summary>
    public double? FlatCellSize { get; set; }
    /// <summary>Primary-screen center in document screen coordinates. Null uses the document viewport center.</summary>
    public PointD? FlatOrigin { get; set; }
    public PointD FlatTranslation { get; set; }
    /// <summary>Perspective-grid spacing and phase; changing either never changes the projection.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? PlaneCellSize { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PointD? PlaneOrigin { get; set; }
    public CanvasGridSettings Clone() => (CanvasGridSettings)MemberwiseClone();
}

/// <summary>Four-point alignment of a square-cell plane. This does not recover a physical game camera.</summary>
public static class CanvasCalibration
{
    public const int MaximumGridCount = 256;
    public const int AlgorithmVersion = 3;
    public static bool TryOrderCorners(IReadOnlyList<PointD> points,out PointD[] quad)
    {
        quad=[];
        if(points.Count!=4||points.Any(p=>!double.IsFinite(p.X)||!double.IsFinite(p.Y)))return false;
        var center=new PointD(points.Sum(p=>p.X/4),points.Sum(p=>p.Y/4));
        var ordered=points.OrderBy(p=>Math.Atan2(p.Y-center.Y,p.X-center.X)).ToArray();
        int first=Enumerable.Range(0,4).OrderBy(i=>ordered[i].X+ordered[i].Y).ThenBy(i=>ordered[i].Y).ThenBy(i=>ordered[i].X).First();
        var candidate=Enumerable.Range(0,4).Select(i=>ordered[(first+i)%4]).ToArray();
        if(!TryGridToScreen(1,1,candidate,out _))return false;
        quad=candidate;return true;
    }
    public static CanvasProjectionSettings CreateInitial(RectD viewport, int columns = 8, int rows = 6)
    {
        if (columns is < 1 or > MaximumGridCount || rows is < 1 or > MaximumGridCount) throw new ArgumentOutOfRangeException(nameof(columns));
        double size = Math.Min(viewport.Width * .6 / columns, viewport.Height * .6 / rows);
        if (!double.IsFinite(size) || size <= 0) throw new ArgumentOutOfRangeException(nameof(viewport));
        var origin = viewport.Center - new PointD(columns * size / 2, rows * size / 2);
        var bounds = new RectD(origin.X, origin.Y, columns * size, rows * size);
        return new() { Columns = columns, Rows = rows, Origin = origin, CellSize = size, AlgorithmVersion = AlgorithmVersion,
            ReferenceBounds = bounds, PinPlanePoint = origin + new PointD(0, rows * size),
            Quad = [new(bounds.Left, bounds.Top), new(bounds.Right, bounds.Top), new(bounds.Right, bounds.Bottom), new(bounds.Left, bounds.Bottom)] };
    }
    public static bool TryCalibrate(CanvasProjectionSettings current, IReadOnlyList<PointD> quad, RectD viewport,
        out CanvasProjectionSettings settings, out string? error)
    {
        if (current.PlaneBounds is not null)
            return CanvasProjectionGeometry.TryCalibrate(current, quad, out settings, out error);
        settings = current.Clone(); error = null;
        if (!Enum.IsDefined(current.PinLocation) || current.Columns is < 1 or > MaximumGridCount || current.Rows is < 1 or > MaximumGridCount)
        { error = "Canvas.InvalidGrid"; return false; }
        if (!TryGridToScreen(current.Columns, current.Rows, quad, out var gridToScreen))
        { error = "Canvas.InvalidQuad"; return false; }
        PointD[] corners = [new(0, 0), new(current.Columns, 0), new(current.Columns, current.Rows), new(0, current.Rows)];
        var depths = corners.Select(gridToScreen.Denominator).ToArray();
        double minimum = depths.Min();
        if (minimum <= 0) { error = "Canvas.InvalidQuad"; return false; }
        gridToScreen = gridToScreen.ScaleHomogeneous(1 / minimum);
        double spread = depths.Max() / minimum - 1;
        var pinGrid = current.PinGridPoint;
        double affineSize = gridToScreen.Jacobian(pinGrid).MaximumScale;
        double cellSize = affineSize;
        if (spread > .005)
        {
            double length = Math.Sqrt(gridToScreen.M31 * gridToScreen.M31 + gridToScreen.M32 * gridToScreen.M32);
            var tangent = new PointD(-gridToScreen.M32 / length, gridToScreen.M31 / length);
            double perspectiveSize = gridToScreen.Jacobian(pinGrid).TransformPoint(tangent).DistanceTo(default);
            double blend = Math.Clamp((spread - .005) / .015, 0, 1);
            blend = blend * blend * (3 - 2 * blend);
            cellSize = affineSize + (perspectiveSize - affineSize) * blend;
        }
        if (!double.IsFinite(cellSize) || cellSize < .01 || cellSize > 1_000_000)
        { error = "Canvas.UnstableProjection"; return false; }
        var reference = current.Clone();
        reference.ReferenceBounds ??= current.Quad.Count == 0 ? CreateInitial(viewport).ReferenceBounds :
            new RectD(current.Origin.X, current.Origin.Y, current.Columns * current.CellSize, current.Rows * current.CellSize);
        var pinPoint = reference.PinPoint;
        var origin = pinPoint - pinGrid * cellSize;
        var planeToGrid = Projective2D.FromAffine(Affine2D.Scale(1 / cellSize, 1 / cellSize).Compose(Affine2D.Translation(-origin.X, -origin.Y)));
        var matrix = gridToScreen.Compose(planeToGrid);
        if (!IsValidProjection(matrix)) { error = "Canvas.UnstableProjection"; return false; }
        settings = new() { Enabled = true, Columns = current.Columns, Rows = current.Rows, Origin = origin, CellSize = cellSize,
            LockedGridCellSize = current.LockedGridCellSize,
            PinLocation = current.PinLocation, PinPlanePoint = pinPoint, ReferenceBounds = reference.ReferenceBounds,
            Quad = [.. quad], Matrix = matrix, AlgorithmVersion = AlgorithmVersion };
        return true;
    }
    public static bool TryChangePin(CanvasProjectionSettings current, CanvasPinLocation location, RectD viewport,
        out CanvasProjectionSettings settings, out string? error)
    {
        settings = current.Clone(); error = "Canvas.InvalidQuad";
        if (!Enum.IsDefined(location) || current.Quad.Count != 4) return false;
        settings.PinLocation = location;
        if (current.PlaneBounds is { } plane)
        {
            settings.PinPlanePoint = CanvasProjectionGeometry.PinPoint(plane, location);
            error = null; return true;
        }
        return TryCalibrate(settings, current.Quad, viewport, out settings, out error);
    }
    /// <summary>Adopt a saved reference without recalibrating or changing its content projection.</summary>
    public static void AdoptReference(CanvasProjectionSettings settings)
    {
        if (settings.Quad.Count == 4)
        {
            settings.ReferenceBounds ??= new(settings.Origin.X, settings.Origin.Y, settings.Columns * settings.CellSize, settings.Rows * settings.CellSize);
            settings.PinPlanePoint = settings.PinPoint;
        }
        settings.AlgorithmVersion = AlgorithmVersion;
    }
    public static void SetEnabled(CanvasSettings settings, bool enabled)
    {
        var projection = settings.Projection;
        var point = projection.PinPoint;
        settings.Grid.FlatTranslation = projection.Matrix.TransformPoint(point) - point;
        if (projection.PlaneBounds is null)
            settings.Grid.FlatCellSize = projection.LockedGridCellSize ?? projection.ReferenceCellSize;
        projection.Enabled = enabled;
    }
    public static bool IsValidProjection(Projective2D matrix) => matrix.IsFinite && matrix.TryInverse(out _);
    /// <summary>Legacy diagnostic: whether the entire viewport and its guard avoid the horizon.</summary>
    public static bool IsStableViewport(Projective2D matrix, RectD viewport)
    {
        if (!matrix.TryInverse(out var inverse)) return false;
        var guard = viewport.Inflate(Math.Max(viewport.Width, viewport.Height) * .05 + 16);
        PointD[] corners = [new(guard.Left, guard.Top), new(guard.Right, guard.Top), new(guard.Right, guard.Bottom), new(guard.Left, guard.Bottom)];
        foreach (var point in corners)
        {
            if (!inverse.TryTransformPoint(point, out var plane) || matrix.Denominator(plane) <= 1e-6 ||
                Math.Abs(plane.X) > 100_000_000 || Math.Abs(plane.Y) > 100_000_000) return false;
        }
        // A linear denominator has no interior extremum: same signs at all corners exclude a horizon through the viewport.
        return corners.All(p => inverse.Denominator(p) > 0) || corners.All(p => inverse.Denominator(p) < 0);
    }
    public static bool TryGridToScreen(int columns, int rows, IReadOnlyList<PointD> quad, out Projective2D matrix, bool allowMirrored = false)
    {
        matrix = default;
        if (columns < 1 || rows < 1 || quad.Count != 4 || quad.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y))) return false;
        double sign = 0;
        for (int i = 0; i < 4; i++)
        {
            var a = quad[(i + 1) % 4] - quad[i]; var b = quad[(i + 2) % 4] - quad[(i + 1) % 4];
            double cross = a.X * b.Y - a.Y * b.X;
            if (a.DistanceTo(default) < 4 || Math.Abs(cross) < 16 || i > 0 && cross * sign <= 0) return false;
            sign = cross;
        }
        // Clockwise screen corners preserve the orientation of the source plane.
        if (!allowMirrored && sign <= 0) return false;
        // Solve in centered, scaled screen coordinates to retain accuracy on negative/mixed-monitor desktops.
        var center = new PointD(quad.Average(p => p.X), quad.Average(p => p.Y));
        double scale = quad.Max(p => p.DistanceTo(center));
        var q = quad.Select(p => (p - center) * (1 / scale)).ToArray();
        PointD[] source = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];
        var equations = new double[8, 9];
        for (int i = 0; i < 4; i++)
        {
            double x = source[i].X, y = source[i].Y, u = q[i].X, v = q[i].Y;
            double[] first = [x, y, 1, 0, 0, 0, -u * x, -u * y, u];
            double[] second = [0, 0, 0, x, y, 1, -v * x, -v * y, v];
            for (int j = 0; j < 9; j++) { equations[i * 2, j] = first[j]; equations[i * 2 + 1, j] = second[j]; }
        }
        for (int column = 0; column < 8; column++)
        {
            int pivot = column;
            for (int row = column + 1; row < 8; row++) if (Math.Abs(equations[row, column]) > Math.Abs(equations[pivot, column])) pivot = row;
            if (Math.Abs(equations[pivot, column]) < 1e-10) return false;
            for (int j = column; j < 9; j++) (equations[pivot, j], equations[column, j]) = (equations[column, j], equations[pivot, j]);
            double divisor = equations[column, column];
            for (int j = column; j < 9; j++) equations[column, j] /= divisor;
            for (int row = 0; row < 8; row++)
            {
                if (row == column) continue;
                double factor = equations[row, column];
                for (int j = column; j < 9; j++) equations[row, j] -= factor * equations[column, j];
            }
        }
        var normalized = new Projective2D(equations[0, 8], equations[1, 8], equations[2, 8], equations[3, 8], equations[4, 8], equations[5, 8], equations[6, 8], equations[7, 8], 1);
        matrix = Projective2D.FromAffine(Affine2D.Translation(center.X, center.Y).Compose(Affine2D.Scale(scale, scale)))
            .Compose(normalized).Compose(Projective2D.FromAffine(Affine2D.Scale(1.0 / columns, 1.0 / rows)));
        return matrix.IsFinite && matrix.TryInverse(out _);
    }
}

public sealed class CanvasMapping
{
    private readonly RectD viewport;
    private readonly CanvasViewTransform? outputView;
    internal CanvasMapping? ViewRoot { get; }
    private readonly CanvasMapping? surfaceRoot;
    public bool IsSurfaceView => surfaceRoot is not null;
    internal LayerPlacement ViewPlacement { get; }
    private readonly LayerPlacement viewInverse;
    public Projective2D PlaneToScreen { get; }
    public Projective2D ScreenToPlane { get; }
    public PointD GridOrigin { get; }
    public double GridCellSize { get; }
    public CanvasProjectionSafety Safety { get; }
    public bool IsPerspective { get; }
    public IReadOnlyList<PointD> SafeScreenPolygon { get; }
    public IReadOnlyList<PointD> VisiblePlanePolygon { get; }
    private CanvasMapping(SceneDocument document, RootCanvasKind root, CanvasViewTransform? view = null)
    {
        _ = SceneCanvasRoots.PaintRank(root);
        viewport = document.Viewport;
        var settings = document.Canvas.Projection;
        IsPerspective = root == RootCanvasKind.Main && settings.Enabled;
        var reference = settings;
        if (settings.Quad.Count == 0)
        {
            reference = CanvasCalibration.CreateInitial(viewport, settings.Columns, settings.Rows);
        }
        PlaneToScreen = root != RootCanvasKind.Main ? Projective2D.Identity : settings.Enabled ? reference.Matrix : Projective2D.FromAffine(
            Affine2D.Translation(document.Canvas.Grid.FlatTranslation.X, document.Canvas.Grid.FlatTranslation.Y));
        if (IsPerspective && view is { } planeView) PlaneToScreen = planeView.ProjectPlane(PlaneToScreen);
        var authoredProjection = PlaneToScreen;
        outputView = view;
        if (view is { } camera) PlaneToScreen = Projective2D.FromAffine(camera.Matrix).Compose(PlaneToScreen);
        ScreenToPlane = PlaneToScreen.Inverse();
        GridCellSize = CanvasGridGeometry.ResolveCellSize(document.Canvas, viewport);
        GridOrigin = settings.Enabled ? document.Canvas.Grid.PlaneOrigin ?? reference.PinPoint :
            (document.Canvas.Grid.FlatOrigin ?? viewport.Center) - document.Canvas.Grid.FlatTranslation;
        // Navigation must not move the authored safe-domain boundary. Clip in
        // authored output space, then present that same polygon through the camera.
        Safety = new(authoredProjection);
        var visible = view is { } framed ? framed.Matrix.Inverse().TransformBounds(viewport) : viewport;
        SafeScreenPolygon = Safety.ClipScreen(visible);
        if (view is { } displayed) SafeScreenPolygon = SafeScreenPolygon.Select(displayed.ToView).ToArray();
        VisiblePlanePolygon = SafeScreenPolygon.Select(ScreenToPlane.TransformPoint).ToArray();
    }
    private CanvasMapping(CanvasMapping root, LayerPlacement placement)
    {
        ViewRoot = root; ViewPlacement = placement; viewInverse = placement.Inverse(); viewport = root.viewport; IsPerspective = root.IsPerspective;
        PlaneToScreen = root.PlaneToScreen.Compose(Projective2D.FromAffine(placement.PlaneTransform));
        ScreenToPlane = PlaneToScreen.Inverse(); GridOrigin = viewInverse.PlaneTransform.TransformPoint(root.GridOrigin); GridCellSize = root.GridCellSize;
        Safety = new(PlaneToScreen); SafeScreenPolygon = root.SafeScreenPolygon;
        VisiblePlanePolygon = SafeScreenPolygon.Select(ScreenToPlane.TransformPoint).ToArray();
    }
    public static CanvasMapping Create(SceneDocument document, RootCanvasKind root = RootCanvasKind.Main) => new(document, root);
    private ContainerPlacementContext? surfaceHost;
    internal ContainerPlacementContext? SurfaceHost => surfaceHost;
    private CanvasMapping(CanvasMapping root, ContainerPlacementContext context, LayerPlacement authoredScope, ContainerPlacementContext? host)
    {
        surfaceRoot = root; surfaceHost = host; viewport = root.viewport; IsPerspective = root.IsPerspective;
        PlaneToScreen = context.PlaneToTarget(root.PlaneToScreen).Compose(Projective2D.FromAffine(authoredScope.PlaneTransform.Inverse()));
        ScreenToPlane = PlaneToScreen.Inverse(); Safety = new(PlaneToScreen);
        GridOrigin = root.GridOrigin; GridCellSize = root.GridCellSize;
        SafeScreenPolygon = Safety.ClipScreen(viewport); VisiblePlanePolygon = SafeScreenPolygon.Select(ScreenToPlane.TransformPoint).ToArray();
    }
    public static CanvasMapping CreateSurfaceView(SceneDocument document, ContainerPlacementContext context, LayerPlacement authoredScope,
        CanvasViewTransform view, RootCanvasKind root = RootCanvasKind.Main, ContainerPlacementContext? host = null) => new(new CanvasMapping(document, root, view), context, authoredScope, host);
    /// <summary>Post-projection editor camera. Source coordinates, including billboard heights, stay authored.</summary>
    public static CanvasMapping CreateViewing(SceneDocument document, CanvasViewTransform view, RootCanvasKind root = RootCanvasKind.Main)
        => new(document, root, view);
    /// <summary>Maps an editable source plane through its placement in the displayed root canvas without changing either document.</summary>
    public static CanvasMapping CreateView(SceneDocument rootDisplay, LayerPlacement sourceToRoot, RootCanvasKind root = RootCanvasKind.Main,
        CanvasViewTransform? view = null)
    {
        ArgumentNullException.ThrowIfNull(rootDisplay);
        if (!sourceToRoot.IsValid) throw new ArgumentException("The editing view requires an invertible source placement.", nameof(sourceToRoot));
        return new(new CanvasMapping(rootDisplay, root, view), sourceToRoot);
    }
    public PointD ToScreen(PointD point) => PlaneToScreen.TransformPoint(point);
    public bool IsVisible(PointD plane) => ViewRoot is { } root ? root.IsVisible(ViewPlacement.PlaneTransform.TransformPoint(plane)) : Safety.IsPlaneSafe(plane);
    public bool IsScreenSafe(PointD point) => ViewRoot?.IsScreenSafe(point) ?? Safety.IsScreenSafe(outputView?.ToCanvas(point) ?? point);
    public bool TryToPlane(PointD point, out PointD plane)
    {
        if (ViewRoot is not { } root) return Safety.TryToPlane(outputView?.ToCanvas(point) ?? point, out plane);
        plane = default;
        if (!root.TryToPlane(point, out var rootPoint)) return false;
        plane = FromRootPoint(rootPoint); return double.IsFinite(plane.X) && double.IsFinite(plane.Y);
    }
    public Projective2D ElementToScreen(CanvasElement element) => surfaceRoot is { } surface
        ? element.BillboardSurface is not null ? surface.ElementToScreen(surfaceHost?.ResolveWorld(element) ?? element) : PlaneToScreen.Compose(ElementGeometry.LocalToPlane(element)) : ViewRoot is { } root
        ? root.ElementToScreen(ToRootElement(element)) : BillboardGeometry.ElementToTarget(element, PlaneToScreen);
    public bool TryGetDepthScale(PointD anchor, out double scale)
    {
        scale = 0;
        if (ViewRoot is { } root)
        {
            if (!root.TryGetDepthScale(ViewPlacement.PlaneTransform.TransformPoint(anchor), out double depth)) return false;
            scale = depth * ViewPlacement.ElevationScale; return double.IsFinite(scale) && scale != 0;
        }
        return IsVisible(anchor) && BillboardGeometry.TryDepthScale(PlaneToScreen, anchor, out scale);
    }
    internal CanvasElement ToRootElement(CanvasElement element)
    { var placed = element.Clone(); SceneGraph.ApplyPlacement(placed, ViewPlacement); return placed; }
    internal PointD FromRootPoint(PointD point) => viewInverse.PlaneTransform.TransformPoint(point);
    internal bool TryFromRootPlacement(BillboardPlacement root, out BillboardPlacement source)
    {
        source = new(FromRootPoint(root.Anchor), root.Height / ViewPlacement.ElevationScale,
            (viewInverse.PlaneTransform with { OffsetX = 0, OffsetY = 0 }).Compose(root.Linear));
        return double.IsFinite(source.Anchor.X) && double.IsFinite(source.Anchor.Y) && double.IsFinite(source.Height) &&
            LayerPlacement.Finite(source.Linear) && source.Linear.TryInverse(out _);
    }
    /// <summary>Tests the complete stroked local envelope. Billboards use their ground anchor, not their screen top.</summary>
    public bool IsElementSafe(CanvasElement element, bool includeStroke = true)
    {
        if (surfaceRoot is not null)
            return element.BillboardSurface is not null ? surfaceRoot.IsElementSafe(surfaceHost?.ResolveWorld(element) ?? element, includeStroke) :
                ElementToScreen(element).TryTransformBounds(ElementGeometry.StrokedLocalBounds(element, includeStroke), out var surfaceBounds) &&
                double.IsFinite(surfaceBounds.Width) && double.IsFinite(surfaceBounds.Height) && Math.Abs(surfaceBounds.X) < CanvasProjectionSafety.MaximumCoordinate && Math.Abs(surfaceBounds.Y) < CanvasProjectionSafety.MaximumCoordinate;
        if (ViewRoot is { } root) return root.IsElementSafe(ToRootElement(element), includeStroke);
        var local = ElementGeometry.StrokedLocalBounds(element, includeStroke);
        if (element.IsBillboard)
            return TryGetDepthScale(element.BillboardAnchor, out _) &&
                ElementToScreen(element).TryTransformBounds(local, out var projected) &&
                double.IsFinite(projected.Width) && double.IsFinite(projected.Height) &&
                Math.Abs(projected.Left) <= CanvasProjectionSafety.MaximumCoordinate && Math.Abs(projected.Right) <= CanvasProjectionSafety.MaximumCoordinate &&
                Math.Abs(projected.Top) <= CanvasProjectionSafety.MaximumCoordinate && Math.Abs(projected.Bottom) <= CanvasProjectionSafety.MaximumCoordinate;
        var placement = ElementGeometry.LocalToPlane(element);
        PointD[] corners = [new(local.Left, local.Top), new(local.Right, local.Top), new(local.Right, local.Bottom), new(local.Left, local.Bottom)];
        return corners.All(p => placement.Denominator(p) > 0 && placement.TryTransformPoint(p, out var plane) && IsVisible(plane));
    }
    public bool TryGetEqualDepthLine(PointD screenPoint, out BillboardDepthLine line) => BillboardGeometry.TryEqualDepthLine(this, screenPoint, out line);
    public bool TryGetBillboardAnchor(BillboardDepthLine line, PointD screenCenter, out PointD anchor, out double height)
        => BillboardGeometry.TryAnchor(this, line, screenCenter, out anchor, out height);
    public RectD ProjectedBounds(CanvasElement element, bool includeStroke = true)
    {
        if (surfaceRoot is not null) return ElementToScreen(element).TransformBounds(ElementGeometry.StrokedLocalBounds(element, includeStroke));
        if (ViewRoot is { } root) return root.ProjectedBounds(ToRootElement(element), includeStroke);
        if (element.IsBillboard)
        {
            if (!TryGetDepthScale(element.BillboardAnchor, out _)) return default;
            return ElementToScreen(element).TryTransformBounds(ElementGeometry.StrokedLocalBounds(element, includeStroke), out var billboardBounds) ? billboardBounds : default;
        }
        if (PlaneToScreen.M31 != 0 || PlaneToScreen.M32 != 0 || PlaneToScreen.M33 <= 0)
        {
            var planeBounds = ElementGeometry.Bounds(element, includeStroke);
            if (PlaneToScreen.Denominator(new(planeBounds.Left, planeBounds.Top)) <= 0 &&
                PlaneToScreen.Denominator(new(planeBounds.Right, planeBounds.Top)) <= 0 &&
                PlaneToScreen.Denominator(new(planeBounds.Right, planeBounds.Bottom)) <= 0 &&
                PlaneToScreen.Denominator(new(planeBounds.Left, planeBounds.Bottom)) <= 0) return default;
        }
        return ElementToScreen(element).TryTransformBounds(ElementGeometry.StrokedLocalBounds(element, includeStroke), out var bounds) ? bounds : viewport;
    }
}
