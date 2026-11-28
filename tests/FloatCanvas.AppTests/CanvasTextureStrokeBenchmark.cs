using System.Diagnostics;
using FloatCanvas.App;
using FloatCanvas.Core;
using FloatCanvas.Windows;

internal static class CanvasTextureStrokeBenchmark
{
    internal static void Run()
    {
        Measure(false, CanvasViewTransform.Identity, warmup:true);
        foreach (var view in new[] {CanvasViewTransform.Identity, new CanvasViewTransform(1.25, new(-30,-20))})
            for (int pass = 0; pass < 3; pass++)
                foreach (bool texture in pass == 1 ? new[]{true,false} : new[]{false,true})
                    Measure(texture,view);
    }

    private static void Measure(bool texture, CanvasViewTransform view, bool warmup = false)
    {
        var doc = new SceneDocument { Viewport = new(0,0,3840,2160), Canvas = new()
            { BackgroundColor = 0xFFEADDD4, Texture = new CanvasTexture(CanvasTextureKind.Storyboard,CanvasTextureFit.Tile,1)
                { Scale = 2.91258, TintWithBaseColor = true, Enabled = texture } } };
        var session = new EditorSession(doc);
        var editor = new EditorController(session) { Tool = EditorTool.Freehand };
        var snapshots = new CanvasPreviewScene();
        using var worker = new CanvasPreviewRenderer();
        var context = new CanvasPreviewContext(session,new object(),default,false,false,false,doc,View:view);
        var samples = new List<double>(); long builds=0,hits=0;
        double Frame()
        {
            var watch = Stopwatch.StartNew();
            var range=editor.RasterPreview;
            var known=session.TryGetPreviewChanges(snapshots.CapturedRevision,out var changed,out var containers);
            var frozen=snapshots.Capture(doc,session.PreviewRevision,session.PreviewElementsRevision,session.TransactionId,
                range.First,range.Last,range.BypassCache,known?changed:null,session.TransactionPreviewRevision,session.PreviewDefinitionsRevision,known?containers:null);
            using var snapshot=new CanvasPreviewSnapshot {Context=context,SceneIdentity=doc,Document=frozen,
                FrozenEvaluation=snapshots.EvaluationFor(frozen), Outputs=[new(0,0,3840,2160)], Resources=[],
                Revision=session.SceneRevision,Transaction=session.TransactionId,ContentRevision=session.PreviewRevision,
                First=range.First,Last=range.Last,BypassCache=range.BypassCache,GraphChanged=snapshots.GraphChanged};
            using var frame=worker.Render(snapshot);
            builds=frame.Cache!.BuildCount;hits=frame.Cache.HitCount;
            return watch.Elapsed.TotalMilliseconds;
        }
        double empty=Frame();
        void Point(OverlayPointerKind kind, int n) => editor.Pointer(new(kind,new(200+n*18,400+Math.Sin(n*.13)*75),OverlayMouseButton.Left,OverlayModifiers.None));
        Point(OverlayPointerKind.Down,0); double down=Frame();
        for(int i=1;i<=32;i++){Point(OverlayPointerKind.Move,i);samples.Add(Frame());}
        Point(OverlayPointerKind.Up,32);double up=Frame();
        if(doc.Elements.Count!=1 || doc.Elements[0].Points.Count<20) throw new InvalidOperationException("Expected one live freehand stroke.");
        if (texture && worker.TextureBackgroundBuilds != 1) throw new InvalidOperationException($"Unchanged texture was built {worker.TextureBackgroundBuilds} times.");
        samples.Sort();
        if(!warmup)Console.WriteLine($"texture={texture} zoom={view.Zoom} empty={empty:F2} down={down:F2} move50={samples[16]:F2} move95={samples[30]:F2} up={up:F2} builds={builds} hits={hits} textureBuilds={worker.TextureBackgroundBuilds}");
    }
}
