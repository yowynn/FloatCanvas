using FloatCanvas.Core;
using FloatCanvas.Windows;
using FloatCanvas.Rendering;
using System.IO;
using System.Globalization;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal sealed partial class DesktopSession
{
    private FrozenRegionCaptureWindow? _globalCaptureWindow;
    private CaptureFeedbackWindow? _captureFeedback;
    private Func<Task<CapturedDesktop>>? _captureGlobalDesktop = null;
    private Func<FrozenRegionCaptureWindow,bool?>? _selectGlobalRegion = null;
    private Action<byte[]> _copyGlobalCapture = png => System.Windows.Clipboard.SetDataObject(PngClipboardData(png), copy: true);

    private async Task CaptureGlobalRegionAsync()
    {
        var output = _settings.CaptureHotkeyOutput;
        bool placeOnCanvas = output == GlobalCaptureOutput.Canvas;
        if (_globalCapture is not null || DocumentOperationBusy || placeOnCanvas && !Active.CanInsertInEditScope) return;
        _captureFeedback?.Dismiss();
        if (placeOnCanvas)
        {
            _inspector?.CompletePendingEdit();
            _editor.Cancel();
        }
        string directory = _settings.CaptureHotkeyDirectory;
        var state=new GlobalCaptureState(Active,_editor.CanvasOrigin,_editor.Parameters.Clone(),_host.IsVisible,_host.IsEditing,output);
        _globalCapture=state;
        bool inserted=false;
        bool copied = false;
        try
        {
            _documentBusy=true;
            var view = placeOnCanvas || state.Visible ? CurrentGroupCanvasView() : null;
            var scene = view?.Document.Clone() ?? new SceneDocument();
            var resources = state.Visible ? ResourceSnapshot(scene) : [];
            var viewing = EditingCanvasView;
            var origin = view?.Origin ?? default;
            var editorMapping=_editor.CurrentCanvasMapping;var editorOrigin=_editor.CanvasOrigin;
            var parameters=WorkingParameters(EditorTool.CaptureRegion).Clone();parameters.Tool=EditorTool.CaptureRegion;
            parameters.CaptureSource=CaptureSource.Background; // Frozen pixels already include the visible composition.
            var revision=Active.PreviewRevision;var scope=Active.EditScopeVersion;
            bool Current()=>!_disposed&&ReferenceEquals(_globalCapture,state)&&(!placeOnCanvas || ReferenceEquals(Active,state.Session)&&Active.PreviewRevision==revision&&Active.EditScopeVersion==scope
                &&_editor.CurrentCanvasMapping.PlaneToScreen==editorMapping.PlaneToScreen&&_editor.CanvasOrigin==editorOrigin&&EditingCanvasView==viewing);
            var presentation = state.Visible ? FreezePresentationCapture(Active) : null;
            using var windows = state.Visible ? FreezeWindowSourceCapture(Active) : null;
            var animation=_renderer.AnimationTime;
            using var desktop=await (_captureGlobalDesktop?.Invoke()??CaptureCleanDesktopAsync());
            if(!Current())return;
            var displays=desktop.DisplayBounds().Select(display => display.RelativeBounds(origin)).ToArray();
            var bounds=desktop.Bounds.RelativeBounds(origin);
            using var combined=state.Visible
                ? await Task.Run(()=>SnapshotImageCommand.ComposeDesktop(scene.Clone(),resources,desktop,origin,animation,presentation,windows,viewing)) : null;
            if(!Current())return;
            var frozen = combined ?? desktop;
            var selectionScene = placeOnCanvas ? scene : new SceneDocument { Viewport = bounds };
            var mapping = placeOnCanvas ? MappingForGroupCanvasView(view!, viewing) : CanvasMapping.Create(selectionScene);
            var selector=new FrozenRegionCaptureWindow(frozen,selectionScene,parameters,mapping,
                origin,placeOnCanvas && _editor.BillboardMode,_editor.BillboardWorkflow);
            _globalCaptureWindow=selector;
            bool? accepted;
            using(var transfer=_host.BeginNativeDialog())
            {
                accepted = _selectGlobalRegion is {} select ? select(selector) : selector.ShowDialog();
            }
            _globalCaptureWindow=null;
            if(accepted != true || !Current()||selector.Selection is not {} selection)return;
            if (!placeOnCanvas) ShowCaptureFeedback(CaptureFeedbackState.Processing, L.Get("Snapshot.Processing"));
            var raster=await Task.Run(()=>SnapshotImageCommand.Render(selectionScene,[],selection,frozen,displays,animation,origin,
                includeBorderInPng: !placeOnCanvas));
            if (!Current()) return;
            if (!raster.HasVisiblePixels)
            {
                if (!placeOnCanvas) ShowCaptureFeedback(CaptureFeedbackState.Failure, L.Get("Snapshot.Empty"));
                return;
            }
            if (!placeOnCanvas)
            {
                _copyGlobalCapture(raster.PngBytes);
                copied = true;
                if (output == GlobalCaptureOutput.ClipboardAndFile)
                {
                    ShowCaptureFeedback(CaptureFeedbackState.Processing, L.Get("Snapshot.CopiedSaving"));
                    string path = await SaveGlobalCaptureAsync(directory, raster.PngBytes, _documentLifetime.Token);
                    if (Current()) ShowCaptureFeedback(CaptureFeedbackState.Success, L.Format("Snapshot.CopiedAndSaved", path));
                }
                else ShowCaptureFeedback(CaptureFeedbackState.Success, L.Get("Snapshot.Copied"));
                return;
            }
            // The authored tool is never changed. Only the completed capture enters editing.
            _documentBusy=false;
            if(!_host.IsEditing&&!SetEditing(true))return;
            if(!_host.IsVisible)_host.SetVisible(true);
            SnapshotImageCommand.Insert(Active,raster,mapping.PlaneToScreen,selection.BillboardDepthLine,selection.BillboardScreenFirst,mapping);
            inserted=true;ScheduleRecovery();
        }
        catch (Exception error) when (!placeOnCanvas && !_documentLifetime.IsCancellationRequested)
        {
            _diagnostics.Write("GlobalCapture.OutputFailed", new { Output = output, Copied = copied }, error);
            if (!_disposed && ReferenceEquals(_globalCapture, state))
                ShowCaptureFeedback(CaptureFeedbackState.Failure, copied
                    ? L.Format("Snapshot.CopiedSaveFailed", directory, error.Message)
                    : L.Format("Snapshot.CopyFailed", error.Message));
        }
        finally
        {
            if (_captureFeedback?.State == CaptureFeedbackState.Processing) _captureFeedback.Dismiss();
            _globalCaptureWindow=null;_documentBusy=false;
            CompleteGlobalCapture(inserted);RefreshToolbarState();RequestRender();
        }
    }

    private void ShowCaptureFeedback(CaptureFeedbackState state, string text)
    {
        if (_disposed) return;
        UpdateStatus(text);
        try { (_captureFeedback ??= new CaptureFeedbackWindow()).Display(state, text, CurrentMonitor()); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _diagnostics.Write("GlobalCapture.FeedbackFailed", new { State = state }, error);
            if (state != CaptureFeedbackState.Processing)
            {
                try { _tray.ShowBalloonTip(4000, L.Get("App.Name"), text, state == CaptureFeedbackState.Failure
                    ? System.Windows.Forms.ToolTipIcon.Warning : System.Windows.Forms.ToolTipIcon.Info); }
                catch (Exception fallbackError) { _diagnostics.Write("GlobalCapture.NotificationFailed", exception: fallbackError); }
            }
        }
    }

    private static async Task<string> SaveGlobalCaptureAsync(string directory, byte[] png, CancellationToken cancellation)
    {
        Directory.CreateDirectory(directory);
        string pending = Path.Combine(directory, $".floatcanvas_{Guid.NewGuid():N}.tmp");
        var timestamp = DateTime.Now;
        try
        {
            await File.WriteAllBytesAsync(pending, png, cancellation).ConfigureAwait(false);
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                string name = "floatcanvas_" + timestamp.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture) + ".png";
                string path = Path.Combine(directory, name);
                try { File.Move(pending, path); return path; }
                catch (IOException) when (File.Exists(path)) { timestamp = timestamp.AddMilliseconds(1); }
            }
        }
        finally { File.Delete(pending); }
    }
}
