using FloatCanvas.Core;
using System.Windows;

namespace FloatCanvas.App;

internal sealed partial class DesktopSession
{
    private async Task CaptureCanvasViewAsync(bool region, bool currentRootOnly)
    {
        if (!_host.IsEditing || !_host.IsVisible || DocumentOperationBusy) return;
        var display = CurrentGroupCanvasView();
        var monitor = CurrentMonitor();
        bool atRoot = Active.EditScopeId is null && _prefabEditContext is null;
        string scope = "ViewCapture.ScopeAll";
        var source = display.Document;
        if (atRoot && currentRootOnly)
        {
            source = new GroupCanvasScene().Capture(Active, null, GroupCanvasMode.Temporary, _editor.ScreenOrigin, _assets, IndependentEditingViewport).Document;
            scope = "ViewCapture.ScopeRoot";
        }
        else if (atRoot) source = Active.Document;
        else if (_groupCanvasMode == GroupCanvasMode.Temporary) scope = "ViewCapture.ScopeGroup";
        var scene = source.Clone();
        var assets = ResourceLibrary(ResourceSnapshot(scene));
        var camera = EditingCanvasView;
        var localCamera = camera.Pan(display.Origin - new PointD(monitor.Bounds.Left, monitor.Bounds.Top));
        using var frames = FreezeWindowSourceCapture(Active);
        using var backdrop = IsLiveBackdropCompatible() ? _desktopBackdrop?.Retain() : null;
        await CanvasViewCaptureOperation.ShowAsync(monitor, camera, localCamera, region, scope, scene, assets,
            _renderer.AnimationTime, backdrop, frames, FreezePresentationCapture(Active), _toolbar, ShowCaptureDialog, _documentLifetime.Token);
    }

    private void ShowCaptureDialog(Window window)
    {
        _documentBusy = true;
        try { SessionWindowCoordinator.ShowModal(window); }
        finally { _documentBusy = false; RequestRender(); }
    }
}
