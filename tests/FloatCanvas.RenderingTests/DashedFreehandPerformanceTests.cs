using System.Diagnostics;
using FloatCanvas.Core;
using FloatCanvas.Rendering;
using SkiaSharp;

internal static class DashedFreehandPerformanceTests
{
    internal static void Run(Action<string, bool> check)
    {
        Coverage(check);
        GrowingHighlighter(check);
        using var surface = SKSurface.Create(new SKImageInfo(1280, 720));
        var assets = new AssetLibrary();
        foreach (var kind in new[] { ElementKind.Freehand, ElementKind.Highlighter })
        {
            using var renderer = new SceneRenderer();
            var element = new CanvasElement
            {
                Kind = kind, Points = Enumerable.Range(0, 24).Select(Point).ToList(),
                Style = new() { Stroke = kind == ElementKind.Highlighter ? 0x8000CC88u : 0xFF00CC88u,
                    StrokeWidth = kind == ElementKind.Highlighter ? 12 : 4, StrokePattern = StrokePattern.Dashed }
            };
            var scene = new SceneDocument { Viewport = new(0, 0, 1280, 720), Elements = [element] };
            Draw(); // Warm both native stroke construction and raster drawing.
            element.Points = Enumerable.Range(0, 500).Select(Point).ToList();
            element.Style.StrokePattern = StrokePattern.Solid;
            double solid = Time(Draw);
            element.Style.StrokePattern = StrokePattern.Dashed;
            double switched = Time(Draw);
            long built = BuildCount();
            Draw();
            check(kind + " unchanged dashed strokes reuse cached coverage", BuildCount() == built);
            var append = new List<double>();
            for (int i = 500; i < 503; i++)
            {
                element.Points.Add(Point(i));
                append.Add(Time(Draw));
            }
            check(kind + " appending points updates dashed coverage", BuildCount() == built + 3);
            // Generous frame-cost guard: catches the second-long global path operation
            // while allowing scheduler noise and slower CI hardware.
            double limit = Math.Max(100, solid * 50), median = append.Order().ElementAt(1);
            Console.WriteLine($"DASH_COST {kind} solid={solid:F3}ms switch={switched:F3}ms appendMedian={median:F3}ms limit={limit:F3}ms");
            check(kind + " switching a 500-point curve to dashed avoids a long UI-thread stall", switched < limit);
            check(kind + " appending to a 500-point dashed curve avoids a long UI-thread stall", median < limit);
            element.Points = Enumerable.Range(0, 2000).Select(Point).ToList();
            Draw();
            using var pixels = surface.PeekPixels();
            check(kind + " long self-crossing dashed strokes render visible ink without a path-operation failure",
                pixels.GetPixelSpan().ContainsAnyExcept((byte)0));

            long BuildCount() => kind == ElementKind.Highlighter ? renderer.HighlighterRasterBuildCount : renderer.PathBuildCount;

            void Draw()
            {
                surface.Canvas.Clear(SKColors.Transparent);
                renderer.Draw(surface.Canvas, scene, assets, includeBackground: false, includeCanvasBackground: false, includeGrid: false);
                surface.Canvas.Flush();
            }
        }
    }

    private static void GrowingHighlighter(Action<string, bool> check)
    {
        using var surface = SKSurface.Create(new SKImageInfo(1280, 720));
        var assets = new AssetLibrary();
        foreach (var pattern in new[] { StrokePattern.Dashed, StrokePattern.DashDot })
        {
            using var renderer = new SceneRenderer();
            var stroke = new CanvasElement { Kind = ElementKind.Highlighter,
                Style = new() { StrokeWidth = 64, HighlighterTip = HighlighterTip.Flat, HighlighterTipAngle = -45.58,
                    StrokePattern = pattern }, Points = Enumerable.Range(0, 512).Select(Point).ToList() };
            var scene = new SceneDocument { Elements = [stroke], Viewport = new(0, 0, 1280, 720) };
            void Draw()
            {
                surface.Canvas.Clear(SKColors.Transparent);
                renderer.Draw(surface.Canvas, scene, assets, includeBackground: false, includeCanvasBackground: false, includeGrid: false);
                surface.Canvas.Flush();
            }
            Draw();
            var costs = new List<double>();
            for (int i = 512; i < 537; i++) { stroke.Points.Add(Point(i)); costs.Add(Time(Draw)); }
            double median = costs.Order().ElementAt(costs.Count / 2);
            Console.WriteLine($"GROWING_INK {pattern} appendMedian={median:F3}ms max={costs.Max():F3}ms");
            check($"wide flat {pattern} avoids rerasterizing a long stroke on every appended point", median < 16.67);

            // A slowly moving nib spends consecutive frames near an unfinished dash cut.
            // A median on widely spaced points alone misses periodic long stalls here.
            stroke.Points.Clear();
            costs.Clear();
            for (int i = 0; i < 740; i++)
            {
                double t = i * .8 / 500;
                stroke.Points.Add(new(640 + 500 * Math.Sin(t), 360 + 300 * Math.Sin(1.5 * t)));
                var cost = Time(Draw);
                if (i >= 100) costs.Add(cost);
            }
            double p99 = costs.Order().ElementAt((int)(costs.Count * .99));
            Console.WriteLine($"DENSE_INK {pattern} appendP99={p99:F3}ms");
            check($"dense flat {pattern} updates keep dash cuts responsive", p99 < 16.67);
        }

        // Compare with a cold render after each edit, including endpoint retraction,
        // dash/dot boundaries, overlapping tiles, repeated samples and batched input.
        using var live = SKSurface.Create(new SKImageInfo(240, 160));
        using var reference = SKSurface.Create(new SKImageInfo(240, 160));
        foreach (var tip in Enum.GetValues<HighlighterTip>())
        foreach (var pattern in new[] { StrokePattern.Dashed, StrokePattern.DashDot, StrokePattern.Dotted })
        {
            using var incremental = new SceneRenderer();
            using var cold = new SceneRenderer { CacheByteLimit = 0 };
            var layer = new CanvasElement { Kind = ElementKind.Highlighter, Style = new() { StrokeWidth = 16,
                HighlighterTip = tip, HighlighterTipAngle = -42, StrokePattern = pattern, Stroke = 0xC56FD02Fu } };
            var doc = new SceneDocument { Elements = [layer], Viewport = new(0, 0, 240, 160) };
            void Compare()
            {
                live.Canvas.Clear(SKColors.Transparent); reference.Canvas.Clear(SKColors.Transparent);
                incremental.Draw(live.Canvas, doc, assets); cold.Draw(reference.Canvas, doc, assets);
                using var a = live.PeekPixels(); using var b = reference.PeekPixels();
                if (!a.GetPixelSpan().SequenceEqual(b.GetPixelSpan()))
                    throw new InvalidOperationException($"Incremental {tip} {pattern} differs at {layer.Points.Count} samples");
            }
            foreach (var p in new PointD[] { new(8, 80), new(8, 80), new(47,80), new(55,80), new(56,80),
                new(57,80), new(72,80), new(73,80), new(75,75), new(46,67), new(14,83), new(203,90), new(26,76) })
            { layer.Points.Add(p); Compare(); }
            layer.Points.AddRange([new(12,70), new(170,55), new(10,70)]); Compare();
            layer.Points[^1] = new(140, 100); Compare();
            layer.Transform = Affine2D.Scale(.83, .91); Compare();
            layer.Points.Add(new(18, 55)); Compare();
            // Return through existing ink with a mark longer than the recent checkpoint window.
            layer.Points.Clear();
            for (int i = 0; i < 485; i++)
            {
                layer.Points.Add(new(22 + (i < 330 ? i : 660 - i) * .18, 74 + 3 * Math.Sin(i * .02)));
                if (i % 7 == 0 || i >= 460) Compare();
            }
            check($"{tip} {pattern} incremental ink matches cold rendering after every edit", true);
        }
    }

    private static void Coverage(Action<string, bool> check)
    {
        using var renderer = new SceneRenderer();
        foreach (var kind in new[] { ElementKind.Freehand, ElementKind.Highlighter })
        foreach (byte alpha in new byte[] { 255, 89 })
        {
            byte expectedAlpha = kind == ElementKind.Highlighter ? (byte)Math.Round(alpha * .35) : alpha;
            int edgeAlpha = kind == ElementKind.Highlighter ? (int)Math.Round(expectedAlpha * .46) : expectedAlpha;
            var element = new CanvasElement
            {
                Kind = kind, Points = [new(20, 40), new(68, 40)],
                Style = new() { Stroke = (uint)alpha << 24 | 0x00CC3311u, StrokeWidth = 8, StrokePattern = StrokePattern.Dashed }
            };
            var scene = new SceneDocument { Viewport = new(0, 0, 120, 100), Elements = [element] };
            using (var ink = Render())
            {
                check($"{kind} alpha {alpha} retains round dash ends and transparent gaps", ink.GetPixel(38, 40).Alpha >= edgeAlpha &&
                    ink.GetPixel(39, 36).Alpha == 0 && ink.GetPixel(47, 40).Alpha == 0 && ink.GetPixel(49, 40).Alpha >= edgeAlpha);
                check($"{kind} alpha {alpha} retains the original round endpoint caps", ink.GetPixel(17, 40).Alpha >= edgeAlpha * .8 && ink.GetPixel(70, 40).Alpha >= edgeAlpha * .8);
                if (kind == ElementKind.Highlighter)
                {
                    element.Points = Enumerable.Range(0, 97).Select(i => new PointD(20 + .5 * i, 40)).ToList();
                    using var dense = Render();
                    check("a densely sampled round highlighter keeps both straight dash cuts",
                        dense.Pixels.Zip(ink.Pixels, (a, b) => Math.Abs(a.Alpha - b.Alpha)).Max() <= 1);
                }
            }
            element.Points = [new(20, 20), new(32, 20), new(32, 60)];
            using (var ink = Render())
                check($"{kind} alpha {alpha} retains the round corner without filling its next dash gap", ink.GetPixel(33, 18).Alpha >= edgeAlpha && ink.GetPixel(32, 31).Alpha == 0);
            element.Points = [new(20, 20), new(34, 20), new(20, 20)];
            using (var ink = Render())
                check($"{kind} alpha {alpha} retains the round join at a reversing corner", ink.GetPixel(36, 20).Alpha >= edgeAlpha * .8);
            element.Points = [new(20, 20), new(90, 70), new(20, 70), new(90, 20)];
            CheckCrossing("self-crossings");
            element.Transform = Affine2D.Translation(4, 12).Compose(Affine2D.Scale(.9, .65));
            element.ProjectivePlacement = new(1, .05, 0, -.03, 1, 0, .001, .0002, 1);
            CheckCrossing("projected nonuniform self-crossings");

            void CheckCrossing(string name)
            {
                using var ink = Render();
                int maximum = 0, missed = 0;
                for (int y = 0; y < ink.Height; y++)
                for (int x = 0; x < ink.Width; x++)
                {
                    int coverage = ink.GetPixel(x, y).Alpha;
                    maximum = Math.Max(maximum, coverage);
                    if (coverage >= expectedAlpha * .95 && !ElementGeometry.HitTest(element, new(x + .5, y + .5), 0)) missed++;
                }
                if (kind == ElementKind.Freehand)
                    check($"{kind} alpha {alpha} {name} apply ink alpha only once", maximum == expectedAlpha);
                else
                {
                    double doubleCoat = expectedAlpha + expectedAlpha * (1 - expectedAlpha / 255d);
                    check($"{kind} alpha {alpha} {name} preserve normal ink and allow layered ink", maximum >= expectedAlpha && maximum <= doubleCoat + 1);
                }
                check($"{kind} alpha {alpha} {name} remain selectable with zero tolerance", missed == 0);
            }

            SKBitmap Render() => SKBitmap.Decode(renderer.ExportPng(scene, new(), true));
        }
    }

    private static PointD Point(int i) => new(640 + 500 * Math.Sin(i * .012), 360 + 250 * Math.Sin(i * .017));
    private static double Time(Action draw)
    {
        long start = Stopwatch.GetTimestamp(); draw();
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }
}
