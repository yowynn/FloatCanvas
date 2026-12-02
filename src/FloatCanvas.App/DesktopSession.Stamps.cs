using FloatCanvas.Core;
using FloatCanvas.Storage;
using FloatCanvas.Windows;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal sealed partial class DesktopSession
{
    private StampLibraryWindow? _stampWindow;
    private LoadedStamp? _selectedStamp;
    private Guid? _selectedStampId;
    private Guid _selectedStampRevision;
    private bool _selectedStampUsesSource;
    private bool _stampSelectionPending;
    private long _stampSelectionRequest;
    private StampPlacementRequestGuard? _stampPlacementGuard;
    private ColorField? _eyedropper;
    private int? _selectedStampSlot;
    private PropertiesClickSequence? _propertiesClicks;
    private EditorSession? _propertiesClickSession;
    private EditorTool _propertiesClickTool;
    private long _propertiesClickEditingSession;

    private StampPlacementRequestGuard StampRequestGuard
    {
        get
        {
            if (_stampPlacementGuard is not null) return _stampPlacementGuard;
            var guard = _stampPlacementGuard = new(_editor);
            _toolbar.IsVisibleChanged += (_, _) => { if (!_toolbar.IsVisible) guard.Invalidate(); };
            _toolbar.Closed += (_, _) => guard.Dispose();
            return guard;
        }
    }

    private void HandleCanvasPointer(OverlayPointerEvent e)
    {
        using var sceneRead = SceneGraph.BeginReadScope();
        try { HandleCanvasPointerCore(e); }
        finally { ObserveCanvasEdgePan(e); TryRestoreBorrowedTool(); UpdateBrushTipDamage(); }
    }

    private void HandleCanvasPointerCore(OverlayPointerEvent e)
    {
        if (e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick or OverlayPointerKind.Wheel)
            FinishKeyboardNudge();
        _ = CurrentGroupCanvasView();
        if (e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick) ResumeHiddenCanvasPicking();
        if (_eyedropper is not null)
        {
            if (e.Kind == OverlayPointerKind.Wheel || e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick &&
                (e.Button is not (OverlayMouseButton.Left or OverlayMouseButton.Right) || _canvasNavigationSpaceHeld))
                FinishEyedropper(restore: true, restorePickers: false);
            else
            {
                if (!DocumentOperationBusy) HandleEyedropperPointer(e);
                _propertiesClicks?.Reset(); return;
            }
        }
        if (HandleCanvasGridCalibrationPointer(e)) { _propertiesClicks?.Reset(); return; }
        if (_borrowedTool is {} borrowed && e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick) borrowed.Used = true;
        if (HandleCanvasViewingPointer(e)) return;
        if (HandleCanvasContextMenu(e)) return;
        if (Active.IsReadOnly) return;
        if (!_hasEditableCanvasOccurrence)
        {
            if (e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick) UpdateStatus(MissingOccurrenceNotice);
            return;
        }
        if (Active.EditScopeId is { } scope && Active.IsNodeLocked(scope))
        {
            if (e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick) UpdateStatus(L.Get("LayerExperience.LockedBrowse"));
            return;
        }
        if (_editor.Tool == EditorTool.PointerPresentation && !_editor.IsBorrowingSelection)
        {
            ClearProjectionHover();
            _propertiesClicks?.Reset();
            _editor.HandleTemporaryMovePointer(e);
            return;
        }
        ObserveProjectionHover(e);
        if (e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick && e.Button == OverlayMouseButton.Left)
            _editor.ClickPlacementDragThreshold = ClickPlacementThresholdFor(_host.Monitors, e.Position);
        if (e.Kind == OverlayPointerKind.Cancel) _propertiesClicks?.Reset();
        if (e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick) _newCanvasButton?.CancelConfirmation();
        if (_canvasCalibration?.IsAwaitingResolution == true)
        {
            if (e.Kind == OverlayPointerKind.Cancel) _canvasCalibration.CancelDrag();
            else if (e.Kind == OverlayPointerKind.Up && e.Button == OverlayMouseButton.Left) _canvasCalibration.Up();
            _propertiesClicks?.Reset(); return;
        }
        UpdateHiddenCanvasState();
        if (DocumentOperationBusy) { _propertiesClicks?.Reset(); return; }
        if (_editor.HandleTemporaryMovePointer(e)) { SynchronizeCanvasTool(); _propertiesClicks?.Reset(); return; }
        if (HandleInlineTextPointer(e)) { _propertiesClicks?.Reset(); return; }
        bool dismissedProperties = e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick &&
            _inspector is { IsVisible: true, IsPinned: false };
        if (e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick) _inspector?.CompletePendingEdit();
        if (HandleCanvasToolPointer(e) || HandleCalibrationPointer(e)) { _propertiesClicks?.Reset(); return; }
        using var destination = e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick
            ? _windowCoordinator?.DirectTransfer(WindowDismissReason.CanvasPress) : null;
        if (e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick)
        {
            // Commit a color draft before this very gesture reads the tool parameters.
            // The clicked canvas remains the destination throughout the whole dismissal.
            DismissPanelsForCanvasPress();
        }
        _propertiesClicks ??= new((uint)System.Windows.Forms.SystemInformation.DoubleClickTime,
            System.Windows.Forms.SystemInformation.DoubleClickSize.Width, System.Windows.Forms.SystemInformation.DoubleClickSize.Height);
        if (!ReferenceEquals(_propertiesClickSession, Active) || _propertiesClickTool != _editor.Tool ||
            _propertiesClickEditingSession != _host.EditingSessionVersion) _propertiesClicks.Reset();
        _propertiesClickSession = Active; _propertiesClickTool = _editor.Tool;
        _propertiesClickEditingSession = _host.EditingSessionVersion;
        bool propertiesDoubleClick;
        if (_editor.Tool == EditorTool.Text || (e.Modifiers & OverlayModifiers.Control) != 0)
        { _propertiesClicks.Reset(); propertiesDoubleClick = false; }
        else propertiesDoubleClick = _propertiesClicks.Observe(e, dismissedProperties);
        if (_editor.Tool == EditorTool.Stamp && e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick &&
            e.Button == OverlayMouseButton.Left && (e.Modifiers & OverlayModifiers.Control) == 0 &&
            _editor.IsSelectionFrameHit(new(e.Position.X - _editor.CanvasOrigin.X, e.Position.Y - _editor.CanvasOrigin.Y), includeInterior: true))
        {
            _editor.PointerForCanvas(e, propertiesDoubleClick);
            return;
        }
        ValidateSelectedStamp();
        if (_editor.Tool == EditorTool.Stamp && _editor.BillboardMode &&
            _selectedStampId is { } billboardStampId &&
            _stampLibrary.Items.FirstOrDefault(item => item.Id == billboardStampId) is { } rasterEntry)
        {
            if (_selectedStamp is null || _stampSelectionPending) return;
            if (_selectedStampRevision != rasterEntry.Revision)
            { SelectStamp(billboardStampId, useSource: _selectedStampUsesSource, slot: _selectedStampSlot); return; }
            if (!_editor.HasPendingBillboardInsertion)
            {
                var loaded = _selectedStamp; var target = Active; var document = target.Document;
                bool useSource = _selectedStampUsesSource;
                long revision = target.SceneRevision;
                RectD? previewBounds = null;
                if (rasterEntry.Mode != StampSaveMode.RasterMerge || useSource)
                    previewBounds = SceneEvaluation.Build(loaded.Document).Leaves.Select(leaf => ElementGeometry.Bounds(leaf.RenderElement)).DefaultIfEmpty().Aggregate(RectD.Union);
                _editor.BeginBillboardPlacement((depth, center) =>
                {
                    var current = _stampLibrary.Items.FirstOrDefault(item => item.Id == billboardStampId);
                    if (_disposed || _documentStopped || DocumentOperationBusy || !ReferenceEquals(Active, target) ||
                        !ReferenceEquals(target.Document, document) || target.SceneRevision != revision ||
                        current?.Revision != rasterEntry.Revision || _selectedStampId != billboardStampId || _selectedStampUsesSource != useSource) return;
                    PlaceStampSafely(() =>
                    {
                        if (current.Mode == StampSaveMode.RasterMerge && !useSource)
                            StampLibrary.PlaceBillboardRaster(loaded, target, depth, center, current.Name, _editor.CurrentCanvasMapping, NewBillboardImageBounds());
                        else StampLibrary.Place(loaded, target, default, current.Name, new(_editor.CurrentCanvasMapping, center, depth));
                        ScheduleRecovery(); RequestRender();
                    });
                }, previewBounds is { } bounds ? (depth, center) =>
                {
                    try { return new ContainerBillboardInsertion(_editor.CurrentCanvasMapping, center, depth).ResolveCandidate(bounds); }
                    catch (InvalidOperationException) { return null; }
                } : null);
            }
            _editor.PointerForCanvas(e, propertiesDoubleClick);
            return;
        }
        bool press = e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick && e.Button == OverlayMouseButton.Left;
        if (_editor.Tool == EditorTool.Stamp && press)
        {
            if (!_editor.TryToDocument(e.Position, out var stampPoint))
            { UpdateStatus(L.Get("Perspective.InputOutsidePlane")); return; }
            if (_stampSelectionPending) { UpdateStatus(L.Get("Stamp.Loading")); return; }
            if (_selectedStamp is null || _stampLibrary.Items.All(item => item.Id != _selectedStampId))
            { UpdateStatus(L.Get("Stamp.Missing")); return; }
            var current = _stampLibrary.Items.First(item => item.Id == _selectedStampId);
            if (current.Revision != _selectedStampRevision)
            {
                _editor.Cancel();
                var request = StampRequestGuard.Capture(++_stampSelectionRequest, current.Id, current.Revision, _selectedStampUsesSource, stampPoint);
                _ = RunCommand(() => ReloadStampAndPlaceAsync(request));
                return;
            }
            PlaceStampSafely(() => StampLibrary.Place(_selectedStamp, Active, stampPoint, current.Name));
            return;
        }

        int elementCount = Active.Document.Elements.Count;
        _editor.PointerForCanvas(e, propertiesDoubleClick);
        if (Active.Document.Elements.Count > elementCount) _propertiesClicks.Reset();
    }

    private void PlaceStampSafely(Action placement) => RunUiAction(() =>
    {
        try { placement(); }
        catch (InvalidOperationException ex) when (ex.Message == L.Get("Perspective.InputOutsidePlane") ||
            ex.Message == L.Get("Perspective.SnapshotOutsidePlane"))
        { UpdateStatus(ex.Message); RequestRender(); }
    });

    private void DismissPanelsForCanvasPress()
    {
        OverlayContextMenu.CloseAll();
        _toolOptionsPanel?.TryClosePicker();
        _canvasToolOptions?.ClosePickers();
        _windowCoordinator?.DismissTransient(WindowDismissReason.CanvasPress);
        if (_toolbarMenu is not null) _toolbarMenu.IsOpen = false;
    }

    private async Task ReloadStampAndPlaceAsync(StampPlacementRequest request)
    {
        long visibilityVersion = _visibilityCommandVersion;
        var loaded = request.UseSource
            ? await _stampLibrary.LoadSourceAsync(request.StampId, _documentLifetime.Token)
            : await _stampLibrary.LoadStampAsync(request.StampId, _documentLifetime.Token);
        var current = _stampLibrary.Items.FirstOrDefault(item => item.Id == request.StampId);
        if (current is null || _visibilityCommandVersion != visibilityVersion || !StampRequestGuard.CanPlace(request, _stampSelectionRequest, _selectedStampId, current.Revision,
            _host.IsEditing, !_disposed && !_documentStopped && !DocumentOperationBusy)) return;
        _selectedStamp = loaded; _selectedStampRevision = current.Revision;
        StampLibrary.Place(loaded, request.Target, request.Position, current.Name);
    }

    private void SelectStamp(Guid id) => SelectStamp(id, useSource: false);
    private void SelectStampSlot(int slot)
    {
        if (_stampLibrary.Pins[slot] is { } id) SelectStamp(id, useSource: false, slot: slot);
        else UpdateStatus(L.Get("Shortcuts.EmptyStamp"));
    }
    private void SelectStampSource(Guid id) => SelectStamp(id, useSource: true);
    private void SelectStamp(Guid id, bool useSource, int? slot = null) => _ = RunCommand(async () =>
    {
        CloseToolOptions();
        var expected = _stampLibrary.Items.FirstOrDefault(item => item.Id == id);
        if (expected is null) { UpdateStatus(L.Get("Stamp.Missing")); return; }
        CancelBorrowedTool();ForgetBorrowedTool();
        CompleteGlobalCapture(inserted:false,restoreMode:false);
        _selectedStamp = null; _selectedStampId = id;
        _selectedStampSlot = slot; _selectedStampUsesSource = useSource;
        SwitchToolState(EditorTool.Stamp);
        var request = StampRequestGuard.Capture(++_stampSelectionRequest, id, expected.Revision, useSource, default);
        _stampSelectionPending = true; UpdateStatus(L.Get("Stamp.Loading"));
        LoadedStamp loaded;
        try { loaded = useSource ? await _stampLibrary.LoadSourceAsync(id, _documentLifetime.Token) : await _stampLibrary.LoadStampAsync(id, _documentLifetime.Token); }
        finally { if (request.Token == _stampSelectionRequest) _stampSelectionPending = false; }
        var entry = _stampLibrary.Items.FirstOrDefault(item => item.Id == id);
        if (entry is null || !StampRequestGuard.CanContinue(request, _stampSelectionRequest, entry.Revision, !_disposed && !_documentStopped && !DocumentOperationBusy)) return;
        _selectedStamp = loaded; _selectedStampId = id; _selectedStampRevision = entry.Revision;
        _selectedStampUsesSource = useSource;
        SwitchToolState(EditorTool.Stamp);
        if (_stampWindow is not null) SessionWindowCoordinator.Hide(_stampWindow);
        if (!_host.IsEditing) SetEditing(true);
        UpdateStatus(useSource ? L.Get("Stamp.SourceSelected") + entry.Name : entry.Name);
        RequestRender();
    });

    private void ShowStampLibrary() => _ = RunCommand(async () =>
    {
        var request = new WindowSessionRequest(_host.EditingSessionVersion, _host.IsEditing, Active);
        await _stampLibrary.LoadAsync(_documentLifetime.Token);
        if (_disposed || _windowCoordinator?.CanContinue(request, Active) == false) return;
        EnsureStampWindow();
        ShowAppWindow(_stampWindow!, true);
    });

    private void SaveStampSelection() => _ = RunCommand(async () =>
    {
        if (Active.Selection.Count == 0) { UpdateStatus(L.Get("Stamp.NoSelection")); return; }
        var request = new WindowSessionRequest(_host.EditingSessionVersion, _host.IsEditing, Active);
        var selection = Active.Selection.ToHashSet();
        await _stampLibrary.LoadAsync(_documentLifetime.Token);
        if (_disposed || _windowCoordinator?.CanContinue(request, Active) == false || !selection.SetEquals(Active.Selection)) return;
        EnsureStampWindow();
        await _stampWindow!.SaveSelectionFromToolbarAsync(_toolbar);
    });

    private void EnsureStampWindow()
    {
        if (_stampWindow is null)
        {
            _stampWindow = new StampLibraryWindow(_stampLibrary, () => Active, SelectStamp, () => !DocumentOperationBusy, SelectStampSource);
            _stampWindow.PrepareRendering=PrepareStampRenderingAsync;
            _stampWindow.SelectionSaved += RevealCanvasAfterAction;
            _stampWindow.CommandKey += OnKey;
            ConfigureAppWindow(_stampWindow);
            _stampWindow.Closed += (_, _) => _stampWindow = null;
        }
    }

    private void ValidateSelectedStamp()
    {
        if (_editor.Tool != EditorTool.Stamp || _selectedStampId is not { } id) return;
        if (_stampLibrary.Items.Any(item => item.Id == id) &&
            (_selectedStampSlot is not { } slot || _stampLibrary.Pins[slot] == id)) return;
        _selectedStamp = null; _selectedStampId = null; _stampSelectionRequest++;
        _selectedStampSlot = null; _stampSelectionPending = false;
        SwitchToolState(EditorTool.Select);
    }

    private void OpenLayers()
    {
        if (_layers?.IsVisible == true) return;
        _layersWanted = false;
        ToggleLayers();
    }

    private void ToggleLayers()
    {
        _editor.Cancel(); _layersWanted = !_layersWanted;
        if (_layers is null)
        {
            _layers = new LayersWindow(() => Active, () => !DocumentOperationBusy)
                { AddLayerToolActions = AddLayerToolActions };
            ConfigureAppWindow(_layers);
            _layers.CommandKey += OnKey;
            _layers.RootCanvasRequested += SwitchRootCanvas;
            _layers.SelectionApplied += RevealCanvasAfterAction;
            _windowCoordinator?.Register(_layers, () => true);
            _layers.Dismissed += () => _layersWanted = false;
            ConnectPrefabLayers(_layers);
        }
        if (_layersWanted) { _layers.PrepareForShow(); ShowAppWindow(_layers, true); }
        else SessionWindowCoordinator.Hide(_layers);
    }
}
