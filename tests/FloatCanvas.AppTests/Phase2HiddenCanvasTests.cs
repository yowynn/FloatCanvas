using System.Reflection;
using FloatCanvas.App;
using FloatCanvas.Core;
using FloatCanvas.Windows;

internal static class Phase2HiddenCanvasTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    internal static void Run(Action<string, bool> check, DesktopSession session, OverlayHost host)
    {
        var editor = (EditorController)typeof(DesktopSession).GetField("_editor", Private)!.GetValue(session)!;
        host.SetVisible(true);
        var original = new CanvasElement { Kind = ElementKind.Rectangle, Width = 40, Height = 30, Transform = Affine2D.Translation(30, 30) };
        editor.Session.Add(original); editor.Session.SelectAll();
        editor.NumberStart = 100; editor.Session.Document.NextNumber = 100;
        Invoke("ToggleCanvasVisibility");
        editor.Tool = EditorTool.Number;
        long beforeNumberStart = editor.Session.ContentVersion;
        var panel = (ToolOptionsPanel)typeof(DesktopSession).GetField("_toolOptionsPanel", Private)!.GetValue(session)!;
        var presets = (ToolPresetGallery)typeof(ToolOptionsPanel).GetField("presets", Private)!.GetValue(panel)!;
        presets.Apply("official.number");
        check("applying a number preset updates the linked counter without revealing hidden canvas pixels", editor.Session.Document.NextNumber == 1 &&
            editor.Session.ContentVersion > beforeNumberStart && !host.IsVisible && !host.IsPreviewVisible && !editor.IsUpdatingNumberStart);
        editor.Tool = EditorTool.Rectangle;
        check("hidden canvas keeps its native gesture application gate open", host.CanBeginCanvasGesture!());
        var bounds = host.Monitors.Single().Bounds;
        Send(OverlayPointerKind.Down, 140, 130); Send(OverlayPointerKind.Move, 240, 200);
        check("hidden canvas permits a draft while keeping existing content hidden", !host.IsVisible &&
            editor.Session.IsTransactionActive && editor.Session.Document.Elements.Count == 2 && !editor.Session.Selection.Contains(original.Id));
        var preview = (SceneDocument)Invoke("HiddenCanvasPreview")!;
        check("only the new draft is sent to the preview renderer", host.IsPreviewVisible && preview.Background is null &&
            preview.Canvas.BackgroundColor == 0 && preview.Elements.Count == 1 && preview.Elements[0].Id != original.Id);
        Send(OverlayPointerKind.Up, 240, 200);
        check("committing a new hidden-mode layer opens the eye and selects the new item", host.IsVisible &&
            !editor.Session.IsTransactionActive && editor.Session.Selection.Count == 1 && !editor.Session.Selection.Contains(original.Id));
        check("automatic reveal also clears the stale hidden status message",
            ((System.Windows.Controls.TextBlock)typeof(DesktopSession).GetField("_status", Private)!.GetValue(session)!).Text ==
                FloatCanvas.Localization.AppText.Get("Feedback4.Canvas.Visible"));
        Invoke("ToggleCanvasVisibility"); editor.Tool = EditorTool.Select;
        var targetPoint = editor.CurrentCanvasMapping.ElementToScreen(original).TransformPoint(new(0, 10)) + editor.CanvasOrigin;
        foreach (var kind in new[] { OverlayPointerKind.Down, OverlayPointerKind.Up })
            Invoke("HandleCanvasPointer", new OverlayPointerEvent(kind, new(targetPoint.X, targetPoint.Y), OverlayMouseButton.Left, OverlayModifiers.None));
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        while (!editor.PendingPicking.IsCompleted && timeout.Elapsed < TimeSpan.FromSeconds(5))
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => frame.Continue = false);
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }
        check("selecting a hidden existing layer reveals it without moving it", host.IsVisible && editor.Session.Selection.SetEquals([original.Id]) &&
            editor.Session.Document.Elements.Single(item => item.Id == original.Id).Transform == Affine2D.Translation(30, 30));
        Invoke("ToggleCanvasVisibility");
        editor.Tool = EditorTool.Rectangle;
        Send(OverlayPointerKind.Down, 300, 220); Send(OverlayPointerKind.Move, 350, 260); Send(OverlayPointerKind.Cancel, 350, 260);
        check("cancelling a hidden draft keeps the eye closed and removes only the draft", !host.IsVisible && !host.IsPreviewVisible && editor.Session.Document.Elements.Count == 2);
        var grid = new CanvasGridScaleController();
        check("hidden old pixels do not block canvas grid adjustment", grid.Down(editor.Session, new(35, 35), editor.Session.Document.Viewport));
        grid.Cancel();
        check("hidden canvas allows insertion entry points without opening the eye early", (bool)Invoke("CanAddCanvasContent")! && !host.IsVisible);
        editor.Session.Add(new CanvasElement { Kind = ElementKind.Ellipse, Width = 20, Height = 20 });
        check("atomic insertion entry points reveal after their commit", host.IsVisible && !host.IsPreviewVisible);

        object? Invoke(string method, params object[] args) => typeof(DesktopSession).GetMethod(method, Private)!.Invoke(session, args);
        void Send(OverlayPointerKind kind, int x, int y) => Invoke("HandleCanvasPointer",
            new OverlayPointerEvent(kind, new(bounds.Left + x, bounds.Top + y), OverlayMouseButton.Left, OverlayModifiers.None));
    }
}
