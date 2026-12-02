using FloatCanvas.Core;
using FloatCanvas.Rendering;
using FloatCanvas.Windows;
using SkiaSharp;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal sealed partial class DesktopSession
{
    private sealed record EffectRenderRequest(EditorSession Target, SceneDocument Document, long Revision, long EditScopeVersion, WindowSessionRequest Window, PointD ScreenOrigin);
    private EffectRenderRequest BeginEffectRender(EditorSession target) =>
        new(target, target.Document, target.SceneRevision, target.EditScopeVersion, new(_host.EditingSessionVersion, _host.IsEditing, target.Document), _editor.ScreenOrigin);
    private bool CanFinishEffect(EffectRenderRequest request) => !_disposed && !_documentStopped && !_documentExitRequested &&
        !_documentLifetime.IsCancellationRequested && ReferenceEquals(request.Target, Active) &&
        ReferenceEquals(request.Document, request.Target.Document) && request.Revision == request.Target.SceneRevision && request.ScreenOrigin == _editor.ScreenOrigin &&
        request.EditScopeVersion == request.Target.EditScopeVersion &&
        !request.Target.IsTransactionActive && request.Window.IsCurrent(_host.EditingSessionVersion, _host.IsEditing, Active.Document) &&
        (!request.Window.Editing || (_windowCoordinator?.CanContinue(request.Window, Active.Document) == true &&
            (!_host.IsKeyboardIsolationEnabled || _host.IsKeyboardIsolationActive)));
    private bool CanFinishEffectInsertion(EffectRenderRequest request) => CanFinishEffect(request) && request.Target.CanInsertInEditScope;

    private async Task<StampRenderContext?> PrepareStampRenderingAsync(EditorSession session)
    {
        var selection = session.CreateSelectionSnapshot();
        bool hasLiveEffects = SceneRenderer.HasLiveEffects(selection);
        bool hasWindows = SceneEvaluation.Build(selection).Leaves.Any(leaf => leaf.RenderElement.WindowSource is not null);
        using var windowRaster = hasWindows ? FreezeWindowSourceCapture(session) : null;
        Guid resourceId = session.Document.ResourceId;
        using var windowPackage = windowRaster is null ? null : new WindowDocumentPackageCapture(session.Document, ResourceSnapshot(session.Document),
            (address, intent) => windowRaster.RetainFrame(resourceId, address, intent));
        bool preparedWindows = windowPackage is { FrameCount: > 0 };
        var animationTime = _renderer.AnimationTime;
        var request = BeginEffectRender(session);
        _documentBusy=true;
        try
        {
            if (!hasLiveEffects)
            {
                var selectedResources = selection.ReferencedAssets.Select(session.Assets.Get).ToArray();
                bool animated = await Task.Run(() =>
                {
                    using var renderer = new SceneRenderer();
                    return renderer.HasAnimatedImages(selection, ResourceLibrary(selectedResources));
                });
                if (!CanFinishEffect(request)) throw new OperationCanceledException("Stamp render context is no longer current.");
                if (!animated && !preparedWindows) return null;
            }
            SceneDocument snapshot; AssetResource[] resources;
            if (preparedWindows)
            {
                var prepared = await Task.Run(() => windowPackage!.Prepare(_documentLifetime.Token), _documentLifetime.Token);
                if (!CanFinishEffect(request)) throw new OperationCanceledException("Stamp media context is no longer current.");
                snapshot = prepared.Document; resources = prepared.Resources.ToArray();
            }
            else { snapshot = session.Document.Clone(); resources = ResourceSnapshot(snapshot); }
            CapturedDesktop? screenCapture = null;
            if(hasLiveEffects && snapshot.Kind==DocumentKind.LiveOverlay)
            {
                var captured=await CaptureCleanDesktopAsync();
                if (!CanFinishEffect(request))
                {
                    captured.Dispose();
                    throw new OperationCanceledException("Stamp render context is no longer current.");
                }
                screenCapture = captured;
            }
            return new(snapshot,ResourceLibrary(resources), animationTime, screenCapture, request.ScreenOrigin, preparedWindows);
        }
        finally {_documentBusy=false;RequestRender();}
    }
    private Task AddDesktopEffectAsync(RectD region, ImageEffectKind kind, double amount, uint color) =>
        AddDesktopEffectCoreAsync(region, kind, amount, color, CaptureCleanDesktopAsync);

    private async Task AddDesktopEffectCoreAsync(RectD region, ImageEffectKind kind, double amount, uint color,
        Func<Task<CapturedDesktop>> captureDesktop)
    {
        if (kind is not (ImageEffectKind.Blur or ImageEffectKind.Pixelate)) return;
        var target = Active;
        if (!target.CanInsertInEditScope) return;
        var request = BeginEffectRender(target);
        var animationTime = _renderer.AnimationTime;
        if (region.IsEmpty) return;
        var mapping = _editor.CurrentCanvasMapping;
        // Snapshot placement and the tool's layer defaults before the input gesture ends
        // or asynchronous capture yields. The region is already logical screen/s here.
        var billboardDepth = _editor.ActiveBillboardDepthLine;
        bool screenFirst = _editor.UsesScreenBillboardCreation;
        bool constrainAspect = _editor.ConstrainAspect;
        var regionToScreen = screenFirst ? Projective2D.Identity : billboardDepth is { } selectedDepth
            ? Projective2D.FromAffine(Affine2D.Scale(selectedDepth.Scale, selectedDepth.Scale)) : mapping.PlaneToScreen;
        if (!regionToScreen.TryTransformBounds(region, out var projectedRegion) ||
            projectedRegion.Intersect(target.Document.Viewport).IsEmpty) return;
        bool desktopFilter = kind is ImageEffectKind.Pixelate or ImageEffectKind.Blur && target.Document.Kind == DocumentKind.LiveOverlay;
        if (desktopFilter && _host.Capabilities.SupportsCaptureExclusion)
        {
            var effect = new CanvasElement { Kind = kind == ImageEffectKind.Blur ? ElementKind.LiveBlur : ElementKind.LivePixelate, Width = region.Width, Height = region.Height,
                Transform = Affine2D.Translation(region.X, region.Y), ConstrainAspect = constrainAspect, Style = new() { StrokeWidth = 0 },
                Effects = [new ImageEffect { Kind = kind, Amount = amount, Bounds = new(0,0,1,1) }] };
            if (billboardDepth is { } depth && !BillboardGeometry.TryPlaceFromScreen(effect, mapping, depth,
                regionToScreen.Compose(ElementGeometry.LocalToPlane(effect))))
            { UpdateStatus(L.Get("Billboard.InvalidDepth")); return; }
            if (screenFirst)
            {
                if (!BillboardCreationGeometry.TryFromScreenContour(effect, mapping, ElementGeometry.LocalToPlane(effect), out effect, out _))
                { UpdateStatus(L.Get("Billboard.PendingGround")); return; }
            }
            if (!mapping.IsElementSafe(effect)) { UpdateStatus(L.Get("Perspective.InputOutsidePlane")); return; }
            if (!await PrepareLiveEffectAsync(request, effect) || !CanFinishEffectInsertion(request)) return;
            target.Add(effect);
            UpdateStatus(L.Get("Effect.LiveReady"));
            return;
        }
        _documentBusy = true;
        try
        {
            var snapshot = target.CreateCommittedSnapshot(); snapshot.LayerOpacity = 1;
            var resources = ResourceSnapshot(snapshot).ToList();
            using var capture = await captureDesktop();
            if (!CanFinishEffectInsertion(request)) return;
            var selection = new CaptureSelection(CaptureShape.PolygonLasso, CaptureSource.BackgroundAndCanvas,
                projectedRegion, EditorController.Corners(region).Select(regionToScreen.TransformPoint).ToArray(), 0, 0);
            var raster = await Task.Run(() =>
            {
                using var backdrop = CreateScreenBackdrop(capture, request.ScreenOrigin);
                using var renderer = new SceneRenderer { AnimationTime = animationTime, ScreenBackdrop = backdrop };
                return renderer.ExportSelectionPng(snapshot, ResourceLibrary(resources), selection, includeBackground: true);
            }, _documentLifetime.Token);
            if (!CanFinishEffectInsertion(request) || !CanAddCanvasContent()) return;
            target.RequireWritableScope();
            var image = screenFirst || billboardDepth is not null
                ? SnapshotImageCommand.CreateBillboardElement(_assets, raster, mapping, billboardDepth)
                : SnapshotImageCommand.CreateElement(_assets, raster, mapping.PlaneToScreen);
            image.ConstrainAspect = constrainAspect;
            image.Effects = [new ImageEffect { Kind = kind, Amount = amount, Color = color, Bounds = new(0, 0, 1, 1) }];
            if (!mapping.IsElementSafe(image)) { UpdateStatus(L.Get("Perspective.InputOutsidePlane")); return; }
            target.Add(image);
            UpdateStatus(L.Get(desktopFilter ? kind == ImageEffectKind.Blur ? "Effect.LegacyBlurFrozen" : "Effect.LegacyPixelateFrozen" : "Effect.RegionFrozen"));
        }
        finally { _documentBusy = false; }
    }

    private void BeginEyedropper(ColorField field)
    {
        if (_eyedropper is not null) return;
        var cursorHandle = EyedropperCursor.Handle;
        CancelCanvasInteractionForAction();
        _editor.Cancel(); _eyedropper = field;
        _eyedropperSession = Active; _eyedropperEditingVersion = _host.EditingSessionVersion;
        // Color panels are owned windows. Suspend them before hiding their source
        // surfaces, otherwise their owner-visibility handler closes them permanently.
        var visibleWindows = _app.Windows.Cast<System.Windows.Window>().Where(window => window.IsVisible && !WindowRevealGate.IsConcealed(window)).ToArray();
        var openPickers = visibleWindows
            .SelectMany(OpenColorPickers).Append(field).Where(picker => picker.IsPickerOpen).Distinct()
            .OrderBy(picker => ReferenceEquals(picker, field)).ToArray();
        var targets = visibleWindows.Where(window => !ReferenceEquals(window, _toolbar)).ToArray();
        var owner = System.Windows.Window.GetWindow(field);
        if (!TryHidePanelsForCanvas("Eyedropper", targets, () =>
        {
            _eyedropperOwner = owner;
            _eyedropperPickerSuspensions = openPickers.Select(picker => picker.SuspendPicker()).ToArray();
            _eyedropperWindows = targets.Where(window => window.IsVisible).ToArray();
        }))
        {
            EndEyedropper();
            return;
        }
        _host.SetPointerCursor(cursorHandle);
        var cursor = System.Windows.Forms.Cursor.Position;
        _eyedropperPoint = new(cursor.X,cursor.Y);
        _eyedropperTimer ??= new(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        _eyedropperTimer.Tick -= PreviewEyedropper;
        _eyedropperTimer.Tick += PreviewEyedropper;
        _eyedropperTimer.Start();
        RequestRender();
        UpdateStatus(L.Get("Color.SampleHint"));
    }

    private System.Windows.Window[] _eyedropperWindows = [];
    private ColorField.PickerSuspension[] _eyedropperPickerSuspensions = [];
    private EditorSession? _eyedropperSession;
    private long _eyedropperEditingVersion;
    private System.Windows.Window? _eyedropperOwner;
    private System.Windows.Threading.DispatcherTimer? _eyedropperTimer;
    private OverlayPoint _eyedropperPoint;
    private uint? _eyedropperPreview;
    private bool _eyedropperPicked;

    private static IEnumerable<ColorField> OpenColorPickers(System.Windows.DependencyObject root)
    {
        if (root is ColorField { IsPickerOpen: true } field) yield return field;
        foreach (var child in System.Windows.LogicalTreeHelper.GetChildren(root).OfType<System.Windows.DependencyObject>())
            foreach (var picker in OpenColorPickers(child)) yield return picker;
    }

    private bool HandleEyedropperPointer(OverlayPointerEvent pointer)
    {
        if (_eyedropper is not { } field) return false;
        _eyedropperPoint = pointer.Position;
        if (pointer.Kind is OverlayPointerKind.Down or OverlayPointerKind.DoubleClick)
        {
            if (pointer.Button == OverlayMouseButton.Left)
                _ = RunOnUiThreadAsync(() => RunCommandCoreAsync(() => SampleDesktopColorAsync(field, pointer.Position), samplingColor: true));
            else if (pointer.Button == OverlayMouseButton.Right)
                CancelEyedropper(waitForPointerUp: true);
        }
        else if (pointer.Kind == OverlayPointerKind.Cancel || pointer.Kind == OverlayPointerKind.Up && _eyedropperPicked) EndEyedropper();
        RequestRender();
        return true;
    }

    private void PreviewEyedropper(object? sender, EventArgs args)
    {
        if (_eyedropper is null || _documentBusy) return;
        _eyedropperPreview = DesktopPixelSampler.Sample(_eyedropperPoint);
        RequestRender();
    }

    private bool CancelEyedropper(bool waitForPointerUp = false)
    {
        if (_eyedropper is null) return false;
        _eyedropperTimer?.Stop();
        UpdateStatus(L.Get("Color.SampleCancelled"));
        if (waitForPointerUp || _host.CaptureHandle != 0) _eyedropperPicked = true;
        else EndEyedropper();
        return true;
    }

    private void EndEyedropper(bool restore = true)
        => FinishEyedropper(restore, restore);

    private void CancelCanvasInteractionForAction()
    {
        if (_eyedropper is not null) FinishEyedropper(restore: true, restorePickers: false);
        if (_canvasPlacementSession is not null || _canvasGridCalibrationSession is not null ||
            _canvasCalibrationRequested || _canvasCalibration?.IsDragging == true || _canvasGridScale?.IsDragging == true)
            EndCanvasCalibration();
        if (_editor?.HasCaptureGesture == true) _editor.Cancel();
        if (_canvasViewPanLast is not null) CancelCanvasNavigationWithEscape();
        if (_snapshotCaptureRequest is not null || _canvasRectificationRequest is not null) CancelSnapshotCapture("Command");
    }

    private void FinishEyedropper(bool restore, bool restorePickers)
    {
        var field = _eyedropper; _eyedropper = null;
        _eyedropperTimer?.Stop(); _eyedropperPreview = null; _eyedropperPicked = false;
        _host.SetPointerCursor(0);
        var windows = _eyedropperWindows; _eyedropperWindows = [];
        var owner = _eyedropperOwner; _eyedropperOwner = null;
        var pickerSuspensions = _eyedropperPickerSuspensions; _eyedropperPickerSuspensions = [];
        var expected = _eyedropperSession; _eyedropperSession = null;
        bool canRestore = restore && field is not null && !_disposed && _host.IsEditing &&
            _host.EditingSessionVersion == _eyedropperEditingVersion && ReferenceEquals(expected, Active);
        using var transition = _host.BeginInternalWindowTransition();
        try
        {
            if (canRestore)
            {
                foreach (var window in windows)
                {
                    if (!_app.Windows.Cast<System.Windows.Window>().Contains(window)) continue;
                    if (ReferenceEquals(window, _toolOptionsWindow)) _toolOptionsPanel.PrepareForShow();
                    else if(window is InspectorWindow inspector)inspector.PrepareForShow();
                    else if(window is LayersWindow layers)layers.PrepareForShow();
                    SessionWindowCoordinator.Show(window);
                }
                if (restorePickers && owner is { IsVisible: true, IsEnabled: true }) SessionWindowCoordinator.Show(owner,true);
            }
            else if (!_disposed) _windowCoordinator?.RememberPinnedForResume(windows);
        }
        finally { foreach (var suspension in pickerSuspensions) suspension.Complete(canRestore && restorePickers); }
        RequestRender();
    }

    private void DrawEyedropperPreview(SKCanvas canvas)
    {
        if (_eyedropper is null) return;
        var monitor = _host.Monitors.FirstOrDefault(m => m.Bounds.Contains(_eyedropperPoint)) ?? _host.PrimaryMonitor;
        float scale = monitor.DpiX / 96f;
        float width = 126*scale, height = 40*scale;
        float x = (float)Math.Clamp(_eyedropperPoint.X + 20*scale, monitor.Bounds.Left, monitor.Bounds.Right-width);
        float y = (float)Math.Clamp(_eyedropperPoint.Y + 20*scale, monitor.Bounds.Top, monitor.Bounds.Bottom-height);
        using var paint = new SKPaint { IsAntialias = true, Color = new SKColor(35,35,38,245) };
        canvas.DrawRoundRect(x,y,width,height,8*scale,8*scale,paint);
        paint.Color = _eyedropperPreview is { } color ? new SKColor(color) : SKColors.Transparent;
        canvas.DrawCircle(x+20*scale,y+20*scale,11*scale,paint);
        paint.Color=SKColors.White; paint.Style=SKPaintStyle.Stroke; paint.StrokeWidth=scale;
        canvas.DrawCircle(x+20*scale,y+20*scale,11*scale,paint);
        paint.Style=SKPaintStyle.Fill;
        using var font = new SKFont(SKTypeface.Default,12*scale);
        canvas.DrawText(_eyedropperPreview is { } current ? ColorLibrary.ToHtml(current,false) : "…",x+38*scale,y+25*scale,SKTextAlign.Left,font,paint);
    }

    private Task SampleDesktopColorAsync(ColorField field, OverlayPoint position)
    {
        _eyedropperTimer?.Stop();
        try
        {
            // Sample the same displayed pixel as the live bubble. A second capture and
            // export can differ from the screen and unnecessarily reads a whole desktop.
            uint? color = DesktopPixelSampler.Sample(position);
            if (color.HasValue && ReferenceEquals(_eyedropper, field))
            { field.SetUserValue(color.Value); UpdateStatus(L.Get("Color.Sampled")); }
            else UpdateStatus(L.Get("Color.SampleCancelled"));
        }
        // The complete original canvas press must finish before restoring popups;
        // other pointer subscribers still dismiss transient panels on this Down.
        finally { if (ReferenceEquals(_eyedropper, field)) _eyedropperPicked = true; }
        return Task.CompletedTask;
    }
}
