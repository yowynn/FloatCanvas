using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using FloatCanvas.App;
using FloatCanvas.Core;
using FloatCanvas.Rendering;

internal static class CanvasTextureNativePickerTests
{
    internal static void Run(DesktopSession session, Window owner, CanvasToolOptions panel, string folder, Action<string,bool> check)
    {
        nint ownerHwnd = new WindowInteropHelper(owner).Handle;
        string path = Path.Combine(folder, "background fixture.jpg");
        using (var bitmap = new SkiaSharp.SKBitmap(80,60))
        {
            using var canvas = new SkiaSharp.SKCanvas(bitmap);
            canvas.Clear(SkiaSharp.SKColors.Red);
            using var paint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Blue };
            canvas.DrawRect(40,0,40,60,paint);
            using var jpeg = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg,95);
            using var file = File.Create(path); jpeg.SaveTo(file);
        }
        var button = (Button)typeof(CanvasToolOptions).GetField("importTexture", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(panel)!;
        var editor = (EditorController)typeof(DesktopSession).GetField("_editor", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session)!;
        T Field<T>(string name) => (T)typeof(CanvasToolOptions).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(panel)!;
        Field<ColorField>("background").SetUserValue(0xFFFFFFFF);
        var toggle = Field<CheckBox>("textureEnabled");
        toggle.IsChecked = true; toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        var source = Field<ComboBox>("textureSource");
        check("built-in materials hide the file chooser", button.Visibility == Visibility.Collapsed);
        source.SelectedItem = source.Items.Cast<ComboBoxItem>().Single(item => Equals(item.Tag, CanvasTextureKind.Custom));
        panel.PrepareForShow(); panel.UpdateLayout();
        check("selecting Custom exposes import before any file has been chosen", button.IsVisible && editor.Session.Document.Canvas.Texture is { Enabled:true, Kind:CanvasTextureKind.Custom });
        typeof(DesktopSession).GetMethod("OpenLayers",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(session,null);
        var layers = (Window)typeof(DesktopSession).GetField("_layers", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session)!;
        SessionWindowCoordinator.Show(owner);
        int undo = editor.Session.UndoCount;
        foreach (bool accept in new[] { true, false })
        {
            bool found = false, sent = false, ownerProtected = false;
            var watch = Stopwatch.StartNew();
            var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(100) };
            timer.Tick += (_,_) =>
            {
                EnumThreadWindows(GetCurrentThreadId(), (hwnd,_) =>
                {
                    if (Class(hwnd) != "#32770" || GetWindow(hwnd,4) != ownerHwnd) return true;
                    found = true;
                    if (watch.Elapsed.TotalSeconds > 10) { PostMessageW(hwnd,0x10,0,0); return false; }
                    if (sent || !IsWindowVisible(hwnd)) return false;
                    ownerProtected = SessionWindowCoordinator.HasModalChild(owner) && owner.IsVisible;
                    if (accept)
                    {
                        nint edit = 0;
                        EnumChildWindows(hwnd,(child,_) =>
                        {
                            if (Class(child) != "Edit" || !IsWindowVisible(child) || !Class(GetParent(child)).Contains("ComboBox")) return true;
                            edit = child; return false;
                        },0);
                        if (edit == 0 || SendMessageW(edit,0xC,0,path) == 0) return false;
                    }
                    sent = PostMessageW(hwnd,0x111,accept ? 1 : 2,0);
                    // Exercise the reported handoff: the unpinned owner was dismissed while
                    // the native picker had focus. The accepted file still belongs to this canvas.
                    if (sent) { layers.Hide(); owner.Hide(); }
                    return false;
                },0);
            };
            timer.Start();
            try
            {
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                while ((!sent || !button.IsEnabled) && watch.Elapsed.TotalSeconds < 14)
                {
                    var frame = new DispatcherFrame();
                    panel.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
                    Dispatcher.PushFrame(frame); Thread.Sleep(8);
                }
            }
            finally { timer.Stop(); }
            var texture = editor.Session.Document.Canvas.Texture;
            check($"native chooser {(accept ? "accept" : "cancel")} returns to the unpinned panel with the imported image selected (dialog={found}, protected={ownerProtected}, panel={panel.IsVisible}, texture={texture?.Kind})",
                found && sent && ownerProtected && layers.IsVisible && owner.IsVisible && panel.IsVisible && button.IsEnabled &&
                editor.Session.UndoCount == undo+1 && texture is {Kind:CanvasTextureKind.Custom,AssetId:not null} &&
                editor.Session.Assets.TryGet(texture.AssetId,out _) && source.SelectedItem is ComboBoxItem { Tag:CanvasTextureKind.Custom });
        }
        using var renderer = new SceneRenderer();
        var settings = editor.Session.Document.Canvas;
        var doc = new SceneDocument { Viewport = new(0,0,80,60), Canvas = new() { Texture = settings.Texture, BackgroundColor = settings.BackgroundColor } };
        using var actual = SkiaSharp.SKBitmap.Decode(renderer.ExportPng(doc,editor.Session.Assets,useAuthoredFrame:false));
        check("the native-imported image reproduces its red and blue regions", actual.GetPixel(20,30) is { Red: >240, Blue: <15 } && actual.GetPixel(60,30) is { Blue: >240, Red: <15 });
        string expected = doc.Canvas.Texture!.AssetId!;
        File.Delete(path);
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("--canvas-custom-material-child");
        start.ArgumentList.Add(ApplicationPaths.ProfileDirectory); start.ArgumentList.Add(expected);
        using var child = Process.Start(start)!;
        if (!child.WaitForExit(25000)) { child.Kill(); throw new TimeoutException("Custom material verification timed out."); }
        check("a new process restores the last imported image after its source is deleted", child.ExitCode == 0);
        editor.Session.Undo();
        owner.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    internal static void VerifyColdCache(string profile, string expected, Action<string,bool> check)
    {
        ApplicationPaths.Configure(["--profile", profile]);
        _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; AppTheme.Apply("light");
        var fresh = new EditorSession();
        var freshWindow = new CanvasOptionsTestWindow(CanvasPresetLibrary.OfficialOnly(), () => fresh);
        try
        {
            fresh.Document.Canvas.Texture = new(CanvasTextureKind.Paper, CanvasTextureFit.Tile, 1);
            freshWindow.Options.TextureChanged += value => { fresh.Document.Canvas.Texture = value; freshWindow.Refresh(fresh.Document.Canvas); };
            freshWindow.Show(); freshWindow.Refresh(fresh.Document.Canvas); freshWindow.UpdateLayout();
            var materials = (ComboBox)typeof(CanvasToolOptions).GetField("textureSource", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(freshWindow.Options)!;
            materials.IsDropDownOpen = true;
            freshWindow.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var custom = materials.Items.Cast<ComboBoxItem>().Single(item => Equals(item.Tag,CanvasTextureKind.Custom));
            check("a fresh material list previews the last import without adding assets to the new canvas", ((System.Windows.Controls.Image)((StackPanel)custom.Content).Children[0]).Source is not null && fresh.Assets.Count == 0);
            materials.SelectedItem = custom;
            materials.IsDropDownOpen = false;
            check("a new canvas restores the cached image after the original file has been deleted", fresh.Document.Canvas.Texture?.AssetId == expected &&
                fresh.Assets.TryGet(expected,out var restored) && restored.Id == expected);
        }
        finally { freshWindow.Close(); }
    }

    private delegate bool EnumProc(nint hwnd, nint arg);
    private static string Class(nint hwnd) { var text = new StringBuilder(128); GetClassNameW(hwnd,text,text.Capacity); return text.ToString(); }
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint thread, EnumProc callback, nint arg);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint parent, EnumProc callback,nint arg);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern nint GetParent(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetClassNameW(nint hwnd,StringBuilder text,int count);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern nint SendMessageW(nint hwnd,int message,nint w,string value);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint hwnd,int message,nint w,nint l);
}
