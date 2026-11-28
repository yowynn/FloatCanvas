using System.Diagnostics;
using System.IO;
using FloatCanvas.App;
using FloatCanvas.Core;
using FloatCanvas.Rendering;
using FloatCanvas.Storage;
using FloatCanvas.Windows;
using SkiaSharp;

internal static class LocalEraserTests
{
    private static CanvasElement Rect(int w, int h, uint color) => new() { Kind = ElementKind.Rectangle,
        Width = w, Height = h, Style = new() { Fill = color, Stroke = color, StrokeWidth = 0 } };
    private static EditorController Tool(EditorSession session, bool restore = false, double hardness = 100, double flow = 100)
    {
        var editor = new EditorController(session);
        editor.ApplyParameters(new() { Tool = EditorTool.Eraser, Eraser = new(true, restore, 32, hardness, flow) });
        return editor;
    }
    private static void Send(EditorController editor, OverlayPointerKind kind, double x, double y) =>
        editor.Pointer(new(kind, new(x, y), OverlayMouseButton.Left, OverlayModifiers.None));
    private static void Drag(EditorController editor, int x, int y, int end)
    {
        Send(editor, OverlayPointerKind.Down, x, y); Send(editor, OverlayPointerKind.Move, end, y); Send(editor, OverlayPointerKind.Up, end, y);
    }
    private static SKColor Pixel(SceneRenderer renderer, EditorSession session, int x, int y)
    {
        using var bitmap = new SKBitmap(1, 1);
        using var canvas = new SKCanvas(bitmap);
        canvas.Translate(-x, -y); renderer.Draw(canvas, session.Document, session.Assets, false, includeCanvasBackground: false, includeGrid: false);
        return bitmap.GetPixel(0,0);
    }
    internal static void Run(Action<string,bool> check)
    {
        var session = new EditorSession(new() { Viewport = new(0, 0, 500, 300) });
        var lower = Rect(200, 180, 0xff0000ff); var upper = Rect(200, 180, 0xffff0000);
        session.Add(lower); session.Add(upper); session.SetSelection([]);
        lower = session.Document.Elements[0]; upper = session.Document.Elements[1];
        var editor = Tool(session); using var renderer = new SceneRenderer();
        int undo = session.UndoCount;
        Drag(editor, 40, 40, 120);
        check("stroke locks to front leaf and retains both original elements", upper.EraseMask?.Strokes.Count == 1 && lower.EraseMask is null && session.Document.Elements.Count == 2);
        check("pixel reveals lower layer and outside is unchanged", Pixel(renderer,session,65,40) == SKColors.Blue && Pixel(renderer,session,65,65) == SKColors.Red);
        check("masked hole is selectable through", !renderer.IntersectsElementInk(session.Document, session.Assets, upper,new(65,40,1,1)));
        check("gesture is one undo", session.UndoCount == undo+1);
        var clone = upper.Clone(true);
        session.Undo(); check("undo restores warm raster", Pixel(renderer,session,65,40) == SKColors.Red);
        session.Redo(); check("redo restores hole", Pixel(renderer,session,65,40) == SKColors.Blue);
        upper = session.Document.Elements.Single(e=>e.Id == upper.Id);
        var p = editor.Parameters; p.Eraser = p.Eraser! with { Restore = true }; editor.ApplyParameters(p);
        Drag(editor,65,40,65);
        check("restore targets previous leaf through a hole", Pixel(renderer,session,65,40)==SKColors.Red && Pixel(renderer,session,110,40)==SKColors.Blue);
        check("clone has independent mask edits", clone.EraseMask?.Strokes.Count==1 && upper.EraseMask?.Strokes.Count==2);
        using (var png = SKBitmap.Decode(renderer.ExportPng(session.Document,session.Assets,transparent:true)))
            check("export uses the same erased and restored pixels", png.GetPixel(110,40)==SKColors.Blue && png.GetPixel(65,40)==SKColors.Red);
        var file = Path.Combine(Path.GetTempPath(), $"mask-{Guid.NewGuid():N}.floatcanvas");
        try
        {
            var store = new ProjectStore(); store.SaveAsync(file,session.Document,session.Assets).GetAwaiter().GetResult();
            var loaded = store.LoadAsync(file).GetAwaiter().GetResult();
            var reopened = new EditorSession(loaded.Document);
            var leaf = loaded.Document.Elements.Single(e=>e.Id==upper.Id);
            reopened.SetSelection([leaf.Id]); var restored = Tool(reopened,true);
            Drag(restored,110,40,110);
            check("project reopens with editable vectors and restore works", leaf.Kind==ElementKind.Rectangle && leaf.EraseMask?.Strokes.Count==3 && Pixel(renderer,reopened,110,40)==SKColors.Red);
        }
        finally { File.Delete(file); }

        session.SetSelection([lower.Id,upper.Id]); editor = Tool(session);
        Drag(editor,80,90,100);
        check("selected leaves share one gesture and hole is transparent", Pixel(renderer,session,90,90).Alpha == 0);
        session.Undo(); check("multi-layer undo restores both leaves", Pixel(renderer,session,90,90)==SKColors.Red);
        upper = session.Document.Elements.Single(e=>e.Id==upper.Id);
        upper.Width *= 2;
        check("nonuniform resize carries the local mask with it", Pixel(renderer,session,220,40).Alpha==0 && Pixel(renderer,session,130,40)==SKColors.Red);
        session.SetSelection([upper.Id]); editor = Tool(session,hardness:0,flow:50);
        Drag(editor,300,100,300);
        var center=Pixel(renderer,session,300,100).Alpha; var edge=Pixel(renderer,session,313,100).Alpha;
        check("soft partial-flow dab has a graded edge", center is > 100 and < 180 && edge > center && edge < 255);
        int before=upper.EraseMask!.Strokes.Count;
        Send(editor,OverlayPointerKind.Down,310,110); editor.Cancel();
        check("cancel restores prior mask", session.Document.Elements.Single(e=>e.Id==upper.Id).EraseMask!.Strokes.Count==before);
    }

    internal static void EdgeCases(Action<string,bool> check)
    {
        var s = new EditorSession(new() { Viewport = new(0,0,500,300) });
        var a = Rect(300,200,0xffff0000); s.Add(a);
        var editor = Tool(s, hardness:50, flow:40);
        _ = System.Windows.Application.Current ?? new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
        var library = new ToolPresetLibrary(Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json"));
        VerifyPresets(library, check);
        var panel = new ToolOptionsPanel(editor,library,
            new ColorLibrary(Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json")));
        panel.PrepareForShow();
        var pickers = (Dictionary<string,SegmentedChoice>)typeof(ToolOptionsPanel).GetField("pickers",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(panel)!;
        pickers["EraserMode"].SelectedValue = false; check("options can switch to whole-object erasing",!editor.Eraser.Local);
        pickers["EraserMode"].SelectedValue = true; check("options can switch back to local erasing",editor.Eraser.Local);
        panel.PrepareForShow();
        var rows = (Dictionary<string,System.Windows.FrameworkElement>)typeof(ToolOptionsPanel).GetField("rows",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(panel)!;
        var localRows = new[] { "EraserAction", "EraserSize", "EraserHardness", "EraserFlow" }.Select(key => rows[key]).ToArray();
        check("all local brush rows are consecutive direct children of the property region",
            localRows[0].Parent is System.Windows.Controls.StackPanel stack && stack.Parent is PropertyChangeRegion &&
            stack.Children.Cast<System.Windows.UIElement>().SequenceEqual(localRows) && localRows.All(row => row.Visibility == System.Windows.Visibility.Visible));
        using var renderer = new SceneRenderer();
        Drag(editor,50,75,150);
        var sparse = Enumerable.Range(40,125).Select(x=>Pixel(renderer,s,x,78)).ToArray();
        s.Undo();
        Send(editor,OverlayPointerKind.Down,50,75);
        for(int x=51;x<=150;x++) Send(editor,OverlayPointerKind.Move,x,75);
        Send(editor,OverlayPointerKind.Up,150,75);
        check("flow follows distance independent of pointer event frequency", sparse.SequenceEqual(Enumerable.Range(40,125).Select(x=>Pixel(renderer,s,x,78))));
        var leaf = s.Document.Elements.Single();
        s.SetSelection([leaf.Id]);
        LayersWindow.ClearSelectedEraseMasks(s);
        check("clear mask restores original ink",s.Document.Elements.Single().EraseMask is null && Pixel(renderer,s,80,75)==SKColors.Red);
        s.Undo(); leaf = s.Document.Elements.Single();
        check("clear mask can be undone",leaf.EraseMask is not null && Pixel(renderer,s,80,75).Alpha<255);
        leaf.Locked=true; s.SetSelection([leaf.Id]);
        int undo=s.UndoCount;
        Drag(editor,30,30,120); check("locked selection cannot erase",s.UndoCount==undo);
        leaf.Locked=false; leaf.Visible=false;
        Drag(editor,30,30,120); check("hidden selection cannot erase",s.UndoCount==undo);
        leaf.Visible=true;
        var b=Rect(140,140,0xff0000ff); s.Add(b); s.SetSelection([a.Id,b.Id]); var group=s.GroupSelection();
        undo=s.UndoCount; Drag(editor,30,30,120);
        check("selected group cannot implicitly erase its children",group.HasValue && s.UndoCount==undo);
        s.EnterScope(group!.Value); s.SetSelection([b.Id]); Drag(editor,30,30,65);
        check("editing within group targets only selected child", s.Document.Elements.Single(e=>e.Id==b.Id).EraseMask?.Strokes.Count==1);
        var perspective = new EditorSession(new() { Viewport=new(0,0,800,600) });
        perspective.Document.Canvas.Projection.Enabled = true;
        perspective.Document.Canvas.Projection.Matrix = new(1,0,0,0,1,0,0,.001,1);
        perspective.Document.Canvas.Projection.Quad = [new(0,0),new(800,0),new(800,600),new(0,600)];
        perspective.Add(Rect(400,300,0xffff0000));
        var pen=Tool(perspective);
        Drag(pen,125,90,125);
        check("perspective screen-space disk has equal horizontal and vertical radius", Pixel(renderer,perspective,139,90).Alpha==0 &&
            Pixel(renderer,perspective,125,104).Alpha==0 && Pixel(renderer,perspective,143,90)==SKColors.Red && Pixel(renderer,perspective,125,108)==SKColors.Red);
        var projected=perspective.Document.Elements.Single();
        var origin=projected.EraseMask!.Strokes[0].BrushToUnit.TransformPoint(new(125,90));
        var local=LayerEraseMask.UnitToLocal(projected).TransformPoint(origin);
        perspective.Document.Canvas.Projection.Enabled=false;
        projected.Transform=Affine2D.Translation(250,40).Compose(Affine2D.Rotation(90));
        var rotated=projected.Transform.TransformPoint(local);
        check("changing projection and rotating retains erased location",Pixel(renderer,perspective,(int)rotated.X,(int)rotated.Y).Alpha==0);
        var tiny=new EditorSession(new(){Viewport=new(0,0,100,100)}); tiny.Add(Rect(8,8,0xff00ff00));
        var erase=Tool(tiny); Drag(erase,4,4,4);
        tiny.SetSelection([]); var settings=erase.Parameters;settings.Eraser=settings.Eraser! with { Restore=true };erase.ApplyParameters(settings);
        Drag(erase,4,4,4);
        check("fully invisible leaf can be restored without reselecting",Pixel(renderer,tiny,4,4).Green==255);
    }

    private static void VerifyPresets(ToolPresetLibrary library, Action<string,bool> check)
    {
        var presets = library.OfficialFor(EditorTool.Eraser);
        check("eraser gallery orders the default and three local workflows", presets.Select(p => p.Id)
            .SequenceEqual(["official.eraser", "official.eraser-trim", "official.eraser-fade", "official.eraser-restore"]));
        var session = new EditorSession(new() { Viewport = new(0,0,160,160) });
        session.Add(Rect(160,160,0xffff0000));
        var editor = new EditorController(session);
        using var renderer = new SceneRenderer();
        void Apply(int index) => editor.ApplyParameters(library.Apply(presets[index].Id));
        int AlphaAt(int x) => Pixel(renderer,session,x,80).Alpha;
        Apply(1); Drag(editor,30,80,72);
        check("fine trim cuts a narrow hard edge", AlphaAt(30)==0 && Pixel(renderer,session,30,88).Alpha==255);
        Apply(2); Drag(editor,115,80,115);
        check("soft fade feathers the edge and leaves ink at the center", AlphaAt(115) is > 0 and < 255 &&
            AlphaAt(145)>AlphaAt(115) && AlphaAt(145)<255);
        Apply(3); Drag(editor,30,80,30);
        check("spot restore brings back only the touched detail", AlphaAt(30)==255 && AlphaAt(65)==0);
        Apply(0); Drag(editor,30,80,30);
        check("standard recipe resets to object erasing after a local restore", session.Document.Elements.Count==0);
    }

    internal static void Benchmark(Action<string,bool> check)
    {
        foreach (var view in new[] { CanvasViewTransform.Identity, new CanvasViewTransform(1.25, new(-30,-20)) })
        foreach (int history in new[]{0,10,100})
        {
            var session = new EditorSession(new() { Viewport = new(0,0,3840,2160) });
            var leaf=Rect(3840,2160,0xff123456); session.Add(leaf); session.SetSelection([leaf.Id]);
            var editor=Tool(session);
            editor.SetCanvasView(null, null, null, viewing: view); editor.ResumePresentedPicking();
            using var renderer = new CanvasPreviewRenderer();
            var freezer = new CanvasPreviewScene();
            var context = new CanvasPreviewContext(session,new object(),default,false,false,false,session,View:view);
            void Frame(bool checkPixels = false)
            {
                var doc = session.Document;
                var span = editor.RasterPreview;
                bool known = session.TryGetPreviewChanges(freezer.CapturedRevision, out var changed, out var groups);
                var frozen = freezer.Capture(doc,session.PreviewRevision,session.PreviewElementsRevision,session.TransactionId,
                    span.First,span.Last,span.BypassCache,known?changed:null,session.TransactionPreviewRevision,session.PreviewDefinitionsRevision,known?groups:null);
                using var snapshot = new CanvasPreviewSnapshot { Context=context, SceneIdentity=session, Document=frozen,
                    FrozenEvaluation=freezer.EvaluationFor(frozen), Outputs=[new(0,0,3840,2160)], Resources=[],
                    Revision=session.SceneRevision, Transaction=session.TransactionId, ContentRevision=session.PreviewRevision,
                    First=span.First,Last=span.Last,BypassCache=span.BypassCache, GraphChanged=freezer.GraphChanged, LocalEraserActive=editor.LocalEraserActive };
                using var frame = renderer.Render(snapshot);
                if (checkPixels)
                {
                    var tile = frame.Pixels.Tiles.Single(t => t.Bounds.Left<=840 && t.Bounds.Right>840 && t.Bounds.Top<=1400 && t.Bounds.Bottom>1400);
                    using var pixels = tile.Image.PeekPixels();
                    checkSilent(pixels.GetPixelColor(840-tile.Bounds.Left,1400-tile.Bounds.Top).Alpha==0);
                }
            }
            for(int i=0;i<history;i++)
            {
                int x=32+(i%20)*180; int y=32+(i/20)*180;
                Drag(editor,x,y,x+96);
            }
            Frame();
            var samples=new List<double>(); var totals=new List<double>();
            long dabs=0, bytes=0;
            var downs = new List<double>();
            for(int round=0;round<24;round++)
            {
                if(round==4) bytes=GC.GetAllocatedBytesForCurrentThread();
                long initialDabs=renderer.MaskDabsRendered;
                var total=Stopwatch.StartNew();
                Send(editor,OverlayPointerKind.Down,800,1400); Frame();
                if(round>=4) downs.Add(total.Elapsed.TotalMilliseconds);
                for(int step=1;step<=12;step++)
                {
                    var watch=Stopwatch.StartNew();
                    Send(editor,OverlayPointerKind.Move,800+step*8,1400); Frame(checkPixels:step==12);
                    if(round>=4) samples.Add(watch.Elapsed.TotalMilliseconds);
                }
                Send(editor,OverlayPointerKind.Up,896,1400); Frame(checkPixels:true);
                if(round>=4) totals.Add(total.Elapsed.TotalMilliseconds);
                if(round>=4) dabs += renderer.MaskDabsRendered-initialDabs;
                session.Undo(); Frame();
                if(round==23) bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
            }
            samples.Sort();totals.Sort();downs.Sort();
            Console.WriteLine($"4K zoom={view.Zoom} prior={history} down-p50={downs[downs.Count/2]:F2}ms move-median={samples[samples.Count/2]:F2}ms p95={samples[(int)(samples.Count*.95)]:F2}ms stroke-median={totals[totals.Count/2]:F2}ms managedMiB/round={bytes/1048576.0/20:F2} maskTileKiB={renderer.MaskTileBytes/1024} newStrokeDabsPerRound={dabs/20}");
            check("warm next stroke replays only new impressions " + history, dabs <= 20*64);
            check("4K cached drag frame within interactive budget " + history,samples[(int)(samples.Count*.95)]<33.34);
        }
        static void checkSilent(bool value) { if(!value) throw new InvalidOperationException("4K frame lost erasure"); }
    }
}
