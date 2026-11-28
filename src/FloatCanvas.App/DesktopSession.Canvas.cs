using FloatCanvas.Core;
using FloatCanvas.Windows;
using SkiaSharp;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal sealed partial class DesktopSession
{
    private readonly CanvasCalibrationController _canvasCalibration = new();
    private readonly CanvasGridScaleController _canvasGridScale = new();
    private CanvasToolOptions? _canvasToolOptions;
    private CanvasColorEdit? _canvasColorEdit;
    private CanvasColorEdit? _canvasNumericEdit;
    private EditorSession? _calibrationSession;
    private bool _canvasSafetyPromptOpen;
    private bool _synchronizingCanvasTool;
    private SceneDocument? _canvasOriginDocument;
    private double _canvasGuideOpacity = 1;
    private CanvasPreviewAppearance? _canvasPreviewAppearance;
    private CanvasPreviewAppearance PreviewAppearance => _canvasPreviewAppearance ??= new();
    private Window[] _canvasPlacementWindows = [];
    private EditorSession? _canvasPlacementSession;
    private long _canvasPlacementEditingVersion;
    private bool IsCanvasSettingsOpen => IsToolOptionsOpen && _editor.Tool == EditorTool.Canvas;

    private void InitializeCanvasTool()
    {
        _canvasCalibration.Changed += () =>
        {
            if (_canvasCalibration.IsPlacing) _canvasDraftRevision++;
            _canvasToolOptions?.RefreshGridCounts(CurrentCanvasSettings.Projection);
            RequestRender(); ScheduleRecovery();
        };
        _canvasCalibration.Error += error => UpdateStatus(L.Get(error == "Canvas.RelocateFailed" || _canvasCalibration.IsPlacing ? error : "Canvas.DragBoundary"));
        _canvasCalibration.ResolutionRequired += QueueCanvasSafetyResolution;
        SynchronizeFlatGridOrigin();
    }

    private void ToggleCanvasSettings() => ActivateTool(EditorTool.Canvas);

    private void OpenCanvasSettings()
    {
        if (!CanEditDisplayedCanvas) { UpdateStatus(L.Get("GroupCanvas.EditPreviewInIndependent")); return; }
        if (DocumentOperationBusy || !_host.IsEditing || _editor.Tool != EditorTool.Canvas) return;
        SynchronizeFlatGridOrigin();
        EnsureCanvasToolOptions();
        ShowCurrentToolOptions();
    }

    private CanvasToolOptions EnsureCanvasToolOptions()
    {
        if (_canvasToolOptions is null)
        {
            var window = _canvasToolOptions = new(historySession: () => Active, stateStore: _toolStateStore);
            _toolOptionsPanel.SetCanvasContent(window);
            window.ResetDisplaySelected += device =>
            {
                try { RememberCanvasReferenceDisplay(_settings, device); }
                finally { RefreshCanvasReferenceMonitors(); }
            };
            _canvasColorEdit = new(() => Active, () => !DocumentOperationBusy && _host.IsEditing && IsCanvasWindowTargetCurrent,
                () => { _canvasGridScale.Cancel(); _canvasCalibration.CancelDrag(); _editor.Cancel(); CancelSnapshotCapture("CanvasSettingsChanged"); CancelLivePreparation(); },
                () => { SynchronizeCanvasTool(); RequestRender(); }, CaptureCanvasSettingsTarget);
            window.BeginColorGesture = _canvasColorEdit.Begin;
            window.ColorGestureCompleted += _canvasColorEdit.Complete;
            _canvasNumericEdit = new(() => Active, () => !DocumentOperationBusy && _host.IsEditing && IsCanvasWindowTargetCurrent,
                () => { _canvasGridScale.Cancel(); _canvasCalibration.CancelDrag(); _editor.Cancel(); CancelSnapshotCapture("CanvasSettingsChanged"); CancelLivePreparation(); },
                () => { SynchronizeCanvasTool(); RequestRender(); }, CaptureCanvasSettingsTarget);
            window.BeginNumericGesture = _canvasNumericEdit.Begin;
            window.NumericGestureCompleted += commit =>
            {
                _canvasNumericEdit.Complete(commit);
                if (IsCanvasWindowTargetCurrent) window.RefreshAfterNumericGesture(CurrentCanvasSettings);
            };
            void ColorChange(Action<CanvasSettings> update)
            {
                if (!IsCanvasWindowTargetCurrent) return;
                if (_canvasColorEdit.IsActive) { _canvasColorEdit.Preview(update); return; }
                ChangeCanvas(update);
            }
            window.BackgroundChanged += color => ColorChange(c => c.BackgroundColor = color);
            window.TextureChanged += texture =>
            {
                if (!IsCanvasWindowTargetCurrent) return;
                ChangeCanvas(c => c.Texture = texture);
                if (_canvasNumericEdit?.IsActive != true) RefreshCanvasSettingsTarget();
            };
            window.ImportTextureRequested += () => _ = RunCommand(ImportCanvasTextureAsync);
            window.EyedropperRequested += BeginEyedropper;
            window.ProjectionChanged += enabled => { if (IsCanvasWindowTargetCurrent) SetCanvasProjection(enabled); };
            window.DepthPriorityOcclusionChanged += enabled =>
            {
                if (_canvasWindowTarget?.IsCurrent != true || DocumentOperationBusy || !_host.IsEditing || Active.IsTransactionActive ||
                    window.DisplayedSettings is not { Projection.Enabled: true } || !PreviewAppearance.SetDepth(enabled)) return;
                // Old pixels must not be picked using the new occlusion order.
                // The next presented frame supplies both the image and its picking scene.
                _editor.SuspendPresentedPicking();
                window.RefreshPreviewControls(enabled, _canvasGuideOpacity);
                RequestRender();
            };
            window.GridCountsChanged += (columns, rows) => { if (IsCanvasWindowTargetCurrent) SetCanvasGridCounts(columns, rows); };
            window.GridSizeChanged += size => { if (IsCanvasWindowTargetCurrent) SetCanvasGridSize(size); };
            window.PlaneSizeChanged += (width, height) => { if (IsCanvasWindowTargetCurrent) ResizeCanvasPlane(width, height); };
            window.GridOriginChanged += origin => { if (IsCanvasWindowTargetCurrent) SetCanvasGridOrigin(origin); };
            window.GridOriginToPinRequested += () => { if (IsCanvasWindowTargetCurrent) { AlignCanvasGridOriginToPin(); RefreshCanvasSettingsTarget(); } };
            window.RectificationPreviewRequested += () => { if (IsCanvasWindowTargetCurrent) _ = RunCommand(ShowCanvasRectificationPreviewAsync); };
            window.GridCalibrationRequested += () => { if (IsCanvasWindowTargetCurrent) BeginCanvasGridCalibration(); };
            window.PinLocationChanged += location => { if (IsCanvasWindowTargetCurrent) SetCanvasPinLocation(location); };
            window.GridSizeLockChanged += locked => { if (IsCanvasWindowTargetCurrent) SetCanvasGridSizeLock(locked); };
            window.ResetDisplayRequested += device => { if (IsCanvasWindowTargetCurrent) ResetCanvasProjectionOnDisplay(device); };
            window.FourLinesRequested += () => { if (IsCanvasWindowTargetCurrent) BeginCanvasFourLines(); };
            window.FourPointsRequested += () => { if (IsCanvasWindowTargetCurrent) BeginCanvasFourPoints(); };
            window.GuideOpacityChanged += opacity => { _canvasGuideOpacity = opacity; RequestRender(); };
            window.GridVisibilityChanged += visible =>
            {
                if (!IsCanvasWindowTargetCurrent) return;
                ChangeCanvas(c => { EnsureCanvasReference(c); c.Grid.Visible = visible; });
                RefreshCanvasSettingsTarget();
            };
            window.GridColorChanged += color => ColorChange(c => c.Grid.Color = color);
            window.GridWidthChanged += width => { if (IsCanvasWindowTargetCurrent) ChangeCanvas(c => c.Grid.Width = width); };
            window.GridPatternChanged += pattern => { if (IsCanvasWindowTargetCurrent) ChangeCanvas(c => c.Grid.Pattern = pattern); };
            window.PresetApplied += preset => { if (IsCanvasWindowTargetCurrent) ApplyCanvasPreset(preset); };

        }
        RefreshCanvasReferenceMonitors();
        RefreshCanvasSettingsTarget();
        return _canvasToolOptions;
    }

    private void DismissCanvasSettings(WindowDismissReason reason = WindowDismissReason.Close)
    { if (IsCanvasSettingsOpen) DismissToolOptions(reason); }

    private RectD PrimaryCanvasReferenceViewport()
    {
        var bounds = _host.PrimaryMonitor.Bounds;
        return new(bounds.Left - _editor.ScreenOrigin.X, bounds.Top - _editor.ScreenOrigin.Y, bounds.Width, bounds.Height);
    }

    private PointD FlatCanvasPin => new PointD(_host.PrimaryMonitor.Bounds.Left + _host.PrimaryMonitor.Bounds.Width / 2d,
        _host.PrimaryMonitor.Bounds.Top + _host.PrimaryMonitor.Bounds.Height / 2d) - _editor.CanvasOrigin;

    private void SetCanvasGridOrigin(PointD origin) => ChangeCanvas(settings =>
    {
        if (settings.Projection.Enabled) { EnsureCanvasReference(settings); settings.Grid.PlaneOrigin = origin; }
        else settings.Grid.FlatOrigin = origin;
    });

    private void AlignCanvasGridOriginToPin() => ChangeCanvas(settings =>
    {
        if (settings.Projection.Enabled) { EnsureCanvasReference(settings); settings.Grid.PlaneOrigin = settings.Projection.PinPoint; }
        else settings.Grid.FlatOrigin = FlatCanvasPin;
    });

    private void SynchronizeFlatGridOrigin()
    {
        if (HasPrefabEditContext || _groupCanvasMode == GroupCanvasMode.Temporary) { _canvasOriginDocument = Active.Document; return; }
        if (_host.Monitors.Count == 0) return;
        var primary = _host.PrimaryMonitor.Bounds;
        Active.Document.Canvas.Grid.FlatOrigin ??= new PointD(primary.Left + primary.Width / 2d, primary.Top + primary.Height / 2d) - _editor.ScreenOrigin;
        Active.Document.Canvas.Grid.FlatCellSize ??= CanvasGridGeometry.ResolveCellSize(Active.Document.Canvas, Active.Document.Viewport);
        _canvasOriginDocument = Active.Document;
    }

    private RectD CanvasReferenceViewport()
    {
        var viewport = PrimaryCanvasReferenceViewport().Intersect(CurrentCanvasViewport);
        return viewport.IsEmpty ? CurrentCanvasViewport : viewport;
    }

    private void RefreshCanvasReferenceMonitors()
    {
        _canvasToolOptions?.SetReferenceMonitors(_host.Monitors, _settings.CanvasReferenceDisplay);
    }

    private void ResetCanvasProjectionOnDisplay(string? device)
    {
        if (DocumentOperationBusy || !_host.IsEditing) return;
        RememberCanvasReferenceDisplay(_settings, device);
        ResetCanvasProjection(ResolveCanvasReferenceBounds(_host.Monitors, device, default, _editor.ScreenOrigin, CurrentCanvasViewport));
        RefreshCanvasReferenceMonitors();
    }

    internal static void NormalizeCanvasResetDisplay(UserSettings settings, IReadOnlyList<MonitorInfo> monitors)
    {
        if (settings.CanvasReferenceDisplay is not null && (monitors.Count <= 1 || !monitors.Any(m => m.DeviceName == settings.CanvasReferenceDisplay)))
            RememberCanvasReferenceDisplay(settings, null);
    }

    internal static void RememberCanvasReferenceDisplay(UserSettings settings, string? device)
    {
        if (device is not null) ArgumentException.ThrowIfNullOrWhiteSpace(device);
        if (settings.CanvasReferenceDisplay == device) return;
        var previous = settings.CanvasReferenceDisplay;
        settings.CanvasReferenceDisplay = device;
        try { settings.Save(); }
        catch { settings.CanvasReferenceDisplay = previous; throw; }
    }

    internal static RectD ResolveCanvasReferenceBounds(IReadOnlyList<MonitorInfo> monitors, string? selectedDevice,
        PointD fallback, PointD sourceOrigin, RectD viewport)
    {
        var monitor = SelectCanvasReferenceMonitor(monitors, selectedDevice, fallback);
        var bounds = new RectD(monitor.Bounds.Left - sourceOrigin.X, monitor.Bounds.Top - sourceOrigin.Y,
            monitor.Bounds.Width, monitor.Bounds.Height).Intersect(viewport);
        return bounds.IsEmpty ? viewport : bounds;
    }

    private static MonitorInfo SelectCanvasReferenceMonitor(IReadOnlyList<MonitorInfo> monitors, string? selectedDevice, PointD fallback) =>
        monitors.FirstOrDefault(m => m.DeviceName == selectedDevice) ??
        monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];

    private void EnsureCanvasReference(CanvasSettings settings)
    {
        if (settings.Projection.Quad.Count == 4) { CanvasProjectionGeometry.InitializePlane(settings); return; }
        var old = settings.Projection;
        double size = CanvasGridGeometry.ResolveCellSize(settings, CanvasReferenceViewport());
        settings.Projection = CanvasGridGeometry.CreateFlatReference(CanvasReferenceViewport(), old.Columns, old.Rows, size);
        settings.Projection.Enabled = old.Enabled;
        CanvasProjectionGeometry.InitializePlane(settings);

    }

    private void ChangeCanvas(Action<CanvasSettings> change)
    {
        if (Active.IsReadOnly) { UpdateStatus(L.Get("GroupCanvas.ReadOnly")); return; }
        if (DocumentOperationBusy || !_host.IsEditing || !CanEditDisplayedCanvas) return;
        if (_canvasNumericEdit is { IsActive: true })
        {
            _canvasNumericEdit.Preview(change);
            return;
        }
        _canvasGridScale.Cancel(); _canvasCalibration.CancelDrag(); _editor.Cancel();
        CancelSnapshotCapture("CanvasSettingsChanged"); CancelLivePreparation();
        CaptureCanvasSettingsTarget().Change(change);
        SynchronizeFlatGridOrigin(); SynchronizeCanvasTool();
        RefreshBillboardState();
        RequestRender();
    }

    private void SetCanvasProjection(bool enabled)
    {
        if (!enabled) EndCanvasCalibration();
        ChangeCanvas(settings =>
        {
            EnsureCanvasReference(settings);
            if (enabled && !CanvasCalibration.IsValidProjection(settings.Projection.Matrix))
            { UpdateStatus(L.Get("Canvas.UnstableProjection")); return; }
            CanvasCalibration.SetEnabled(settings, enabled);
        });
    }

    private void SetCanvasGridSize(double size)
    {
        if (!double.IsFinite(size) || size is < 1 or > CanvasGridGeometry.MaximumCellSize) return;
        if (CanvasGridGeometry.ResolveCellSize(CurrentCanvasSettings, CanvasReferenceViewport()) == size) return;
        ChangeCanvas(settings =>
        {
            EnsureCanvasReference(settings);
            if (settings.Projection.Enabled) settings.Grid.PlaneCellSize = size;
            else CanvasGridScaleController.ApplyGridSize(settings, CanvasReferenceViewport(), size);
        });
    }

    private void ApplyCanvasPreset(CanvasPresetParameters parameters)
    {
        if (DocumentOperationBusy || !_host.IsEditing) return;
        CanvasSettings preset;
        try
        {
            preset = CanvasPresetLibrary.Apply(parameters, CurrentCanvasSettings,
                CanvasReferenceViewport(), CurrentCanvasViewport);
        }
        catch (Exception ex) when (ex is ArgumentException or System.IO.IOException or System.IO.InvalidDataException)
        {
            UpdateStatus(ex.Message);
            RefreshCanvasSettingsTarget();
            return;
        }
        EndCanvasCalibration();
        ChangeCanvas(settings =>
        {
            settings.BackgroundColor = preset.BackgroundColor;
            settings.Texture = preset.Texture;
            settings.DepthPriorityOcclusion = preset.DepthPriorityOcclusion;
            settings.Grid = preset.Grid;
            settings.Projection = preset.Projection;
        });
        // The gallery captures its applied baseline when this callback returns.
        // Publish the committed target now, before the deferred render refresh.
        RefreshCanvasSettingsTarget();
    }

    private void SetCanvasGridCounts(int columns, int rows)
    {
        if (!CurrentCanvasSettings.Projection.Enabled || CurrentCanvasSettings.Projection.LockedGridCellSize.HasValue) return;
        ChangeCanvas(settings =>
        {
            var original = settings.Projection;
            if (original.PlaneBounds is { } plane)
            { settings.Grid.PlaneCellSize = plane.Width / columns; return; }
            if (original.Columns == columns && original.Rows == rows) return;
            if (original.Quad.Count == 0)
            {
                settings.Projection = CanvasCalibration.CreateInitial(CanvasReferenceViewport(), columns, rows);
                settings.Grid.FlatCellSize = settings.Projection.GridCellSize;
                return;
            }
            var draft = original.Clone(); draft.PinPlanePoint = original.PinPoint; draft.Columns = columns; draft.Rows = rows;
            if (CanvasCalibration.TryCalibrate(draft, original.Quad, CurrentCanvasViewport, out var calibrated, out var error))
            { calibrated.Enabled = original.Enabled; settings.Projection = calibrated; settings.Grid.FlatCellSize = calibrated.GridCellSize; }
            else UpdateStatus(L.Get(error!));
        });
    }

    private void SetCanvasPinLocation(CanvasPinLocation location)
    {
        if (!CurrentCanvasSettings.Projection.Enabled || CurrentCanvasSettings.Projection.PinLocation == location) return;
        ChangeCanvas(settings =>
        {
            EnsureCanvasReference(settings);
            if (CanvasCalibration.TryChangePin(settings.Projection, location, CurrentCanvasViewport, out var next, out var error))
                settings.Projection = next;
            else UpdateStatus(L.Get(error!));
        });
    }

    private void SetCanvasGridSizeLock(bool locked)
    {
        if (!CurrentCanvasSettings.Projection.Enabled || locked == CurrentCanvasSettings.Projection.LockedGridCellSize.HasValue) return;
        ChangeCanvas(settings =>
        {
            EnsureCanvasReference(settings);
            settings.Projection.LockedGridCellSize = locked ? settings.Projection.CellSize : null;
            settings.Grid.FlatCellSize = settings.Projection.GridCellSize;
        });
    }

    private void ResetCanvasProjection(RectD? reference = null)
    {
        try { ChangeCanvas(settings =>
        {
            settings.Projection = CreateResetCanvasProjection(settings, reference ?? CanvasReferenceViewport());
            if (settings.Projection.PlaneBounds is null) settings.Grid.FlatCellSize = settings.Projection.GridCellSize;
            else settings.Grid.PlaneOrigin = settings.Projection.PinPoint;
            settings.Grid.FlatTranslation = default;
        }); }
        catch (ArgumentOutOfRangeException) { UpdateStatus(L.Get("Canvas.InvalidGrid")); }
    }

    internal static CanvasProjectionSettings CreateResetCanvasProjection(CanvasSettings settings, RectD reference)
    {
        var old = settings.Projection;
        if (old.PlaneBounds is { } plane)
        {
            var bounds = new RectD(reference.Center.X - plane.Width / 2, reference.Center.Y - plane.Height / 2, plane.Width, plane.Height);
            var next = old.Clone(); next.PlaneBounds = bounds; next.Origin = new(bounds.X, bounds.Y);
            next.Matrix = Projective2D.Identity;
            next.Quad = [new(bounds.Left, bounds.Top), new(bounds.Right, bounds.Top), new(bounds.Right, bounds.Bottom), new(bounds.Left, bounds.Bottom)];
            next.PinPlanePoint = CanvasProjectionGeometry.PinPoint(bounds, next.PinLocation);
            return next;
        }
        var reset = CanvasCalibration.CreateInitial(reference, old.Columns, old.Rows);
        reset.PinLocation = old.PinLocation;
        reset.PinPlanePoint = reset.PinPoint;
        if (old.LockedGridCellSize is { } lockedSize)
            reset.LockedGridCellSize = reset.CellSize * (lockedSize / old.CellSize);
        reset.Enabled = old.Enabled;
        return reset;
    }

    private void EndCanvasCalibration(bool hidePanel = false, bool restoreWindows = true)
    {
        _canvasCalibrationRequested = false;
        ClearCanvasGridCalibration();
        _canvasGridScale?.Cancel();
        _calibrationSession = null;
        _calibrationTarget = null;
        if (_canvasCalibration.IsActive) _canvasCalibration.End();
        if (!restoreWindows && !_disposed && _canvasPlacementSession is not null)
            _windowCoordinator?.RememberPinnedForResume(_canvasPlacementWindows);
        RestoreCanvasPlacementWindows(restoreWindows, restoreToolWindows: !hidePanel);
        if (hidePanel) DismissCanvasSettings();
    }

    private bool _canvasCalibrationRequested;
    private void BeginCanvasCalibrationTool()
    {
        if (Active.IsReadOnly || DocumentOperationBusy || !_host.IsEditing || !CanEditDisplayedCanvas) return;
        _editor.Cancel();
        if (_editor.Tool != EditorTool.Canvas) SwitchToolState(EditorTool.Canvas);
        _canvasCalibrationRequested = true;
        SynchronizeCanvasTool(); RequestRender();
    }

    private void BeginCanvasFourPoints()
    {
        if(DocumentOperationBusy||!_host.IsEditing||!CanEditDisplayedCanvas)return;
        CancelCanvasInteractionForAction();
        _editor.Cancel();CloseImageDrop();CancelSnapshotCapture("CanvasFourPoints");CancelLivePreparation();
        if (_editor.Tool != EditorTool.Canvas) SwitchToolState(EditorTool.Canvas);
        var target = CaptureCanvasSettingsTarget();
        if (!TrySuspendCanvasPlacementWindows(target, "FourPoints")) return;
        _calibrationSession=Active;
        _calibrationTarget=target;
        _canvasCalibration.BeginPlacement(Active, _calibrationTarget);
        UpdateStatus(L.Get("Canvas.FourPointsHint"));RequestRender();
    }

    private void CancelCanvasFourPoints()
    {
        _canvasCalibration.End();
        RestoreCanvasPlacementWindows();
        SynchronizeCanvasTool();
    }

    private bool TrySuspendCanvasPlacementWindows(CanvasSettingsTarget target, string operation)
    {
        if (_canvasPlacementSession is not null) return true;
        _canvasPlacementSession = Active;
        _canvasPlacementTarget = target;
        _canvasPlacementEditingVersion = _host.EditingSessionVersion;
        _canvasPlacementWindows = _app.Windows.Cast<Window>().Where(window => window.IsVisible &&
            !WindowRevealGate.IsConcealed(window) && !ReferenceEquals(window, _toolbar)).ToArray();
        if (TryHidePanelsForCanvas(operation, _canvasPlacementWindows)) return true;
        RestoreCanvasPlacementWindows();
        return false;
    }

    private bool TryHidePanelsForCanvas(string operation, Window[] windows, Action? prepare = null)
    {
        long version = _host.EditingSessionVersion;
        nint foregroundBefore = SessionWindowCoordinator.CurrentForeground;
        nint focusBefore = SessionWindowCoordinator.CurrentKeyboardFocus;
        bool transferred = _windowCoordinator?.TryHideTemporarilyForCanvas(windows, prepare) == true;
        _diagnostics.Write("Canvas.PanelHandoff", new
        {
            Operation = operation, Transferred = transferred, Windows = windows.Length, _host.UsesSystemInput,
            Session = version, SessionAfter = _host.EditingSessionVersion,
            ForegroundBefore = foregroundBefore.ToInt64(), ForegroundAfter = SessionWindowCoordinator.CurrentForeground.ToInt64(),
            FocusBefore = focusBefore.ToInt64(), FocusAfter = SessionWindowCoordinator.CurrentKeyboardFocus.ToInt64()
        });
        if (!transferred && _host.IsEditing && _host.EditingSessionVersion == version)
            UpdateStatus(L.Get("Canvas.InputHandoffUnavailable"));
        return transferred;
    }

    private void RestoreCanvasPlacementWindows(bool restore = true, bool restoreToolWindows = true)
    {
        var windows = _canvasPlacementWindows;
        var expected = _canvasPlacementSession;
        var target = _canvasPlacementTarget;
        long version = _canvasPlacementEditingVersion;
        _canvasPlacementWindows = []; _canvasPlacementSession = null; _canvasPlacementTarget = null;
        if (!restore || expected is null || _disposed || !_host.IsEditing ||
            _host.EditingSessionVersion != version || !ReferenceEquals(expected, Active) || target?.IsCurrent == false) return;
        using var transition = _host.BeginInternalWindowTransition();
        foreach (var window in windows)
        {
            // A window can be closed, or its document replaced, while the canvas owns input.
            if (window.IsVisible || !_app.Windows.Cast<Window>().Contains(window)) continue;
            if (!restoreToolWindows && ReferenceEquals(window, _toolOptionsWindow)) continue;
            if (ReferenceEquals(window, _toolOptionsWindow)) _toolOptionsPanel.PrepareForShow();
            else if (window is InspectorWindow inspector) inspector.PrepareForShow();
            else if (window is LayersWindow layers) layers.PrepareForShow();
            SessionWindowCoordinator.Show(window);
        }
    }

    private void ValidateCanvasCalibrationSession()
    {
        if (!ReferenceEquals(_canvasOriginDocument, Active.Document)) SynchronizeFlatGridOrigin();
        if (_calibrationSession is not null && (!ReferenceEquals(_calibrationSession, Active) || _calibrationTarget?.IsCurrent != true)) EndCanvasCalibration(hidePanel: true);
        SynchronizeCanvasTool();
    }

    private void SynchronizeCanvasTool()
    {
        if (_synchronizingCanvasTool) return;
        if (_canvasGridCalibrationSession is not null)
        { if (!CanvasSamplingCurrent) CancelCanvasGridCalibration(); else return; }
        _synchronizingCanvasTool = true;
        try
        {
            bool selected = _editor.Tool == EditorTool.Canvas && _host.IsEditing &&
                !_disposed && !Active.IsReadOnly && !_editor.IsTemporaryMove && CanEditDisplayedCanvas && (!DocumentOperationBusy || _canvasCalibration.IsAwaitingResolution);
            if (!selected)
            {
                _canvasGridScale?.Cancel();
                if (_canvasCalibration.IsActive) EndCanvasCalibration();
                return;
            }
            if (CurrentCanvasSettings.Projection.Enabled || _canvasCalibration.IsPlacing)
            {
                _canvasGridScale?.Cancel();
                if (!_canvasCalibration.IsActive || !ReferenceEquals(_calibrationSession, Active) || _calibrationTarget?.IsCurrent != true)
                {
                    _calibrationSession = Active;
                    _calibrationTarget = CaptureCanvasSettingsTarget();
                    _canvasCalibration.Begin(Active, _calibrationTarget);
                }
            }
            else if (_canvasCalibration.IsActive) EndCanvasCalibration();
        }
        finally { _synchronizingCanvasTool = false; }
    }

    private bool HandleCanvasToolPointer(OverlayPointerEvent e)
    {
        if (_editor.Tool != EditorTool.Canvas) return false;
        if (e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick)
        {
            using var destination = _windowCoordinator?.DirectTransfer(WindowDismissReason.CanvasPress);
            DismissPanelsForCanvasPress();
        }
        if (e.Kind == OverlayPointerKind.Down && e.Button == OverlayMouseButton.Right)
        {
            _canvasGridScale.Cancel(); _canvasCalibration.CancelDrag();
            ActivateTool(EditorTool.Select); return true;
        }
        SynchronizeCanvasTool();
        if (HandleCalibrationPointer(e)) return true;
        var point = EditingCanvasView.ToCanvas(new(e.Position.X - _editor.CanvasOrigin.X, e.Position.Y - _editor.CanvasOrigin.Y));
        if (e.Kind == OverlayPointerKind.Cancel) _canvasGridScale.Cancel();
        else if (_canvasGridScale.IsDragging && e.Kind == OverlayPointerKind.Move) _canvasGridScale.Move(point);
        else if (_canvasGridScale.IsDragging && e.Kind == OverlayPointerKind.Up && e.Button == OverlayMouseButton.Left)
        { _canvasGridScale.Move(point); _canvasGridScale.Up(); }
        else if (!CurrentCanvasSettings.Projection.Enabled)
        {
            if (e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick && e.Button == OverlayMouseButton.Left)
                _canvasGridScale.DownPan(Active, point, CanvasReferenceViewport(), CaptureCanvasSettingsTarget());

        }
        return true;
    }

    private bool HandleCalibrationPointer(OverlayPointerEvent e)
    {
        if (!_canvasCalibration.IsActive) return false;
        _canvasCalibration.ViewZoom = EditingCanvasView.Zoom;
        var point = EditingCanvasView.ToCanvas(new(e.Position.X - _editor.CanvasOrigin.X, e.Position.Y - _editor.CanvasOrigin.Y));
        if (e.Kind == OverlayPointerKind.Cancel) _canvasCalibration.CancelDrag();
        else if (e.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick && e.Button == OverlayMouseButton.Left) _canvasCalibration.Down(point);
        else if (e.Kind == OverlayPointerKind.Move) _canvasCalibration.Move(point, e.Modifiers);
        else if (e.Kind == OverlayPointerKind.Up && e.Button == OverlayMouseButton.Left)
        {
            _canvasCalibration.Move(point, e.Modifiers); _canvasCalibration.Up();
            if (!_canvasCalibration.IsPlacing && !_canvasCalibration.IsDragging && !_canvasCalibration.IsAwaitingResolution)
                RestoreCanvasPlacementWindows();
        }
        return true;
    }

    private void QueueCanvasSafetyResolution()
    {
        var expected = Active; long transaction = expected.TransactionId;
        // Let the native mouse-up release capture before transferring focus to the dialog.
        _toolbar.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Normal, new Action(() =>
        {
            if (_canvasSafetyPromptOpen || !_canvasCalibration.IsAwaitingResolution ||
                !ReferenceEquals(expected, Active) || expected.TransactionId != transaction || !expected.IsTransactionActive) return;
            _canvasSafetyPromptOpen = true;
            try
            {
                bool canRelocate = _calibrationTarget?.IsCurrent == true && CanvasSafetyResolution.TryRelocate(_calibrationTarget.CreateDisplayDocument(), _canvasCalibration.AffectedLayerIds);
                var dialog = CanvasSafetyDialog.Create(IsCanvasSettingsOpen ? _toolOptionsWindow : _toolbar,
                    _canvasCalibration.AffectedLayerIds.Count, canRelocate);
                SessionWindowCoordinator.ShowModal(dialog.Window);
                if (!_canvasCalibration.Resolve(dialog.Result()) && _canvasCalibration.IsAwaitingResolution)
                    _canvasCalibration.Resolve(CanvasSafetyAction.Cancel);
            }
            catch (Exception ex)
            {
                // A dialog/focus failure must never implicitly apply a destructive resolution.
                _canvasCalibration.CancelDrag(); UpdateStatus(ex.Message);
            }
            finally
            {
                _canvasSafetyPromptOpen = false;
                if (!_canvasCalibration.IsPlacing && !_canvasCalibration.IsDragging && !_canvasCalibration.IsAwaitingResolution)
                    RestoreCanvasPlacementWindows();
                RequestRender(); ScheduleRecovery();
            }
        }));
    }

    private void DrawCanvasCalibration(SKCanvas canvas)
    {
        if (_canvasGridCalibrationSession is not null) { DrawCanvasGridCalibration(canvas); return; }
        if (!_canvasCalibration.IsActive)
        {
            if (_editor.Tool == EditorTool.Canvas && !_editor.IsTemporaryMove && !CurrentCanvasSettings.Projection.Enabled)
                DrawFlatCanvasReferenceMarkers(canvas, CurrentCanvasSettings, EditingCanvasView, CurrentCanvasViewport, FlatCanvasPin);
            return;
        }
        DrawCanvasSafetyBoundary(canvas);
        if(_canvasCalibration.IsPlacing){DrawCanvasFourPoints(canvas);return;}
        var settings = CurrentCanvasSettings.Projection;
        if (settings.Quad.Count != 4) return;
        var quad = settings.Quad.Select(EditingCanvasView.ToView).ToArray();
        using var line = new SKPaint { Color = SKColors.Black.WithAlpha(210), StrokeWidth = 3, IsAntialias = true, Style = SKPaintStyle.Stroke };
        DrawScreenPolygon(canvas, quad, line);
        line.Color = _canvasCalibration.IsDragConstrained ? new(190, 120, 0) : new(35,131,226); line.StrokeWidth = 1.5f;
        DrawScreenPolygon(canvas, quad, line);
        using var fill = new SKPaint { Color = SKColors.White, IsAntialias = true };
        foreach (var p in quad)
        {
            canvas.DrawCircle((float)p.X, (float)p.Y, 7, fill);
            canvas.DrawCircle((float)p.X, (float)p.Y, 7, line);
        }
        for (int i = 0; i < 4; i++)
        {
            var p = (quad[i] + quad[(i+1)%4]) * .5;
            canvas.DrawRect((float)p.X-4,(float)p.Y-4,8,8,fill);
            canvas.DrawRect((float)p.X-4,(float)p.Y-4,8,8,line);
        }
        var center = EditingCanvasView.ToView(CanvasGridGeometry.ReferenceCenter(settings));
        float x = (float)center.X, y = (float)center.Y;
        float halfSize = (float)CanvasCalibrationController.CenterHandleHalfSize;
        canvas.DrawRoundRect(x - halfSize, y - halfSize, halfSize * 2, halfSize * 2, 6, 6, fill);
        canvas.DrawRoundRect(x - halfSize, y - halfSize, halfSize * 2, halfSize * 2, 6, 6, line);
        canvas.DrawLine(x - 10, y, x + 10, y, line); canvas.DrawLine(x, y - 10, x, y + 10, line);
        foreach (int sign in new[] { -1, 1 })
        {
            canvas.DrawLine(x + sign * 10, y, x + sign * 6, y - 4, line); canvas.DrawLine(x + sign * 10, y, x + sign * 6, y + 4, line);
            canvas.DrawLine(x, y + sign * 10, x - 4, y + sign * 6, line); canvas.DrawLine(x, y + sign * 10, x + 4, y + sign * 6, line);
        }
        DrawCanvasOriginMarker(canvas, EditingCanvasView.ToView(settings.Matrix.TransformPoint(default)), _canvasViewViewport, false);
        DrawCanvasOriginMarker(canvas, EditingCanvasView.ToView(settings.Matrix.TransformPoint(settings.PinPoint)), _canvasViewViewport, true);
    }

    private void DrawCanvasSafetyBoundary(SKCanvas canvas)
    {
        var mapping = CanvasMapping.CreateViewing(new SceneDocument { Canvas = CurrentCanvasSettings, Viewport = _canvasViewViewport }, EditingCanvasView);
        var inverse = mapping.ScreenToPlane;
        double normal = Math.Sqrt(inverse.M31 * inverse.M31 + inverse.M32 * inverse.M32);
        if (normal < 1e-15) return;
        using var dash = SKPathEffect.CreateDash([6, 5], 0);
        using var paint = new SKPaint { Color = new SKColor(210, 139, 63, 190), StrokeWidth = 1.5f,
            IsAntialias = true, Style = SKPaintStyle.Stroke, PathEffect = dash };
        var polygon = mapping.SafeScreenPolygon;
        for (int i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i]; var b = polygon[(i + 1) % polygon.Count];
            if (Math.Abs(inverse.Denominator(a) / normal - CanvasProjectionSafety.HorizonMargin * EditingCanvasView.Zoom) > .01 ||
                Math.Abs(inverse.Denominator(b) / normal - CanvasProjectionSafety.HorizonMargin * EditingCanvasView.Zoom) > .01) continue;
            canvas.DrawLine((float)a.X, (float)a.Y, (float)b.X, (float)b.Y, paint);
        }
    }

    internal static void DrawCanvasOriginMarker(SKCanvas canvas, PointD origin, RectD viewport, bool isPin)
    {
        if (!viewport.Contains(origin)) return;
        var color = isPin ? new SKColor(35, 131, 226) : new SKColor(40, 150, 100);
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        if (isPin) canvas.DrawCircle((float)origin.X, (float)origin.Y, 4, paint);
        else
        {
            paint.StrokeWidth = 2;
            canvas.DrawLine((float)origin.X - 6, (float)origin.Y, (float)origin.X + 6, (float)origin.Y, paint);
            canvas.DrawLine((float)origin.X, (float)origin.Y - 6, (float)origin.X, (float)origin.Y + 6, paint);
        }
        using var typeface = SKTypeface.FromFamilyName(L.CurrentLanguage == "zh-CN" ? "Microsoft YaHei UI" : "Segoe UI");
        using var font = new SKFont(typeface, 12);
        string label = L.Get(isPin ? "Canvas.Pin" : "Canvas.OriginMarker");
        float width = font.MeasureText(label) + 12, height = 22;
        float x = (float)Math.Clamp(origin.X + 13, viewport.Left + 2, Math.Max(viewport.Left + 2, viewport.Right - width - 2));
        float y = (float)Math.Clamp(origin.Y + 13, viewport.Top + 2, Math.Max(viewport.Top + 2, viewport.Bottom - height - 2));
        paint.Color = new SKColor(22, 28, 36, 235);
        canvas.DrawRoundRect(x, y, width, height, 5, 5, paint);
        paint.Color = color;
        canvas.DrawText(label, x + 6, y + (height - font.Metrics.Ascent - font.Metrics.Descent) / 2, SKTextAlign.Left, font, paint);
    }

    internal static void DrawFlatCanvasReferenceMarkers(SKCanvas canvas, CanvasSettings settings, CanvasViewTransform view, RectD viewport, PointD referencePin)
    {
        DrawCanvasOriginMarker(canvas, view.ToView(settings.Grid.FlatTranslation), viewport, false);
        DrawCanvasOriginMarker(canvas, view.ToView(referencePin), viewport, true);
    }

    private void DrawCanvasFourPoints(SKCanvas canvas)
    {
        var points=_canvasCalibration.PlacementPreview;
        if(points.Count==0)return;
        using var line=new SKPaint {Color=new(35,131,226),StrokeWidth=2,IsAntialias=true,Style=SKPaintStyle.Stroke};
        using var fill=new SKPaint {Color=SKColors.White,IsAntialias=true};
        IReadOnlyList<PointD> contour=points;
        PointD? previewOrigin=null;
        if(points.Count==4&&CanvasCalibration.TryOrderCorners(points,out var quad))
        {
            contour=quad;
            var projection=CurrentCanvasSettings.Projection;
            if(CanvasCalibration.TryCalibrate(projection,quad,CurrentCanvasViewport,out var preview,out _))
            {
                // The grid is rendered from a detached snapshot on the preview worker.
                // Only the current contour, anchors and origin remain in this UI draw.
                previewOrigin=preview.Matrix.TransformPoint(preview.PinPoint);
                line.StrokeWidth=2;line.Color=new(35,131,226);
            }
        }
        contour = contour.Select(EditingCanvasView.ToView).ToArray();
        if(contour.Count==2)canvas.DrawLine((float)contour[0].X,(float)contour[0].Y,(float)contour[1].X,(float)contour[1].Y,line);
        else if(contour.Count>2)DrawScreenPolygon(canvas,contour,line);
        foreach(var point in points.Select(EditingCanvasView.ToView))
        {canvas.DrawCircle((float)point.X,(float)point.Y,5,fill);canvas.DrawCircle((float)point.X,(float)point.Y,5,line);}
        if(previewOrigin is { } origin)
            DrawCanvasOriginMarker(canvas,EditingCanvasView.ToView(origin),_canvasViewViewport,true);
    }

    private static void DrawScreenPolygon(SKCanvas canvas, IReadOnlyList<PointD> points, SKPaint paint)
    {
        if (points.Count == 0) return;
        using var builder = new SKPathBuilder(); builder.MoveTo((float)points[0].X,(float)points[0].Y);
        foreach (var point in points.Skip(1)) builder.LineTo((float)point.X,(float)point.Y);
        builder.Close(); using var path = builder.Detach(); canvas.DrawPath(path,paint);
    }
}
