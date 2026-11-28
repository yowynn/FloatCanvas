using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace FloatCanvas.Core;

/// <summary>Ordered brush dabs in capture coordinates. BrushToUnit preserves the full projected footprint.</summary>
public sealed class EraseMaskStroke
{
    public Projective2D BrushToUnit { get; }
    public double Radius { get; }
    public double Hardness { get; }
    public double Flow { get; }
    public bool Restore { get; }
    public ImmutableList<PointD> Points { get; }
    [JsonIgnore] public object Gesture { get; }
    [JsonIgnore] public RectD CenterBounds { get; }
    internal bool FiniteBrush { get; }

    [JsonConstructor]
    public EraseMaskStroke(Projective2D brushToUnit, double radius, double hardness, double flow,
        bool restore, ImmutableList<PointD> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        (BrushToUnit, Radius, Hardness, Flow, Restore, Points) = (brushToUnit, radius, hardness, flow, restore, points);
        Gesture = new();
        FiniteBrush = radius is > 0 and <= 512 && hardness is >= 0 and <= 1 && flow is > 0 and <= 1 &&
            brushToUnit.TryInverse(out _) && points.All(p => double.IsFinite(p.X) && double.IsFinite(p.Y));
        if (points.IsEmpty) return;
        var bounds = RectD.FromPoints(points[0], points[0]);
        foreach (var p in points) bounds = RectD.Union(bounds, RectD.FromPoints(p, p));
        CenterBounds = bounds;
    }

    private EraseMaskStroke(EraseMaskStroke prior, PointD point)
    {
        (BrushToUnit, Radius, Hardness, Flow, Restore, Gesture) =
            (prior.BrushToUnit, prior.Radius, prior.Hardness, prior.Flow, prior.Restore, prior.Gesture);
        FiniteBrush = prior.FiniteBrush && double.IsFinite(point.X) && double.IsFinite(point.Y);
        Points = prior.Points.Add(point);
        var box = RectD.FromPoints(point, point);
        CenterBounds = prior.Points.IsEmpty ? box : RectD.Union(prior.CenterBounds, box);
    }

    public EraseMaskStroke Append(PointD point) => new(this, point);
}

public sealed class LayerEraseMask
{
    public ImmutableList<EraseMaskStroke> Strokes { get; }
    [JsonIgnore] public long PointCount { get; }
    private readonly bool valid;

    [JsonConstructor]
    public LayerEraseMask(ImmutableList<EraseMaskStroke> strokes)
    {
        ArgumentNullException.ThrowIfNull(strokes);
        Strokes = strokes;
        PointCount = strokes.Sum(s => (long)(s?.Points.Count ?? 0));
        valid = !strokes.IsEmpty && PointCount <= SceneLimits.MaximumPathPoints &&
            strokes.All(s => s is { FiniteBrush: true, Points.IsEmpty: false });
    }

    private LayerEraseMask(LayerEraseMask? original, EraseMaskStroke stroke)
    {
        Strokes = (original?.Strokes ?? ImmutableList<EraseMaskStroke>.Empty).Add(stroke);
        PointCount = (original?.PointCount ?? 0) + stroke.Points.Count;
        valid = (original?.valid ?? true) && stroke.FiniteBrush && !stroke.Points.IsEmpty && PointCount <= SceneLimits.MaximumPathPoints;
        BrushBase = original?.Version ?? Unmasked;
    }

    private static readonly object Unmasked = new();
    private object Version { get; } = new();
    [JsonIgnore] private object? BrushBase { get; init; }
    public static LayerEraseMask WithStroke(LayerEraseMask? original, EraseMaskStroke stroke) =>
        new(original, stroke);

    // Runtime evidence that the only delta was produced by this brush gesture.
    public bool TryGetBrushDelta(LayerEraseMask? previous, out RectD brushArea)
    {
        brushArea = default;
        var stroke = Strokes[^1];
        int first;
        if (ReferenceEquals(BrushBase, previous?.Version ?? Unmasked)) first = 0;
        else if (previous is not null && previous.Strokes.Count == Strokes.Count &&
            ReferenceEquals(stroke.Gesture, previous.Strokes[^1].Gesture)) first = previous.Strokes[^1].Points.Count;
        else return false;
        if (first >= stroke.Points.Count) return false;
        brushArea = RectD.FromPoints(stroke.Points[first], stroke.Points[first]);
        for (int i = first + 1; i < stroke.Points.Count; i++)
            brushArea = RectD.Union(brushArea, RectD.FromPoints(stroke.Points[i], stroke.Points[i]));
        brushArea = brushArea.Inflate(stroke.Radius);
        return true;
    }

    public static Projective2D UnitToLocal(CanvasElement element)
    {
        var box = ElementGeometry.LocalBounds(element);
        return Projective2D.FromAffine(new(box.Width > 0 ? box.Width : 1, 0, 0,
            box.Height > 0 ? box.Height : 1, box.X, box.Y));
    }

    public bool IsValid() => valid;
}
