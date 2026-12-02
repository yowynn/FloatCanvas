using FloatCanvas.Core;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal sealed partial class DesktopSession
{
    private EditorSession? _hiddenCanvasSession;
    private long _hiddenCanvasVersion;
    private long _hiddenCanvasScope;
    private HashSet<Guid> _hiddenCanvasElements = [];
    private bool _updatingHiddenCanvas;
    private bool _workspaceRevealPending;
    private long _visibilityCommandVersion;

    private void RevealCanvasAfterAction()
    {
        if (_disposed || _host.IsVisible || _workspaceRevealPending) return;
        _hiddenCanvasSession = null;
        _editor.CanvasContentHidden = false;
        _host.SetVisible(true);
        UpdateStatus(L.Get("Feedback4.Canvas.Visible"));
        RequestRender();
    }

    private async Task RunWorkspaceActionAsync(Func<Task<bool>> apply)
    {
        if (DocumentOperationBusy || _workspaceRevealPending) return;
        long visibility = _visibilityCommandVersion;
        if (await DeferCanvasRevealAsync(apply) && visibility == _visibilityCommandVersion) RevealCanvasAfterAction();
    }

    private async Task<bool> DeferCanvasRevealAsync(Func<Task<bool>> apply)
    {
        if (_workspaceRevealPending) return await apply();
        _workspaceRevealPending = true;
        try { return await apply(); }
        finally
        {
            _workspaceRevealPending = false;
            if (!_host.IsVisible)
            {
                _hiddenCanvasSession = null;
                UpdateHiddenCanvasState();
            }
        }
    }

    private void UpdateHiddenCanvasState()
    {
        if (_updatingHiddenCanvas || _disposed) return;
        UpdatePresentationRuntime();
        UpdateWindowSourceRuntime();
        _updatingHiddenCanvas = true;
        try
        {
            if (_host.IsVisible)
            {
                _hiddenCanvasSession = null;
                _editor.CanvasContentHidden = false;
                if (_host.IsPreviewVisible) _host.SetPreviewVisible(false);
                return;
            }
            if (!ReferenceEquals(_hiddenCanvasSession, Active))
            {
                _hiddenCanvasSession = Active;
                _hiddenCanvasVersion = Active.ContentVersion;
                _hiddenCanvasScope = Active.EditScopeVersion;
                _hiddenCanvasElements = Active.Document.Elements.Select(element => element.Id).Concat(Active.Document.Instances.Select(instance => instance.Id)).ToHashSet();
                _editor.CanvasContentHidden = true;
                _editor.UseHiddenCanvasPicking();
            }
            // A linked next-number update changes saved metadata, not hidden pixels.
            if (_editor.IsUpdatingNumberStart) _hiddenCanvasVersion = Active.ContentVersion;
            if (!Active.IsTransactionActive && (Active.ContentVersion != _hiddenCanvasVersion || Active.EditScopeVersion != _hiddenCanvasScope))
            {
                RevealCanvasAfterAction();
                return;
            }
            bool draft = Active.Document.Elements.Any(element => !_hiddenCanvasElements.Contains(element.Id)) ||
                Active.Document.Instances.Any(instance => !_hiddenCanvasElements.Contains(instance.Id));
            _host.SetPreviewVisible(draft || _editor.HasScreenBillboardDraft || _editor.PendingBillboardOutline is not null || _inlineText is not null || _editor.CapturePreview is not null ||
                _editor.EffectScreenPreview.Count > 0 || _host.IsEditing && _editor.Tool == EditorTool.Canvas);
        }
        finally { _updatingHiddenCanvas = false; }
    }

    private SceneDocument HiddenCanvasPreview()
    {
        var view = CurrentGroupCanvasView();
        var owner = Active.Document;
        bool insideInstance = view.IsRootPreview && _prefabEditContext is not null;
        var source = insideInstance ? owner : view.Document;
        var draftIds = owner.Elements.Select(element => element.Id).Concat(owner.Instances.Select(instance => instance.Id))
            .Where(id => !_hiddenCanvasElements.Contains(id) || _inlineText?.Target.Id == id);
        var preview = source.CloneElements(draftIds);
        preview.Kind = source.Kind;
        preview.Canvas = source.Canvas.Clone();
        if (insideInstance && view.EditingPlacement is { } placement)
            preview = CanvasPreviewRenderer.EditingDocument(SceneEvaluation.Build(preview), view.Document, placement,
                view.EditingRootCanvas, container: view.EditingContainer);
        preview.LayerOpacity = view.Document.LayerOpacity;
        preview.Canvas.BackgroundColor = 0;
        preview.Canvas.Texture = null;
        preview.Canvas.Grid.Visible = false;
        return preview;
    }
}
