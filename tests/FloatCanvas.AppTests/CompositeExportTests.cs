using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using FloatCanvas.App;
using FloatCanvas.Core;
using FloatCanvas.Windows;
using SkiaSharp;
using L = FloatCanvas.Localization.AppText;

internal static class CompositeExportTests
{
    internal static void Run(Action<string, bool> check, string directory)
    {
        var root = Path.Combine(Path.GetFullPath(directory), Guid.NewGuid().ToString("N"));
        ApplicationPaths.Configure(["--profile", Path.Combine(root, "profile")]);
        new UserSettings { ShowFloatingLogo = false, PreferGpuAcceleration = false }.Save();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
        using var receiver = SystemInputEntryRecoveryTests.ForegroundReceiver.Start(Path.Combine(root, "receiver"));
        using var host = new OverlayHost(OverlayMonitorScope.PrimaryScreen);
        host.EnableSystemInput();
        using var session = new DesktopSession(app, host);
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var editor = (EditorController)typeof(DesktopSession).GetField("_editor", fields)!.GetValue(session)!;
        var frame = new RectD(0, 0, 64, 48);
        editor.Session.Document.AuthoringReference = new(frame, frame);
        editor.Session.Document.Canvas.BackgroundColor = 0xFF224488;
        editor.Session.Document.Canvas.Grid.Visible = false;
        editor.Session.Add(new CanvasElement { Kind = ElementKind.Rectangle, Width = 32, Height = 48,
            Style = new() { Stroke = 0xFFFF0000, Fill = 0xFFFF0000 } });
        typeof(DesktopSession).GetMethod("SetEditing", fields)!.Invoke(session, [true, false]);
        var toolbar = (Window)typeof(DesktopSession).GetField("_toolbar", fields)!.GetValue(session)!;
        var menu = (ContextMenu)typeof(DesktopSession).GetField("_toolbarMenu", fields)!.GetValue(session)!;
        var file = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, L.Get("ToolbarV2.File")));
        foreach (var (name, transparent, cancel) in new[] { ("canvas.png", false, false), ("canvas.jpg", false, false),
            ("annotations.png", true, false), ("cancelled.png", false, true) })
        {
            PumpUntil(() => host.IsKeyboardIsolationActive && toolbar.IsEnabled);
            string path = Path.Combine(root, name);
            using var picker = new CanvasResolutionWorkflowTests.NativeSaveDriver(path, cancel);
            var command = file.Items.OfType<MenuItem>().Single(item =>
                Equals(item.Header, L.Get(transparent ? "Menu.ExportTransparent" : "Menu.ExportImage")));
            command.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            PumpUntil(() => toolbar.IsEnabled);
            picker.Complete();
            check(name + " file presence after the native save dialog", File.Exists(path) == !cancel);
            if (cancel) continue;
            using var stream = File.OpenRead(path);
            using var codec = SKCodec.Create(stream);
            var format = name.EndsWith(".jpg") ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png;
            check(name + " file encoding", codec?.EncodedFormat == format);
            using var image = SKBitmap.Decode(codec!);
            check(name + " authored dimensions and layer pixels", image is { Width: 64, Height: 48 } &&
                image.GetPixel(16, 24) is { Red: > 245, Green: < 10, Blue: < 10 } &&
                (transparent ? image.GetPixel(52, 24).Alpha == 0 : image.GetPixel(52, 24) is { Blue: > 125, Red: < 45 }));
        }
        Console.WriteLine("Export files: " + root);
    }

    private static void PumpUntil(Func<bool> ready)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!ready())
        {
            if (DateTime.UtcNow >= deadline) throw new TimeoutException("Export or editing input did not become ready.");
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            Thread.Sleep(5);
        }
    }
}
