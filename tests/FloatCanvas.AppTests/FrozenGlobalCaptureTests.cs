using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using FloatCanvas.App;
using FloatCanvas.Core;
using FloatCanvas.Windows;
using SkiaSharp;

internal static class FrozenGlobalCaptureTests
{
    private const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtrW(nint handle, int index);
    internal static void Run(Action<string,bool> check,string output)
    {
        var app=Application.Current??new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
        using var bitmap=new SKBitmap(320,240);bitmap.Erase(SKColors.Gold);
        using var image=SKImage.FromBitmap(bitmap);using var png=image.Encode(SKEncodedImageFormat.Png,100);
        var desktop=new CapturedDesktop(new(0,0,320,240),png.ToArray());
        foreach(bool perspective in new[]{false,true})
        foreach(var shape in Enum.GetValues<CaptureShape>())
        {
            var scene=new SceneDocument {Viewport=new(0,0,320,240)};
            scene.Canvas.Projection.Enabled=perspective;
            if(perspective)
            {
                scene.Canvas.Projection.Matrix=new(1,0,0,0,1,0,.001,.0003,1);
                scene.Canvas.Projection.Quad=[new(0,0),new(320,0),new(280,200),new(0,240)];
            }
            var parameters=new ToolParameters {Tool=EditorTool.CaptureRegion,CaptureShape=shape,CaptureSource=CaptureSource.Background,CaptureBorderWidth=3};
            var picker=new FrozenRegionCaptureWindow(desktop,scene,parameters,CanvasMapping.Create(scene),default,false,BillboardCreationWorkflow.ScreenFirst);
            if(!perspective && shape==CaptureShape.Rectangle)
            {
                picker.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>
                {
                    check("frozen selector shows an opaque crosshair surface",picker.IsVisible && picker.Cursor==System.Windows.Input.Cursors.Cross && picker.ActualWidth>0 && picker.ActualHeight>0);
                    var dpi=System.Windows.Media.VisualTreeHelper.GetDpi(picker);
                    check("frozen selector covers the captured physical screen bounds",Math.Abs(picker.ActualWidth*dpi.DpiScaleX-320)<1 && Math.Abs(picker.ActualHeight*dpi.DpiScaleY-240)<1);
                    Select(picker);
                }));
                picker.ShowDialog();
            }
            else Select(picker);
            check($"frozen selector completes {shape} perspective={perspective}",picker.Selection is { } selected&&selected.Shape==shape&&selected.BorderWidth==3);
            if(shape is CaptureShape.Rectangle or CaptureShape.Ellipse)
                check($"frozen selector preserves plane geometry {shape} perspective={perspective}",perspective== (picker.Selection!.PlaneToScreen is not null));
            var raster=SnapshotImageCommand.Render(scene,[],picker.Selection!,desktop,[scene.Viewport]);
            check("frozen selection renders its captured pixels",raster.HasVisiblePixels);
            if (!perspective)
            {
                var translucent = picker.Selection! with { BorderColor = 0x800080ff };
                using var framed = SKBitmap.Decode(SnapshotImageCommand.Render(scene, [], translucent, desktop, [scene.Viewport], includeBorderInPng: true).PngBytes);
                check($"flat {shape} PNG includes the preset's translucent blue border", framed.Pixels.Any(pixel =>
                    pixel.Alpha == 128 && pixel.Blue > 250 && Math.Abs(pixel.Green - 128) < 2 && pixel.Red == 0));
                using var body = SKBitmap.Decode(raster.PngBytes);
                check($"{shape} canvas insertion keeps its editable border separate from image pixels", raster.ImageBorderWidth == 3 &&
                    body.Width < framed.Width && body.Pixels.All(pixel => pixel.Blue < 128));
            }
            picker.Close();
        }
        ApplicationPaths.Configure(["--profile",Path.Combine(output,"profile-"+Guid.NewGuid().ToString("N"))]);
        new UserSettings {PreferGpuAcceleration=false,ShowFloatingLogo=false}.Save();
        Func<IReadOnlyList<MonitorInfo>> monitors=()=>[new("frozen-global",new(0,0,320,240),new(0,0,320,240),96,96,true)];
        using var host=(OverlayHost)Activator.CreateInstance(typeof(OverlayHost),Hidden,null,[OverlayMonitorScope.PrimaryScreen,monitors,false],null)!;
        using var session=new DesktopSession(app,host);
        Field<System.Windows.Forms.NotifyIcon>(session,"_tray").Visible=false;
        var editor=Field<EditorController>(session,"_editor");editor.Tool=EditorTool.Freehand;
        Set(session,"_captureGlobalDesktop",(Func<Task<CapturedDesktop>>)(()=>throw new InvalidOperationException("capture failure fixture")));
        bool failed = false;
        Task Capture() => app.Dispatcher.InvokeAsync(() => (Task)Call(session,"CaptureGlobalRegionAsync")!).Task.Unwrap();
        try { Await(Capture()); }
        catch (InvalidOperationException) { failed = true; }
        check("failed capture releases its pending command state", failed && Field<object?>(session,"_globalCapture") is null && !Field<bool>(session,"_documentBusyValue"));
        Set(session,"_captureGlobalDesktop",(Func<Task<CapturedDesktop>>)(()=>Task.FromResult(desktop)));
        foreach(bool visible in new[]{false,true})
        {
            typeof(OverlayHost).GetProperty("IsVisible")!.SetValue(host,visible);
            editor.SetCanvasView(CanvasMapping.CreateViewing(editor.Session.Document, new CanvasViewTransform(2, new(90, 70))), new(15, 25), new object());
            Set(session,"_selectGlobalRegion",(Func<FrozenRegionCaptureWindow,bool?>)(picker=>
            {
                check("selection precedes edit entry and does not reveal hidden canvas",!host.IsEditing&&host.IsVisible==visible&&editor.Tool==EditorTool.Freehand);
                check("pass-through capture ignores stale editing navigation", picker.Controller.CurrentCanvasMapping.PlaneToScreen == CanvasMapping.CreateViewing(editor.Session.Document, CanvasViewTransform.Identity).PlaneToScreen);
                picker.Close();return false;
            }));
            Await(Capture());
            check("cancelled global capture preserves visibility mode and tool",!host.IsEditing&&host.IsVisible==visible&&editor.Tool==EditorTool.Freehand&&editor.Session.Document.Elements.Count==0);
        }
        typeof(OverlayHost).GetProperty("IsEditing")!.SetValue(host,true);
        foreach(bool visible in new[]{false,true})
        {
            typeof(OverlayHost).GetProperty("IsVisible")!.SetValue(host,visible);
            int count=editor.Session.Document.Elements.Count;
            Set(session,"_selectGlobalRegion",(Func<FrozenRegionCaptureWindow,bool?>)(picker=>{Select(picker);picker.Close();return true;}));
            Await(Capture());
            check("completed global capture reveals canvas inserts once and preserves tool",host.IsVisible&&host.IsEditing&&editor.Tool==EditorTool.Freehand&&editor.Session.Document.Elements.Count==count+1);
        }
        var settings = Field<UserSettings>(session, "_settings");
        check("older profiles default to canvas placement and a Pictures folder", settings.CaptureHotkeyOutput == GlobalCaptureOutput.Canvas &&
            settings.CaptureHotkeyDirectory == Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures,
                Environment.SpecialFolderOption.DoNotVerify), "FloatCanvas"));
        var readOnly = new EditorSession(new SceneDocument { Viewport = new(0, 0, 320, 240) }, readOnly: true);
        readOnly.Document.Canvas.Projection = CanvasCalibration.CreateInitial(readOnly.Document.Viewport);
        readOnly.Document.Canvas.Projection.Enabled = true;
        readOnly.Document.Canvas.Projection.Matrix = new(1, 0, 0, 0, 1, 0, .001, .0003, 1);
        editor.ReplaceSession(readOnly, default);
        editor.BillboardMode = true;
        byte[]? clipboard = null;
        CaptureFeedbackWindow Feedback() => Field<CaptureFeedbackWindow>(session, "_captureFeedback");
        Set(session, "_copyGlobalCapture", (Action<byte[]>)(bytes =>
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(Feedback()).Handle;
            check("nonactivating progress is visible before clipboard publication", Feedback().IsVisible && !Feedback().IsActive &&
                !Feedback().ShowInTaskbar && !Feedback().IsHitTestVisible && Feedback().State == CaptureFeedbackState.Processing &&
                (GetWindowLongPtrW(handle, -20) & 0x080000A0) == 0x080000A0);
            clipboard = bytes;
        }));
        var remembered = new ToolParameters { Tool = EditorTool.CaptureRegion, CaptureShape = CaptureShape.Rectangle,
            CaptureBorderWidth = 4, Style = new() { PrimaryColor = 0xff0073ff } };
        Field<Dictionary<EditorTool, ToolParameters>>(session, "_toolbarToolMemory")[EditorTool.CaptureRegion] = remembered;
        string folder = Path.Combine(ApplicationPaths.ProfileDirectory, "screenshots");
        settings.CaptureHotkeyDirectory = folder;
        foreach (var mode in new[] { GlobalCaptureOutput.Clipboard, GlobalCaptureOutput.ClipboardAndFile })
        foreach (bool editing in new[] { false, true })
        foreach (bool visible in new[] { false, true })
        {
            settings.CaptureHotkeyOutput = mode;
            settings.Save();
            var saved = UserSettings.Load();
            check("global screenshot settings round-trip", saved.CaptureHotkeyOutput == mode && saved.CaptureHotkeyDirectory == folder);
            typeof(OverlayHost).GetProperty(nameof(OverlayHost.IsEditing))!.SetValue(host, editing);
            typeof(OverlayHost).GetProperty(nameof(OverlayHost.IsVisible))!.SetValue(host, visible);
            clipboard = null;
            Set(session, "_selectGlobalRegion", (Func<FrozenRegionCaptureWindow, bool?>)(picker =>
            {
                Select(picker);
                check("screen capture uses flat coordinates on a read-only perspective canvas", !picker.Controller.BillboardMode &&
                    picker.Selection is { PlaneToScreen: null, BillboardDepthLine: null, Bounds.Width: 140, Bounds.Height: 100, BorderWidth: 4, BorderColor: 0xff0073ff });
                picker.Close(); return true;
            }));
            var previous = Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
            Await(Capture());
            using var decoded = SKBitmap.Decode(clipboard);
            check($"global {mode} editing={editing} visible={visible} copies the bordered PNG without authoring", decoded is { Width: 148, Height: 108 } &&
                decoded.GetPixel(2, 54) == new SKColor(0, 115, 255) &&
                decoded.GetPixel(70, 50) == SKColors.Gold && host.IsEditing == editing && host.IsVisible == visible &&
                editor.BillboardMode && editor.Session == readOnly && readOnly.UndoCount == 0 && readOnly.Document.Elements.Count == 0);
            check("completion replaces processing without activating a window", Feedback().IsVisible && !Feedback().IsActive &&
                Feedback().State == CaptureFeedbackState.Success);
            var data = DesktopSession.PngClipboardData(clipboard!);
            check("screenshot clipboard data offers the original PNG and a bitmap for paste", data.GetData("PNG") is MemoryStream stream &&
                stream.ToArray().SequenceEqual(clipboard!) && data.GetDataPresent(DataFormats.Bitmap));
            if (mode == GlobalCaptureOutput.Clipboard) check("clipboard only creates no screenshot folder", !Directory.Exists(folder));
            else
            {
                string file = Directory.GetFiles(folder).Except(previous).Single();
                check("file output matches the clipboard bytes and millisecond filename", File.ReadAllBytes(file).SequenceEqual(clipboard!) &&
                    System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(file), @"^floatcanvas_\d{17}\.png$"));
            }
        }
        var activeParameters = remembered.Clone();
        activeParameters.CaptureBorderWidth = 0;
        editor.ApplyParameters(activeParameters);
        settings.CaptureHotkeyOutput = GlobalCaptureOutput.Clipboard;
        Set(session, "_selectGlobalRegion", (Func<FrozenRegionCaptureWindow, bool?>)(picker => { Select(picker); picker.Close(); return true; }));
        Await(Capture());
        using (var plain = SKBitmap.Decode(clipboard))
            check("active capture tool with its border disabled yields exactly the selection", plain.Width == 140 && plain.Height == 100 && plain.GetPixel(0, 0) == SKColors.Gold);
        Await(Task.Delay(TimeSpan.FromSeconds(3.4)));
        check("completed screenshot feedback automatically dismisses", !Feedback().IsVisible);
        settings.CaptureHotkeyOutput = GlobalCaptureOutput.ClipboardAndFile;
        clipboard = null;
        Set(session, "_selectGlobalRegion", (Func<FrozenRegionCaptureWindow, bool?>)(picker => { picker.Close(); return false; }));
        int files = Directory.GetFiles(folder).Length;
        Await(Capture());
        check("cancelled screenshot clears old feedback and changes neither clipboard nor folder", !Feedback().IsVisible && clipboard is null && Directory.GetFiles(folder).Length == files);
        Set(session, "_selectGlobalRegion", (Func<FrozenRegionCaptureWindow, bool?>)(picker => { Select(picker); picker.Close(); return true; }));
        settings.CaptureHotkeyDirectory = Directory.GetFiles(folder)[0];
        Await(Capture());
        check("save failure reports partial success and preserves the clipboard result and editing state", Feedback().State == CaptureFeedbackState.Failure &&
            Feedback().IsVisible && System.Windows.Automation.AutomationProperties.GetName(Feedback()).Contains(settings.CaptureHotkeyDirectory) && clipboard is not null && host.IsEditing && host.IsVisible &&
            readOnly.Document.Elements.Count == 0 && Field<object?>(session, "_globalCapture") is null);
        Set(session, "_copyGlobalCapture", (Action<byte[]>)(_ => throw new InvalidOperationException("clipboard busy")));
        Await(Capture());
        check("clipboard failure is visible without a false success", Feedback().State == CaptureFeedbackState.Failure && Feedback().IsVisible &&
            System.Windows.Automation.AutomationProperties.GetName(Feedback()).Contains("clipboard busy"));
    }
    private static void Select(FrozenRegionCaptureWindow picker)
    {
        var editor=picker.Controller;
        void Pointer(OverlayPointerKind kind,double x,double y)=>editor.Pointer(new(kind,new(x,y),kind==OverlayPointerKind.Move?OverlayMouseButton.None:OverlayMouseButton.Left,0));
        if(editor.CaptureShape==CaptureShape.PolygonLasso)
        {
            foreach(var p in new[]{new PointD(30,30),new(170,30),new(170,130),new(30,130)}) {Pointer(OverlayPointerKind.Down,p.X,p.Y);Pointer(OverlayPointerKind.Up,p.X,p.Y);}
            editor.HandleCaptureKey(0x0D);
        }
        else
        {
            Pointer(OverlayPointerKind.Down,30,30);Pointer(OverlayPointerKind.Move,170,30);Pointer(OverlayPointerKind.Move,170,130);
            if(editor.CaptureShape==CaptureShape.FreehandLasso)Pointer(OverlayPointerKind.Move,30,130);
            Pointer(OverlayPointerKind.Up,170,130);
        }
    }
    private static T Field<T>(object value,string name)=>(T)value.GetType().GetField(name,Hidden)!.GetValue(value)!;
    private static void Set(object value,string name,object data)=>value.GetType().GetField(name,Hidden)!.SetValue(value,data);
    private static object? Call(object value,string name)=>value.GetType().GetMethod(name,Hidden)!.Invoke(value,null);
    private static void Await(Task task)
    {
        while(!task.IsCompleted) {var frame=new System.Windows.Threading.DispatcherFrame();System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,new Action(()=>frame.Continue=false));System.Windows.Threading.Dispatcher.PushFrame(frame);Thread.Sleep(1);}
        task.GetAwaiter().GetResult();
    }
}
