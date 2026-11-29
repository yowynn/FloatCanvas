using System.IO;
using System.Windows;
using System.Windows.Threading;
using FloatCanvas.App;
using FloatCanvas.Core;
using FloatCanvas.Windows;
using SkiaSharp;

internal static partial class GroupCanvasRootEditingTests
{
    internal static void SelectionFrames(Action<string, bool> check, string output)
    {
        if (PresentationDesktopAvailability.IsCurrentInputDesktop())
            throw new InvalidOperationException("Run on --isolated-ui-desktop.");
        string root = Path.Combine(output, Guid.NewGuid().ToString("N"));
        ApplicationPaths.Configure(["--profile", Path.Combine(root, "profile")]);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
        new UserSettings { PreferGpuAcceleration = false, ShowFloatingLogo = false }.Save();
        using var fixture = new Fixture(app, root);
        var editor = fixture.Editor;
        var session = editor.Session;
        var tilted = new CanvasElement { Kind = ElementKind.Ellipse, Width = 150, Height = 82,
            Transform = new(.8, -.6, .6, .8, 240, 200), Style = new() { StrokeWidth = 0, Fill = 0xffb55237 } };
        var underneath = tilted.Clone(); underneath.Id = Guid.NewGuid();
        fixture.Reset(new() { Viewport = new(0, 0, 800, 600), Elements = [underneath, tilted] });
        foreach (var mode in new[] { GroupCanvasMode.RootProject, GroupCanvasMode.Temporary })
        {
            fixture.Call("SetGroupCanvasMode", mode);
            session.SetSelection([tilted.Id]);
            using var initial = fixture.PresentNative(mode + "-selected");
            var corners = editor.SelectionScreenCorners;
            session.SetNodeVisible(tilted.Id, false);
            using var hidden = fixture.PresentNative(mode + "-hidden");
            var center = corners.Aggregate(default(PointD), (sum, corner) => sum + corner) * .25;
            check(mode + " hidden selection retains rotated frame and editable boundary", corners.SequenceEqual(editor.SelectionScreenCorners) &&
                editor.IsSelectionFrameHit(corners[0]) && !editor.IsSelectionFrameHit(center, includeInterior: true));
            fixture.Pointer(OverlayPointerKind.Down, center); fixture.Pointer(OverlayPointerKind.Up, center);
            check(mode + " hidden frame interior selects the underlying visible layer", session.Selection.SetEquals([underneath.Id]));
            session.SetSelection([tilted.Id]); session.SetNodeVisible(tilted.Id, true);
            using var shown = fixture.PresentNative(mode + "-shown");
            check(mode + " reshow needs no drag or full redraw", shown.Pixels.Bytes.AsSpan().SequenceEqual(initial.Pixels.Bytes));
            session.SetNodeLocked(tilted.Id, true);
            using var locked = fixture.PresentNative(mode + "-locked");
            check(mode + " locked selection draws its own rotated gold outline without editable handles",
                editor.LockedSelectionFrames().Single().SequenceEqual(corners) && editor.SelectionScreenCorners.Count == 0 &&
                !editor.IsSelectionFrameHit(corners[0]) && locked.Pixels.Pixels.Any(p => p.Red == 218 && p.Green == 163 && p.Blue == 45));
            session.SetSelection([tilted.Id, underneath.Id]);
            using var mixed = fixture.PresentNative(mode + "-mixed");
            check(mode + " mixed selection retains separate locked and editable geometry",
                editor.LockedSelectionFrames().Count() == 1 && editor.SelectionScreenCorners.Count == 4);
            session.SetSelection([]);
            var bounds = fixture.Host.PrimaryMonitor.Bounds;
            fixture.Host.TryRenderRegions([new(bounds.Left + 170, bounds.Top + 160, 150, 270)]);
            using var partial = fixture.PresentNative(mode + "-deselected", requestRender: false);
            fixture.Host.Render();
            using var clean = fixture.PresentNative(mode + "-reference", requestRender: false);
            check(mode + " partial submission removes every old frame pixel", partial.Pixels.Bytes.AsSpan().SequenceEqual(clean.Pixels.Bytes));
            session.SetNodeLocked(tilted.Id, false);
        }

        fixture.Call("SetGroupCanvasMode", GroupCanvasMode.RootProject);
        var parent = new CanvasGroup { Name = "Locked parent", Locked = true };
        var child = tilted.Clone(); child.GroupId = parent.Id; child.Visible = false; child.Locked = false;
        fixture.Reset(new() { Viewport = new(0, 0, 800, 600), Groups = [parent], Elements = [child] });
        session.SetEditScope(parent.Id);
        fixture.Call("OpenLayers"); Pump();
        var layers = Field<LayersWindow>(fixture.Desktop, "_layers");
        var list = Field<System.Windows.Controls.ListBox>(layers, "layers");
        list.SelectedItem = list.Items.OfType<LayerTreeRow>().Single(row => row.Id == child.Id);
        using var inherited = fixture.PresentNative("hidden-inherited-lock");
        check("Layers can select a hidden child of a locked parent for inspection", session.Selection.SetEquals([child.Id]) &&
            session.PropertyTargetIds().SequenceEqual([child.Id]) && session.PropertyTargetIds(true).Length == 0 &&
            editor.LockedSelectionFrames().Count() == 1 && editor.SelectionScreenCorners.Count == 0);
    }
}
