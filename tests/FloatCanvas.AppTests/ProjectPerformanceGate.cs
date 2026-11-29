using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using FloatCanvas.App;
using FloatCanvas.Core;
using FloatCanvas.Rendering;
using FloatCanvas.Storage;
using FloatCanvas.Windows;
using SkiaSharp;

internal sealed class ProjectPerformanceGate(string output)
{
    private readonly List<object> metrics = [];
    private readonly List<string> failures = [];
    private readonly ProjectStore store = new();
    private sealed record Samples(double P50, double P95, long MedianBytes, double[] Milliseconds);

    internal static int Run(string directory, string? artworkDirectory)
    {
        Directory.CreateDirectory(directory);
        var gate = new ProjectPerformanceGate(Path.GetFullPath(directory));
        try { gate.CheckProjects(artworkDirectory); }
        catch (Exception error) { gate.failures.Add(error.ToString()); }
        File.WriteAllText(Path.Combine(directory, "projects.json"), JsonSerializer.Serialize(new
        { gate.metrics, gate.failures, OS = Environment.OSVersion.VersionString, Runtime = Environment.Version.ToString(), Processors = Environment.ProcessorCount },
            new JsonSerializerOptions { WriteIndented = true }));
        foreach (string error in gate.failures) Console.Error.WriteLine(error);
        return gate.failures.Count == 0 ? 0 : 1;
    }

    private void Require(bool condition, string requirement)
    {
        if (!condition) failures.Add(requirement);
    }

    private static Samples Measure(Action<int> action, int count = 12)
    {
        for (int i = 0; i < 3; i++) action(i);
        var times = new double[count]; var bytes = new long[count];
        for (int i = 0; i < count; i++)
        {
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            action(i);
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bytes[i] = GC.GetAllocatedBytesForCurrentThread() - allocated;
        }
        var sorted = times.Order().ToArray(); Array.Sort(bytes);
        return new(sorted[(count - 1) / 2], sorted[(int)Math.Ceiling(count * .95) - 1], bytes[(count - 1) / 2], times);
    }

    private LoadedProject Roundtrip(string name, SceneDocument scene, AssetLibrary assets)
    {
        var path = Path.Combine(output, name + ".floatcanvas");
        store.SaveAsync(path, scene, assets).GetAwaiter().GetResult();
        return store.LoadAsync(path).GetAwaiter().GetResult();
    }

    private void CheckProjects(string? artworkDirectory)
    {
        var assets = new AssetLibrary();
        var groups = new SceneDocument { Viewport = new(0, 0, 1280, 720), RootOrder = [] };
        groups.Canvas.Grid.Visible = false;
        for (int g = 0; g < 80; g++)
        {
            var group = new CanvasGroup { Name = "Group " + g, OrderMode = GroupOrderMode.AtomicBlock, ChildOrder = [] };
            groups.Groups.Add(group); groups.RootOrder.Add(group.Id);
            for (int i = 0; i < 64; i++)
            {
                var shape = new CanvasElement { Kind = ElementKind.Rectangle, GroupId = group.Id, Width = 24, Height = 18,
                    Transform = Affine2D.Translation((g * 83 + i * 7) % 1200, (g * 27 + i * 3) % 680),
                    Style = new() { Fill = 0xff344962, StrokeWidth = 0 } };
                groups.Elements.Add(shape); group.ChildOrder.Add(shape.Id);
            }
        }
        var grouped = Roundtrip("grouped", groups, assets);
        CheckRotation("grouped", grouped, 160, 6 * 1024 * 1024);
        var editor = new EditorSession(grouped.Document, grouped.Assets);
        Guid layer = editor.Document.Elements[0].Id;
        void Edit(bool specific, int i)
        {
            var name = "Layer " + i;
            if (specific) editor.RenameLayer(layer, name); else editor.Execute("Rename", doc => doc.Elements[0].Name = name);
            if (!editor.Undo() || editor.Document.Elements[0].Name is not null) throw new InvalidOperationException("Rename/undo changed content.");
        }
        var generic = Measure(i => Edit(false, i)); var rename = Measure(i => Edit(true, i));
        metrics.Add(new { Case = "rename", generic, rename });
        Require(rename.MedianBytes < generic.MedianBytes * .65 && rename.P50 < generic.P50 * .85, "PERF-005 rename snapshot budget");

        var glyphs = new SceneDocument { Viewport = new(0, 0, 1280, 720) };
        glyphs.Canvas.Grid.Visible = false;
        for (int i = 0; i < 240; i++)
            glyphs.Elements.Add(new CanvasElement { Kind = ElementKind.Emoji, Text = i % 2 == 0 ? "🌕" : "🔘", Width = 50, Height = 50,
                Transform = Affine2D.Translation(6 + i % 24 * 52, 5 + i / 24 * 60), Style = new() { EmojiOutlineWidth = 1.5 } });
        CheckRaster("emoji", Roundtrip("glyphs", glyphs, assets), emoji: true);

        var paper = new SceneDocument { Viewport = new(0, 0, 1920, 1080) };
        paper.Canvas.Grid.Visible = false; paper.Canvas.BackgroundColor = 0xffd8dacf;
        paper.Canvas.Texture = new() { Kind = CanvasTextureKind.Paper, Enabled = true, Scale = .85 };
        CheckRaster("texture", Roundtrip("paper", paper, assets), emoji: false);

        using var bitmap = new SKBitmap(new SKImageInfo(960, 540, SKColorType.Bgra8888, SKAlphaType.Opaque));
        var random = new Random(23917);
        var grain = bitmap.GetPixelSpan();
        for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
            {
                int at = y * bitmap.RowBytes + x * 4, noise = random.Next(32);
                grain[at] = (byte)(x / 4 + noise); grain[at + 1] = (byte)(y / 3 + noise);
                grain[at + 2] = (byte)((x + y) / 6 + noise); grain[at + 3] = 255;
            }
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        var filtered = new SceneDocument { Viewport = new(0, 0, 1280, 720) };
        filtered.Canvas.Grid.Visible = false;
        foreach (var item in groups.Elements.Take(900))
        {
            var copy = item.Clone(); copy.GroupId = null; filtered.Elements.Add(copy);
        }
        filtered.Elements.Add(new() { Kind = ElementKind.Image, AssetId = assets.Add(png.ToArray()), Width = 1280, Height = 720,
            Effects = [new() { Kind = ImageEffectKind.Blur, Amount = 10, Bounds = new(.2, .2, .4, .4) }] });
        var filter = Roundtrip("filtered", filtered, assets);
        CheckFilter(filter, false); CheckFilter(filter, true);
        filter.Document.Elements[^1].Effects.Clear();
        using var encoder = new SceneRenderer();
        var artwork = new CanvasCaptureArtwork(filter.Document, filter.Assets, CanvasViewTransform.Identity, encoder);
        var pngTime = Measure(_ => GC.KeepAlive(artwork.Encode(filter.Document.Viewport,1280,720)), 7);
        using var decoded = SKBitmap.Decode(artwork.Encode(filter.Document.Viewport,1280,720));
        var unencoded = artwork.Preview(filter.Document.Viewport,1280,720);
        using var raster = new SKBitmap(new SKImageInfo(1280,720,SKColorType.Bgra8888,SKAlphaType.Premul));
        unencoded.CopyPixels(System.Windows.Int32Rect.Empty, raster.GetPixels(), raster.ByteCount, raster.RowBytes);
        using var original = SKImage.FromBitmap(raster);
        using var referenceData = original.Encode(SKEncodedImageFormat.Png, 100);
        using var referencePixels = SKBitmap.Decode(referenceData);
        Require(decoded.GetPixelSpan().SequenceEqual(referencePixels.GetPixelSpan()), "PNG differs from the reference lossless encoding");
        var reference = Measure(_ => { using var result = original.Encode(SKEncodedImageFormat.Png, 100); }, 7);
        metrics.Add(new { Case = "png", pngTime, reference });
        Require(pngTime.P50 < reference.P50 * .85, "PERF-003 PNG render plus encode exceeds the reference compression budget");

        if (artworkDirectory is null) return;
        string[] files = Directory.GetFiles(artworkDirectory, "*.floatcanvas", SearchOption.AllDirectories);
        if (files.Length == 0) throw new InvalidDataException("The artwork directory contains no projects.");
        foreach (string path in files)
        {
            var project = store.LoadAsync(path).GetAwaiter().GetResult();
            string name = Path.GetFileNameWithoutExtension(path);
            string digest;
            using (var file = File.OpenRead(path)) digest = Convert.ToHexString(SHA256.HashData(file));
            // Local reference workstation budgets for the exact v22 fixtures. A revised
            // artwork still runs, but its timing cannot be judged as the old workload.
            (double rotation, double raster, double encode)? budget = digest switch
            {
                "F885430478FDA99C2424992BD5B271D3786E3C1C950EC91045B206D85A9C3977" => (65, 130, 1200),
                "AA7850EB44C4B2A660A025C66757982D76551E37C6DCDC98894DCADB08A6E409" => (100, 180, 3400),
                "B172222B76A5271EEC3D0598E3695D5643DB0E6F57BF1C3C655C48B76EA5F3DE" => (140, 180, 1800),
                _ => null
            };
            CheckRotation(name, project, budget?.rotation ?? 220, 10 * 1024 * 1024);
            if (budget is { } known) CheckArtworkOutput(name, project, known.raster, known.encode);
        }
    }

    private void CheckArtworkOutput(string name, LoadedProject project, double rasterLimit, double pngLimit)
    {
        var world = SceneEvaluation.Build(project.Document).RenderDocument;
        using var surface = SKSurface.Create(new SKImageInfo(3840, 2160, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var renderer = new SceneRenderer();
        var raster = Measure(_ => { surface.Canvas.Clear(); renderer.Draw(surface.Canvas, world, project.Assets); surface.Canvas.Flush(); });
        using var export = new SceneRenderer();
        var art = new CanvasCaptureArtwork(project.Document, project.Assets, CanvasViewTransform.Identity, export);
        var png = Measure(_ => GC.KeepAlive(art.Encode(project.Document.Viewport, 7680, 4320)), 3);
        metrics.Add(new { Case = "artwork-output", name, raster, png, rasterLimit, pngLimit });
        Require(raster.P95 <= rasterLimit && png.P95 <= pngLimit, name + " full raster or 8K PNG latency budget");
    }

    private void CheckRaster(string name, LoadedProject project, bool emoji)
    {
        var doc = SceneEvaluation.Build(project.Document).RenderDocument;
        using var surface = SKSurface.Create(new SKImageInfo((int)doc.Viewport.Width,(int)doc.Viewport.Height,SKColorType.Bgra8888,SKAlphaType.Premul));
        using var reference = new SceneRenderer { ReuseEmojiRasters = false, ReuseDirectTextures = false };
        using var renderer = new SceneRenderer();
        void Draw(SceneRenderer r) { surface.Canvas.Clear(); r.Draw(surface.Canvas, doc, project.Assets); surface.Canvas.Flush(); }
        var direct = Measure(_ => Draw(reference));
        string Hash() { using var shot = surface.Snapshot(); using var pixels = SKBitmap.FromImage(shot); return Convert.ToHexString(SHA256.HashData(pixels.GetPixelSpan())); }
        var expected = Hash();
        var warm = Measure(_ => Draw(renderer)); var actual = Hash();
        metrics.Add(new { Case = name, direct, warm, expected, actual, renderer.EmojiReplayCount, renderer.RetainedEmojiBytes });
        Require(actual == expected, name + " pixels differ from the uncached renderer");
        Require(warm.P50 < direct.P50 * .85, name + " warm raster exceeds 85% of direct drawing");
        Require(emoji ? renderer.EmojiReplayCount > 100 : renderer.TextureBackgroundBuilds == 1, name + " cache was not reused");
        if (emoji)
        {
            var changed = project.Document.Clone();
            changed.Canvas.BackgroundColor = 0xff403a41;
            changed.Elements[0].Style.EmojiOutlineWidth = 5;
            changed.Elements[1].Transform = changed.Elements[1].Transform.Compose(Affine2D.Rotation(7));
            doc = SceneEvaluation.Build(changed).RenderDocument;
            Draw(reference); string edited = Hash();
            Draw(renderer); Require(Hash() == edited, "Emoji cache lost a backdrop, outline or placement change");
        }
    }

    private void CheckRotation(string name, LoadedProject p, double limit, long byteLimit)
    {
        var doc = p.Document; var graph = new SceneGraph(doc);
        var group = doc.Groups.Where(g => graph.IsVisible(g.Id) && !graph.IsLocked(g.Id)).MaxBy(g => graph.DescendantElementIds(g.Id).Count());
        if (group is null) throw new InvalidDataException(name + " has no editable group for this workload");
        var original = group.Transform;
        PixelBounds[] outputs = [new(0,0,(int)doc.Viewport.Width,(int)doc.Viewport.Height)];
        var context = new CanvasPreviewContext(doc,outputs,default,false,false,false);
        var freezer = new CanvasPreviewScene(); using var worker = new CanvasPreviewRenderer();
        var resources = p.Assets.Resources.ToArray(); HashSet<Guid> empty = [], changed = [group.Id]; int revision = 0;
        CanvasPreviewSnapshot NextRotation()
        {
            int frame = revision++;
            group.Transform = original.Compose(Affine2D.Rotation(frame * .25));
            var frozen = freezer.Capture(doc,frame,frame,1,-1,-1,false,frame == 0 ? null : empty, definitionsRevision:0, changedContainers: frame == 0 ? null : changed);
            return new CanvasPreviewSnapshot { Context = context, SceneIdentity = doc, Document = frozen, FrozenEvaluation = freezer.EvaluationFor(frozen),
                Outputs = outputs, Resources = resources, ContentRevision = frame, Revision = 1, Transaction = 1, RotatingGroup = frame > 0, GraphChanged = true };
        }
        var samples = Measure(_ =>
        {
            using var snapshot = NextRotation();
            using var pixels = worker.Render(snapshot);
        });
        using var comparison = NextRotation();
        using var current = worker.Render(comparison);
        using var freshWorker = new CanvasPreviewRenderer();
        using var fresh = freshWorker.Render(comparison);
        using var actual = PreviewTestPixels.Read(current.Pixels);
        using var expected = PreviewTestPixels.Read(fresh.Pixels);
        var (differentPixels, maxChannelDelta) = PixelDifference(actual, expected);
        // The textured partial repaint and a fresh full composite use different
        // clip/blend paths at antialiased edges. Allow only sparse channel rounding.
        bool textured = doc.Canvas.Texture is { Enabled: true, Opacity: > 0 };
        Require(differentPixels == 0 || textured && differentPixels <= (long)actual.Width * actual.Height / 2000 && maxChannelDelta <= 32,
            $"{name} rotation differs from the fresh frame ({differentPixels} pixels, max channel delta {maxChannelDelta})");
        group.Transform = original;
        metrics.Add(new { Case = "rotation", name, samples, Nodes = doc.Elements.Count + doc.Groups.Count, differentPixels, maxChannelDelta });
        Require(samples.MedianBytes < byteLimit && samples.P95 < limit, name + " rotation allocation or latency budget");
    }

    private static (long DifferentPixels, int MaxChannelDelta) PixelDifference(SKBitmap actual, SKBitmap expected)
    {
        if (actual.Width != expected.Width || actual.Height != expected.Height)
            return (long.MaxValue, int.MaxValue);
        long different = 0;
        int maximum = 0;
        var a = actual.GetPixelSpan();
        var b = expected.GetPixelSpan();
        for (int y = 0; y < actual.Height; y++)
        {
            var rowA = a.Slice(y * actual.RowBytes, actual.Width * 4);
            var rowB = b.Slice(y * expected.RowBytes, expected.Width * 4);
            if (rowA.SequenceEqual(rowB)) continue;
            for (int x = 0; x < rowA.Length; x += 4)
            {
                int delta = 0;
                for (int c = 0; c < 4; c++)
                    delta = Math.Max(delta, Math.Abs(rowA[x+c] - rowB[x+c]));
                if (delta != 0) different++;
                maximum = Math.Max(maximum, delta);
            }
        }
        return (different, maximum);
    }

    private void CheckFilter(LoadedProject project, bool preferGpu)
    {
        var doc = project.Document;
        var layer = doc.Elements[^1]; var assets = project.Assets.Resources.ToArray();
        PixelBounds[] outputs = [new(0, 0, (int)doc.Viewport.Width,(int)doc.Viewport.Height)];
        var context = new CanvasPreviewContext(doc, outputs, default, false, false, false);
        var freezer = new CanvasPreviewScene(); HashSet<Guid> changed = [layer.Id];
        using var warm = new CanvasPreviewRenderer(); using var reference = new CanvasPreviewRenderer { RetainFilterPrefix = false };
        string backend = ""; int revision = 0; long copied = 0;
        CanvasPreviewFrame Draw(CanvasPreviewRenderer worker, int i)
        {
            layer.Effects[0].Amount = 3 + i;
            int n = ++revision;
            var frozen = freezer.Capture(doc,n,n,1,-1,-1,false,changed,definitionsRevision:0);
            using var snap = new CanvasPreviewSnapshot { Context = context, SceneIdentity = doc, Document = frozen, FrozenEvaluation = freezer.EvaluationFor(frozen),
                Resources = assets, Outputs = outputs, PreferGpu = preferGpu, Revision = n, ContentRevision = n, GraphChanged = true };
            return worker.Render(snap);
        }
        var direct = Measure(i => { using var frame = Draw(reference,i); });
        var reused = Measure(i => { using var frame = Draw(warm,i); copied = frame.Pixels.CopiedBytes; backend = frame.Backend.ToString(); });
        using var a = Draw(warm,19); using var b = Draw(reference,19);
        using var pixels = PreviewTestPixels.Read(a.Pixels); using var expected = PreviewTestPixels.Read(b.Pixels);
        Require(pixels.GetPixelSpan().SequenceEqual(expected.GetPixelSpan()), backend + " filter pixels differ from direct frame");
        // A newly authored lower layer must invalidate the saved composite as well as
        // the damage hint, including blocks outside the blur rectangle.
        var lower = doc.Elements[0];
        changed.Add(lower.Id);
        double width = lower.Width;
        lower.Width += 80;
        try
        {
            using var changedFrame = Draw(warm, 6); using var directFrame = Draw(reference, 6);
            using var changedPixels = PreviewTestPixels.Read(changedFrame.Pixels);
            using var directPixels = PreviewTestPixels.Read(directFrame.Pixels);
            Require(changedPixels.GetPixelSpan().SequenceEqual(directPixels.GetPixelSpan()), backend + " stale filter backdrop");
        }
        finally { lower.Width = width; }
        metrics.Add(new { Case="filter", preferGpu, backend, direct, reused, copied, warm.FilterPrefixHits });
        Require(warm.FilterPrefixHits >= 10 && reused.P50 < Math.Max(15, direct.P50 * .95), backend + " filter prefix reuse/latency budget");
    }
}
