using L = FloatCanvas.Localization.AppText;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FloatCanvas.Core;
using FloatCanvas.Rendering;
using FloatCanvas.Storage;
using FloatCanvas.Windows;
using Wpf = System.Windows;
using Controls = System.Windows.Controls;

namespace FloatCanvas.App;

internal sealed partial class DesktopSession
{
    private const string ObjectClipboardFormat = "FloatCanvas.Objects.v1";
    private const int ClipboardCannotOpen = unchecked((int)0x800401D0);
    private readonly ProjectStore _projectStore = new();
    private readonly RecoveryStore _recoveryStore = new(Path.Combine(ApplicationPaths.ProfileDirectory, "recovery"));
    private WorkspaceRecoveryHistory? _workspaceRecoveryHistory;
    private WorkspaceRecoveryHistory RecoveryHistory { get { var history = _workspaceRecoveryHistory ??= new(_recoveryStore); history.MaximumVersions = _settings.HistoryVersionLimit; return history; } }
    private readonly CaptureService _documentCaptureService = new();
    private readonly CancellationTokenSource _documentLifetime = new();
    private readonly Dictionary<EditorSession, DocumentFileState> _documentFiles = [];
    private DispatcherTimer? _documentRecoveryTimer;
    private Task _documentRecoveryTask = Task.CompletedTask;
    private readonly SemaphoreSlim _documentRecoveryGate = new(1, 1);
    private string? _documentRecoveryFingerprint;
    private DateTime _documentRecoveryLastWriteUtc;
    private bool _documentRecoveryFlushing;
    private string? _documentFrozenCaptureWarning;
    private bool _documentBusyValue, _documentExitRequestedValue, _documentStopped, _documentRecoveryWritesBlocked;
    private bool _documentBusy
    {
        get => _documentBusyValue;
        set { if (_documentBusyValue == value) return; _documentBusyValue = value; UpdateInteractionAvailability(); }
    }
    private bool _documentExitRequested
    {
        get => _documentExitRequestedValue;
        set { if (_documentExitRequestedValue == value) return; _documentExitRequestedValue = value; UpdateInteractionAvailability(); }
    }
    private EditorTool _documentLiveTool = EditorTool.Freehand;
    private bool DocumentOperationBusy => _documentBusy || _documentExitRequested || _canvasCalibration?.IsAwaitingResolution == true;
    private sealed class DocumentFileState { public string? Path; public string? SuggestedSaveAsPath; public string? SavedFingerprint; public long SavedContentVersion = -1; public long SavedMediaVersion; public Guid? SavedPrefabRevision; public ProjectFileVersion? DiskVersion; }
    internal sealed class ClipboardObjects
    {
        public int Version { get; set; } = 1;
        [System.Text.Json.Serialization.JsonRequired, System.Text.Json.Serialization.JsonConverter(typeof(EmbeddedDocumentConverter))]
        public SceneDocument Document { get; set; } = new();
        public Guid? OwnerTransfer { get; set; }
        public List<ClipboardAsset> Assets { get; set; } = [];

        private static readonly JsonSerializerOptions ReadOptions = new() { MaxDepth = 128, AllowDuplicateProperties = false };
        internal static ClipboardObjects Read(string json)
        {
            try
            {
                var objects = JsonSerializer.Deserialize<ClipboardObjects>(json, ReadOptions);
                return objects is { Version: 1, Document: not null, Assets: not null }
                    ? objects : throw new InvalidDataException(L.Get("Clipboard.InvalidVersion"));
            }
            catch (JsonException ex) { throw new InvalidDataException(L.Get("Clipboard.InvalidObjects"), ex); }
        }
    }
    internal sealed class ClipboardAsset
    {
        public string Id { get; set; } = "";
        public string MediaType { get; set; } = "image/png";
        public byte[] Bytes { get; set; } = [];
    }

    private Task InitializeDocumentsAsync(bool recover = false) =>
        RunOnUiThreadAsync(() => InitializeDocumentsCoreAsync(recover));

    private async Task InitializeDocumentsCoreAsync(bool recover)
    {
        PrefabDraftState? pendingPrefabEdit = null;
        _documentBusy = true;
        try
        {
            bool restoredWorkspace = false;
            if (recover)
            {
                RecoveredWorkspace? restored = null;
                try
                {
                    restored = await _recoveryStore.LoadAsync(_documentLifetime.Token);
                    if (restored is not null) ImageImportBudget.ValidateResources(restored.Assets.Resources);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    restored = null;
                    try
                    {
                        string location = await PreserveRecoveryGenerationsAsync();
                        ShowError(L.Get("Recovery.LoadFailedArchived") + location + "\n\n" + ex.Message);
                    }
                    catch (Exception archiveError) when (archiveError is not OperationCanceledException)
                    {
                        ShowError(L.Get("Recovery.LoadFailedPreserved") + ex.Message + "\n" + archiveError.Message);
                    }
                }
                if (restored is not null)
                {
                    MergeAssets(restored.Assets);
                    ForgetAllWindowSourceBindings();
                    _live = new(restored.State.LiveDocument, _assets);
                    _capture = restored.State.CaptureDocument is { } draft ? new(draft, _assets) : null;
                    _captureOrigin = restored.State.CaptureOrigin;
                    pendingPrefabEdit = restored.State.PendingPrefabEdit;
                    _documentRecoveryFingerprint = await Task.Run(() => WorkspaceFingerprint(restored.State), _documentLifetime.Token);
                    restoredWorkspace = true;
                    if (restored.FromBackup)
                    {
                        try
                        {
                            string location = await PreserveRecoveryGenerationsAsync();
                            UpdateStatus(L.Get("Recovery.PreviousLoaded") + location);
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        { ShowError(L.Get("Recovery.PreviousArchiveFailed") + ex.Message); }
                    }
                }
            }
            SynchronizeLiveDisplayLayout();
            _editor.ReplaceSession(_live, _liveOrigin);
            RestorePrefabRecoveryState(pendingPrefabEdit);
            if (EnsureCaptureVisible()) ScheduleRecovery();
            if (!restoredWorkspace)
            {
                FileState(_live).SavedFingerprint = Fingerprint(_live.Document); FileState(_live).SavedContentVersion = _live.ContentVersion;
                var baseline = SnapshotWorkspace();
                RecoveryHistory.BeginFreshWorkspace(baseline);
                _documentRecoveryFingerprint = WorkspaceFingerprint(baseline);
            }
            else { RecoveryHistory.WorkspaceRestored(); await RecoveryHistory.EnterWorkspaceAsync(SnapshotWorkspace(), _documentLifetime.Token); }
            _host.SetEditing(false);
            _toolbar.Hide(); _inspector?.Hide(); RequestRender();
        }
        finally { _documentBusy = false; }
    }
    private async Task<string> PreserveRecoveryGenerationsAsync()
    {
        _documentRecoveryWritesBlocked = true;
        var archived = await _recoveryStore.ArchiveExistingAsync(_documentLifetime.Token);
        _documentRecoveryWritesBlocked = false;
        return archived.Count == 0 ? _recoveryStore.DirectoryPath : Path.GetDirectoryName(archived[0])!;
    }

    private void ScheduleRecovery()
    {
        if (_documentStopped || _documentExitRequested || _documentRecoveryWritesBlocked) return;
        _documentRecoveryTimer ??= CreateRecoveryTimer();
        // Keep the first pending commit's deadline even while further small edits arrive.
        if (!_documentRecoveryTimer.IsEnabled) _documentRecoveryTimer.Start();
    }
    private DispatcherTimer CreateRecoveryTimer()
    {
        // One bounded UI snapshot per deadline must not starve behind continuous render work.
        // Encoding/writing still runs asynchronously in RecoveryStore.
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            await FlushRecoveryFromTimerAsync();
        };
        return timer;
    }
    private async Task FlushRecoveryFromTimerAsync()
    {
        if (_documentRecoveryFlushing) { ScheduleRecovery(); return; }
        // Bound sustained full-package IO, including previous-generation preservation.
        double minimumSeconds = Math.Max(1, _assets.TotalBytes * 4.0 / (32 * 1024 * 1024));
        if ((DateTime.UtcNow - _documentRecoveryLastWriteUtc).TotalSeconds < minimumSeconds) { ScheduleRecovery(); return; }
        _documentRecoveryFlushing = true;
        try { await FlushRecoveryCoreAsync(forceWindowMedia: false); }
        // Disposing a session intentionally cancels in-flight recovery writes. The
        // async timer callback must observe that cancellation before returning to WPF.
        catch (OperationCanceledException) when (_documentLifetime.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OperationCanceledException) { UpdateStatus(L.Get("Recovery.SaveFailed") + ex.Message); }
        finally { _documentRecoveryFlushing = false; }
    }
    private async Task FlushRecoveryAsync() => await FlushRecoveryCoreAsync(forceWindowMedia: true);
    private async Task FlushRecoveryCoreAsync(bool forceWindowMedia)
    {
        _documentRecoveryTimer?.Stop();
        await _documentRecoveryGate.WaitAsync(_documentLifetime.Token);
        try
        {
            await _documentRecoveryTask;
            if (_documentStopped) return;
            if (_documentRecoveryWritesBlocked) await PreserveRecoveryGenerationsAsync();
            PruneDocumentResources();
            // Claim the complete check/write sequence before its first await.
            _documentRecoveryTask = CheckAndWriteRecoveryCoreAsync(forceWindowMedia);
            try { await _documentRecoveryTask; }
            finally { if (_documentRecoveryTask.IsCompleted) _documentRecoveryTask = Task.CompletedTask; }
        }
        finally { _documentRecoveryGate.Release(); }
    }
    private async Task CheckAndWriteRecoveryAsync() => await CheckAndWriteRecoveryCoreAsync(forceWindowMedia: false);
    private async Task CheckAndWriteRecoveryCoreAsync(bool forceWindowMedia)
    {
        var snapshot = SnapshotWorkspace();
        string fingerprint = await Task.Run(() => WorkspaceFingerprint(snapshot), _documentLifetime.Token);
        bool mediaPending = _windowMediaCheckpoint.Pending && (forceWindowMedia || _windowMediaCheckpoint.IsDue(DateTime.UtcNow));
        if (!mediaPending && (fingerprint == _documentRecoveryFingerprint || !await RecoveryHistory.ShouldWriteAsync(snapshot, _documentLifetime.Token))) return;
        await WriteRecoveryCoreAsync(forceWindowMedia);
    }
    private async Task WriteRecoveryAsync() => await WriteRecoveryCoreAsync(forceWindowMedia: false);
    private async Task WriteRecoveryCoreAsync(bool forceWindowMedia)
    {
        await RecoveryHistory.PreserveBeforeFirstWriteAsync(_documentLifetime.Token);
        // The archive can take time. Capture current committed content and resources after it completes.
        var snapshot = SnapshotWorkspace();
        var writeInfo = RecoveryHistory.CreateCurrentInfoWriter(snapshot, FileState(Active).Path);
        var resources = RecoveryResourceSnapshot(snapshot);
        using var captured = CaptureWindowWorkspace(snapshot, resources);
        long mediaGeneration = _windowMediaCheckpoint.Generation;
        var animationTime = _renderer.AnimationTime;
        bool mediaWrite = captured.FrameCount > 0 && _windowMediaCheckpoint.Pending && (forceWindowMedia || _windowMediaCheckpoint.IsDue(DateTime.UtcNow));
        if (!mediaWrite && !await RecoveryHistory.ShouldWriteAsync(snapshot, _documentLifetime.Token)) return;
        string fingerprint = await Task.Run(() => WorkspaceFingerprint(snapshot), _documentLifetime.Token);
        if (fingerprint == _documentRecoveryFingerprint && !mediaWrite)
        {
            if (_windowMediaCheckpoint.Pending && captured.FrameCount == 0) _windowMediaCheckpoint.Saved(mediaGeneration, DateTime.UtcNow);
            return;
        }
        await SaveCapturedRecoverySnapshotAsync(captured, animationTime);
        _documentRecoveryLastWriteUtc = DateTime.UtcNow;
        await Task.Run(writeInfo, _documentLifetime.Token);
        _documentRecoveryFingerprint = fingerprint;
        _windowMediaCheckpoint.Saved(mediaGeneration, DateTime.UtcNow); EnsureWindowMediaTimer();
        RecoveryHistory.WorkspaceSaved();
    }

    private AssetResource[] RecoveryResourceSnapshot(WorkspaceState snapshot) =>
        WindowSourcePersistence.Documents(snapshot).SelectMany(document => document.ReferencedAssets)
            .Distinct(StringComparer.Ordinal).Select(_assets.Get).ToArray();

    private Task SaveRecoverySnapshotAsync(WorkspaceState snapshot, AssetResource[]? capturedResources = null, TimeSpan? capturedTime = null)
    {
        var captured = CaptureWindowWorkspace(snapshot, capturedResources ?? RecoveryResourceSnapshot(snapshot));
        return SaveOwnedCapturedRecoverySnapshotAsync(captured, capturedTime ?? _renderer.AnimationTime);
    }
    private async Task SaveOwnedCapturedRecoverySnapshotAsync(WindowWorkspacePackageCapture captured, TimeSpan animationTime)
    {
        using (captured) await SaveCapturedRecoverySnapshotAsync(captured, animationTime);
    }
    private Task SaveCapturedRecoverySnapshotAsync(WindowWorkspacePackageCapture captured, TimeSpan animationTime)
    {
        var token = _documentLifetime.Token;
        return Task.Run(async () =>
        {
            var prepared = captured.Prepare(token); var snapshot = prepared.State;
            var assets = ResourceLibrary(prepared.Resources);
            byte[]? preview;
            try { preview = WorkspacePreview.Render(snapshot.LiveDocument, assets, animationTime); }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException or IOException or InvalidDataException or OverflowException)
            { preview = null; }
            await _recoveryStore.SaveWithPreviewAsync(snapshot, assets, preview, token).ConfigureAwait(false);
        }, token);
    }

    private async Task RestoreWorkspaceHistoryAsync()
    {
        if (DocumentOperationBusy || _windowCoordinator is not { } coordinator) return;
        if (!await CompletePrefabEditingBeforeDocumentChangeAsync()) return;
        _welcomeManual = false;
        _welcomeWindow?.Close();
        _inspector?.CompletePendingEdit();
        var request = new WindowSessionRequest(_host.EditingSessionVersion, _host.IsEditing, _live.Document);
        CloseImageDrop();
        _documentBusy = true;
        _documentRecoveryTimer?.Stop();
        try
        {
            _editor.Cancel();
            _documentRecoveryTimer?.Stop();
            await _documentRecoveryTask;
            if (!coordinator.CanContinue(request, _live.Document)) return;
            var selected = ChooseRecoveryWorkspace();
            if (selected is null) return;
            // Read fully before replacing or writing either workspace.
            var restored = await RecoveryHistory.LoadAsync(selected, _documentLifetime.Token);
            if (!coordinator.CanContinue(request, _live.Document)) return;
            if (restored is null) { UpdateStatus(L.Get("Recovery.NoHistory")); return; }
            if (FileState(_live).Path is not null &&
                !await ConfirmReplaceAsync(_live, L.Get("Project.ReplaceLive"))) return;
            if (!coordinator.CanContinue(request, _live.Document)) return;
            if (_capture is { } currentCapture && FileState(currentCapture).Path is not null &&
                !await ConfirmReplaceAsync(currentCapture, L.Get("Project.ReplaceCapture"))) return;
            if (!coordinator.CanContinue(request, _live.Document)) return;
            await FlushRecoveryAsync();
            await ArchiveWorkspaceAsync();
            if (!coordinator.CanContinue(request, _live.Document)) return;
            FinishInlineText();
            ImageImportBudget.ValidateResources(restored.Assets.Resources);
            MergeAssets(restored.Assets);
            ForgetAllWindowSourceBindings();
            _documentFiles.Clear();
            _live = new(restored.State.LiveDocument, _assets);
            _capture = restored.State.CaptureDocument is { } capture ? new(capture, _assets) : null;
            BindCanvasIdentity(_live, $"history:{Path.GetFullPath(selected.DirectoryPath).ToUpperInvariant()}#{CanvasDocumentIdentity(_live)}", copyViews: true, overwriteViews: false);
            if (_capture is not null) BindCanvasIdentity(_capture, $"history:{Path.GetFullPath(selected.DirectoryPath).ToUpperInvariant()}#{CanvasDocumentIdentity(_capture)}", copyViews: true, overwriteViews: false);
            _captureOrigin = restored.State.CaptureOrigin;
            _documentFrozenCaptureWarning = null;
            SynchronizeLiveDisplayLayout();
            _editor.ReplaceSession(_live, _liveOrigin);
            RestorePrefabRecoveryState(restored.State.PendingPrefabEdit);
            SwitchToolState(_documentLiveTool);
            RecoveryHistory.WorkspaceRestored();
            var restoredWorkspace = SnapshotWorkspace();
            _documentRecoveryFingerprint = null;
            OnMonitorsChanged();
            // The chosen history entry becomes the current editable workspace.
            // Restore interaction first; history hashing and the confirming recovery
            // write must not keep the global document-busy gate closed.
            _host.SetVisible(true);
            _documentBusy = false;
            // Replacing the live workspace is independent of whether a transient
            // input-acquisition failure leaves interaction in pass-through mode.
            _ = CompleteRestoredHistoryPersistenceAsync(restoredWorkspace, _live);
            if (!SetEditing(true)) return;
            _windowCoordinator?.ReconcileInteractionSurface();
            RaiseVisibleToolWindows();
            RequestRender();
            UpdateStatus(L.Get(_host.IsEditing ? "Recovery.RestoredEditing" : "Recovery.RestoredPassThrough"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            string message = L.Get("Recovery.RestoreFailed") + ex.Message;
            if (coordinator.CanContinue(request, _live.Document)) ShowError(message);
            else UpdateStatus(message);
        }
        finally { _documentBusy = false; PruneDocumentResources(); ScheduleRecovery(); }
    }

    private async Task CompleteRestoredHistoryPersistenceAsync(WorkspaceState restoredWorkspace, EditorSession restoredOwner)
    {
        try
        {
            await RecoveryHistory.EnterWorkspaceAsync(restoredWorkspace, _documentLifetime.Token);
            if (_documentStopped || !ReferenceEquals(_live, restoredOwner)) return;
            await FlushRecoveryAsync();
        }
        catch (OperationCanceledException) when (_documentLifetime.IsCancellationRequested) { }
        catch (Exception error)
        {
            _diagnostics.Write("Recovery.HistoryRestorePersistenceFailed", exception: error);
            UpdateStatus(L.Get("Recovery.SaveFailed") + error.Message);
        }
        finally { ScheduleRecovery(); }
    }

    private WorkspaceRecoveryEntry? ChooseRecoveryWorkspace()
    {
        bool regular = !_host.IsEditing;
        var dialog = new WorkspaceHistoryWindow(RecoveryHistory, regular: regular) { Owner = regular ? _welcomeWindow : _toolbar };
        ConfigureAppWindow(dialog, true, regular);
        return SessionWindowCoordinator.ShowModal(dialog) == true ? dialog.SelectedEntry : null;
    }
    private async Task RequestExitAsync()
    {
        if (_documentExitRequested || _documentBusy)
        {
            LogExitStage("Request.Rejected", _documentExitRequested ? "AlreadyRequested" : "DocumentBusy");
            return;
        }
        LogExitStage("Request.Prepare.Begin");
        if (!await CompletePrefabEditingBeforeDocumentChangeAsync()) return;
        CloseImageDrop();
        _inspector?.CompletePendingEdit();
        _documentExitRequested = true; _editor.Cancel();
        try
        {
            LogExitStage("ToolState.Flush.Begin");
            FlushToolState(commitDraft: true);
            LogExitStage("Documents.Confirm.Begin");
            // Unbound workspaces are retained by recovery/history below, without a Save As prompt.
            if (!await ConfirmLeaveWorkspaceAsync(requireFileBinding: true))
            {
                LogExitStage("Cancelled", "UserDeclined");
                _documentExitRequested = false; ScheduleRecovery(); return;
            }
            LogExitStage("Recovery.Flush.Begin");
            await FlushRecoveryAsync();
            LogExitStage("Recovery.Flush.Complete");
            LogExitStage("Workspace.Archive.Begin");
            await ArchiveWorkspaceAsync();
            LogExitStage("Workspace.Archive.Complete");
            LogExitStage("Shutdown.Requested");
            _app.Shutdown();
            LogExitStage("Shutdown.Scheduled");
        }
        catch (Exception ex)
        {
            LogExitStage("Failed", exception: ex);
            _documentExitRequested = false;
            ShowError(L.Get("Recovery.ExitSaveFailed") + ex.Message);
        }
    }
    private void StopDocumentTimers()
    {
        CancelSnapshotCapture("Shutdown");
        _documentStopped = true; _documentRecoveryTimer?.Stop();
        _documentLifetime.Cancel(); _documentCaptureService.Dispose();
    }
    private WorkspaceState SnapshotWorkspace()
    {
        var snapshot = new WorkspaceState { LiveDocument = _live.CreateCommittedSnapshot(), CaptureDocument = _capture?.CreateCommittedSnapshot(), CaptureOrigin = _captureOrigin };
        AddPrefabRecoveryState(snapshot); return snapshot;
    }
    private static string Fingerprint(SceneDocument document) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(AuthoredSceneContent.CreateProjection(document))));
    private static string WorkspaceFingerprint(WorkspaceState workspace) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(WindowSourcePersistence.AuthoredProjection(workspace))));
    private DocumentFileState FileState(EditorSession session)
    {
        if (!_documentFiles.TryGetValue(session, out var state)) _documentFiles.Add(session, state = new());
        return state;
    }
    private bool IsDirty(EditorSession session) => FileState(session).SavedContentVersion != session.ContentVersion || session.HasPendingChanges;
    private void PruneDocumentResources()
    {
        if (_documentBusy || _live.IsTransactionActive || _capture?.IsTransactionActive == true) return;
        // Save/export workers capture immutable AssetResource references before dispatching.
        // Removing a library entry cannot invalidate a snapshot already owned by those workers.
        _assets.Prune(_live.ReferencedAssetsIncludingHistory().Concat(_capture?.ReferencedAssetsIncludingHistory() ?? []).Concat(PrefabRetainedAssetIds()));
        foreach (var session in _documentFiles.Keys.Where(s => !ReferenceEquals(s, _live) && !ReferenceEquals(s, _capture) && !IsPrefabRetainedSession(s)).ToArray())
            _documentFiles.Remove(session);
    }
    private void MergeAssets(AssetLibrary source)
    {
        foreach (var resource in source.Resources)
            if (!_assets.TryGet(resource.Id, out _)) _assets.Add(resource);
    }
    private AssetResource[] ResourceSnapshot(SceneDocument document) => document.ReferencedAssets.Select(_assets.Get).ToArray();
    private static AssetLibrary ResourceLibrary(IEnumerable<AssetResource> resources)
    {
        var assets = new AssetLibrary();
        foreach (var resource in resources) assets.Add(resource);
        return assets;
    }

    private Task OpenProjectAsync() => OpenProjectPathAsync(null);

    private Task OpenProjectPathAsync(string? projectPath) => OpenProjectPathCoreAsync(projectPath, _host.IsEditing);

    private async Task OpenProjectPathCoreAsync(string? projectPath, bool enterEditing)
    {
        if (DocumentOperationBusy) return;
        EditorSession? openedPrefabOwner = null;
        _inspector?.CompletePendingEdit();
        CloseImageDrop();
        _documentBusy = true;
        try
        {
            if (projectPath is null)
            {
                var dialog = new Microsoft.Win32.OpenFileDialog { Title = WindowTitles.Format(L.Get("Project.OpenTitle"), !_host.IsEditing), Filter = L.Get("Project.OpenFilter"), CheckFileExists = true };
                if (SessionWindowCoordinator.ShowNativeModal(_toolbar, () => dialog.ShowDialog(_toolbar)) != true) return;
                projectPath = dialog.FileName;
            }
            projectPath = ProjectLaunchRequest.NormalizePath(projectPath);
            if (string.Equals(Path.GetExtension(projectPath), ".floatprefab", StringComparison.OrdinalIgnoreCase))
            {
                FinishInlineText(); _editor.Cancel(); long importFocus = _host.ForegroundLossVersion;
                if (!await ImportPrefabFileAsync(linked: false, selectedPath: projectPath)) return;
                RevealCanvasAfterAction();
                if (enterEditing && importFocus == _host.ForegroundLossVersion) SetEditing(true);
                RequestRender(); return;
            }
            // A prefab is inserted into the current editing context. Only a full
            // project replaces that context and asks to finish pending subprojects.
            var openingOwner = Active; long openingRevision = openingOwner.PreviewRevision;
            var loaded = await _projectStore.LoadAsync(projectPath, _documentLifetime.Token);
            NormalizePrefabLinkPaths(loaded.Document, projectPath);
            if (!ReferenceEquals(Active, openingOwner) || openingOwner.PreviewRevision != openingRevision)
            { UpdateStatus(L.Get("Project.OpenChanged")); return; }
            var resolution = ChooseCanvasResolution(loaded.Document);
            if (resolution == CanvasResolutionChoice.Cancel) return;
            var openDocument = loaded.Document;
            if (resolution == CanvasResolutionChoice.Convert)
            {
                var target = ConversionTargetScreen;
                openDocument = await Task.Run(() => CanvasResolutionConversion.Prepare(loaded.Document, target).Document, _documentLifetime.Token);
                SceneValidation.Validate(openDocument);
                if (ConversionTargetScreen != target) { UpdateStatus(L.Get("Project.OpenChanged")); return; }
            }
            if (!ReferenceEquals(Active, openingOwner) || openingOwner.PreviewRevision != openingRevision)
            { UpdateStatus(L.Get("Project.OpenChanged")); return; }
            if (!await CompletePrefabEditingBeforeDocumentChangeAsync()) return;
            _editor.Cancel(); var previous = Active;
            if (!await ConfirmReplaceAsync(previous, L.Get("Project.ReplaceCurrent"))) return;
            long previousContent = previous.PreviewRevision;
            long focusVersion = _host.ForegroundLossVersion;
            if (loaded.FileVersion != await ProjectFileVersion.ReadAsync(projectPath, _documentLifetime.Token))
            { UpdateStatus(L.Get("Project.OpenChanged")); return; }
            if (!ReferenceEquals(Active, previous) || previous.PreviewRevision != previousContent)
            { UpdateStatus(L.Get("Project.OpenChanged")); return; }
            ImageImportBudget.ValidateResources(loaded.Assets.Resources);
            MergeAssets(loaded.Assets);
            var session = new EditorSession(openDocument, _assets);
            if (openDocument.Kind == DocumentKind.FrozenCapture)
            {
                if (_capture is not null && !ReferenceEquals(previous, _capture) && !await ConfirmReplaceAsync(_capture, L.Get("Project.ReplaceCapture"))) return;
                await FlushRecoveryAsync(); await ArchiveWorkspaceAsync();
                if (ReferenceEquals(previous, _live)) _documentLiveTool = _editor.Tool;
                if (_capture is not null) { ForgetWindowSourceBindings(_capture); _documentFiles.Remove(_capture); }
                _capture = session; _captureOrigin = CenteredOrigin(openDocument.Viewport);
                BindCanvasIdentity(session, CanvasFileNamespace(session, projectPath), copyViews: false);
                _documentFrozenCaptureWarning = null;
                _editor.ReplaceSession(session, _captureOrigin);
            }
            else
            {
                if (!ReferenceEquals(previous, _live) && !await ConfirmReplaceAsync(_live, L.Get("Project.ReplaceLive"))) return;
                await FlushRecoveryAsync(); await ArchiveWorkspaceAsync();
                ForgetWindowSourceBindings(_live);
                _documentFiles.Remove(_live);
                _live = session; SynchronizeLiveDisplayLayout();
                BindCanvasIdentity(session, resolution == CanvasResolutionChoice.Convert ? $"workspace:{CanvasDocumentIdentity(session)}" : CanvasFileNamespace(session, projectPath), copyViews: false);
                _editor.ReplaceSession(session, _liveOrigin); SwitchToolState(_documentLiveTool);
                OnMonitorsChanged();
            }
            var openedSnapshot = session.Document.Clone();
            string openedFingerprint = await Task.Run(() => Fingerprint(openedSnapshot), _documentLifetime.Token);
            _documentFiles[session] = resolution == CanvasResolutionChoice.Convert ? new() { SuggestedSaveAsPath = ConvertedSuggestedPath(projectPath) } :
                new() { Path = projectPath, SavedFingerprint = openedFingerprint, SavedContentVersion = session.ContentVersion, DiskVersion = loaded.FileVersion };
            openedPrefabOwner = session;
            RecoveryHistory.WorkspaceRestored();
            await RecoveryHistory.EnterWorkspaceAsync(SnapshotWorkspace(), _documentLifetime.Token);
            _documentRecoveryFingerprint = null;
            _host.SetVisible(true);
            UpdateHiddenCanvasState();
            bool editing = _host.IsEditing;
            bool focusLost = focusVersion != _host.ForegroundLossVersion;
            if (enterEditing)
            {
                if (focusLost)
                { SetEditing(false); editing = false; }
                else editing = SetEditing(true);
            }
            ScheduleRecovery();
            if (resolution == CanvasResolutionChoice.Convert) UpdateStatus(L.Get("Canvas.ConvertedWorkingCopy"));
            else if (editing) UpdateStatus(L.Get("Project.OpenedPrefix") + Path.GetFileName(projectPath));
            else if (!enterEditing || focusLost) UpdateStatus(L.Get("Project.OpenedPassThrough"));
            RequestRender();
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { ShowError(L.Get("Project.OpenFailed") + ex.Message); }
        finally
        {
            _documentBusy = false; PruneDocumentResources(); ScheduleRecovery();
            if (openedPrefabOwner is not null) _ = CheckOpenedPrefabLinksAsync(openedPrefabOwner);
        }
    }
    private async Task SaveProjectAsync(bool saveAs = false)
    {
        if (DocumentOperationBusy) return;
        if (await TryHandlePrefabSaveAsync(saveAs)) return;
        _inspector?.CompletePendingEdit();
        _editor.Cancel(); _documentBusy = true;
        try { await SaveSessionAsync(Active, saveAs); }
        catch (Exception ex) when (ex is not OperationCanceledException) { ShowError(L.Get("Project.SaveFailed") + ex.Message); }
        finally { _documentBusy = false; PruneDocumentResources(); ScheduleRecovery(); }
    }
    private async Task<bool> SaveSessionAsync(EditorSession session, bool saveAs)
    {
        var state = FileState(session); string? path = state.Path;
        if (saveAs || path is null)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = WindowTitles.Format(L.Get("Project.SaveTitle"), !_host.IsEditing), Filter = L.Get("Project.Filter"), DefaultExt = ".floatcanvas", AddExtension = true,
                FileName = path is null ? state.SuggestedSaveAsPath ?? L.Get("Project.FilePrefix") + DateTime.Now.ToString("yyyyMMdd-HHmmss") : Path.GetFileName(path)
            };
            if (SessionWindowCoordinator.ShowNativeModal(_toolbar, () => dialog.ShowDialog(_toolbar)) != true) return false;
            path = dialog.FileName;
        }
        long savedContentVersion = session.ContentVersion;
        var snapshot = session.Document.Clone();
        long savedMediaVersion = _windowMediaCheckpoint.ForOwner(session);
        using var captured = CaptureWindowPackage(session, snapshot);
        string fingerprint = await Task.Run(() => Fingerprint(snapshot), _documentLifetime.Token);
        var prepared = await Task.Run(() => captured.Prepare(_documentLifetime.Token), _documentLifetime.Token);
        snapshot = prepared.Document;
        RebasePrefabLinksForSave(snapshot, state.Path, path);
        var resources = ResourceLibrary(prepared.Resources);
        var diskVersion = !saveAs && string.Equals(path, state.Path, StringComparison.OrdinalIgnoreCase) ? state.DiskVersion : await ProjectFileVersion.ReadAsync(path, _documentLifetime.Token);
        ProjectFileVersion writtenVersion;
        UpdateStatus(L.Format("Storage.SavingProject", Path.GetFileName(path), FileLeaseTimeoutException.WaitLimit.TotalSeconds));
        try { writtenVersion = await _projectStore.SaveVersionedAsync(path, snapshot, resources, _documentLifetime.Token, diskVersion); }
        catch (FileLeaseTimeoutException ex)
        {
            var choice = AppDialog.Show(_toolbar, ex.Message, L.Get("App.Name"), MessageBoxButton.YesNo,
                MessageBoxImage.Warning, "Project.SaveCopy", "Project.KeepCurrent");
            return choice == MessageBoxResult.Yes && await SaveSessionAsync(session, true);
        }
        catch (ProjectFileConflictException ex)
        {
            var answer = AppDialog.Show(_toolbar, ex.Message + "\n" + L.Get("Project.SaveConflictChoice"), L.Get("App.Name"), MessageBoxButton.YesNo, MessageBoxImage.Warning, "Project.SaveCopy", "Project.KeepCurrent");
            return answer == MessageBoxResult.Yes && await SaveSessionAsync(session, true);
        }
        state.DiskVersion = writtenVersion;
        BindCanvasIdentity(session, CanvasFileNamespace(session, path), copyViews: true);
        state.Path = path; state.SavedFingerprint = fingerprint; state.SavedContentVersion = savedContentVersion;
        state.SavedMediaVersion = savedMediaVersion;
        await OnPrefabSourceSavedAsync(path);
        RefreshBoundFileIndicator();
        UpdateStatus(L.Get("Project.SavedPrefix") + Path.GetFileName(path)); return true;
    }
    private async Task<bool> ConfirmReplaceAsync(EditorSession session, string description)
    {
        if (!IsDirty(session)) return true;
        var result = AppDialog.Show(_toolbar, description + L.Get("Project.ReplaceQuestion"), L.Get("App.Name"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return result == MessageBoxResult.No || result == MessageBoxResult.Yes && await SaveSessionAsync(session, false);
    }

    private async Task ExportAsync(bool transparent = false)
    {
        if (DocumentOperationBusy) return;
        _inspector?.CompletePendingEdit();
        _editor.Cancel(); var session = Active;
        using var windowRaster = FreezeWindowSourceCapture(session);
        var snapshot = session.Document.Clone(); var resources = ResourceSnapshot(snapshot).ToList();
        var animationTime = _renderer.AnimationTime;
        var screenOrigin = _editor.ScreenOrigin;
        _documentBusy = true;
        try
        {
            // The native picker releases editing input and restores it asynchronously.
            // Freeze the desktop with the scene while the original input lease is still valid.
            string? captureWarning = snapshot.Kind == DocumentKind.FrozenCapture ? _documentFrozenCaptureWarning : null;
            CapturedDesktop? screenCapture = null;
            if ((!transparent || SceneRenderer.HasLiveEffects(snapshot)) && snapshot.Kind == DocumentKind.LiveOverlay)
            {
                var capture = await CaptureCleanDesktopAsync();
                captureWarning = CaptureWarning(capture);
                screenCapture = capture;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = WindowTitles.Format(L.Get(transparent ? "Export.TransparentTitle" : "Export.CompositeTitle"), !_host.IsEditing),
                Filter = transparent ? L.Get("Export.PngFilter") : L.Get("Export.ImageFilter"),
                DefaultExt = ".png", AddExtension = true, FileName = L.Get("Project.FilePrefix") + DateTime.Now.ToString("yyyyMMdd-HHmmss")
            };
            if (SessionWindowCoordinator.ShowNativeModal(_toolbar, () => dialog.ShowDialog(_toolbar)) != true) return;
            bool jpeg = !transparent && Path.GetExtension(dialog.FileName).ToLowerInvariant() is ".jpg" or ".jpeg";
            byte[] result = await Task.Run(() =>
            {
                using var backdrop = CreateScreenBackdrop(screenCapture, screenOrigin);
                var assets = ResourceLibrary(resources); using var renderer = new SceneRenderer { AnimationTime = animationTime, ScreenBackdrop = backdrop };
                windowRaster?.ApplyTo(renderer);
                return jpeg ? renderer.ExportJpeg(snapshot, assets) : renderer.ExportPng(snapshot, assets, transparent);
            }, _documentLifetime.Token);
            await WriteExportAsync(dialog.FileName, result, _documentLifetime.Token);
            UpdateStatus(WithCaptureWarning(L.Get("Export.SavedPrefix") + Path.GetFileName(dialog.FileName), transparent ? null : captureWarning));
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { ShowError(L.Get("Export.Failed") + ex.Message); }
        finally { _documentBusy = false; PruneDocumentResources(); RequestRender(); }
    }
    private static async Task WriteExportAsync(string path, byte[] bytes, CancellationToken token)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { await File.WriteAllBytesAsync(temporary, bytes, token); token.ThrowIfCancellationRequested(); File.Move(temporary, path, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private void CopySelection() => _ = CopySelectionAsync();
    private async Task CopySelectionAsync(bool cut = false)
    {
        if (DocumentOperationBusy) return;
        _editor.Cancel(); var session = Active;
        if (cut && (session.IsReadOnly || session.Selection.Count == 0)) return;
        var cutSelection = session.Selection.ToArray();
        long cutRevision = session.SceneRevision;
        using var windowRaster = FreezeWindowSourceCapture(session);
        var selected = ObjectClipboardCommand.CreateSnapshot(session);
        bool objects = selected.Elements.Count > 0 || selected.Groups.Count > 0 || selected.Instances.Count > 0;
        Guid? ownerTransfer = null;
        var snapshot = objects ? ObjectClipboardCommand.CreateRasterSnapshot(session, selected) : session.Document.Clone();
        if (!objects) snapshot.Canvas.Grid.Visible = false;
        var resources = ResourceSnapshot(snapshot).ToList();
        var effectContext = objects && SceneRenderer.HasLiveEffects(snapshot) ? session.Document.Clone() : null;
        var rasterResources = effectContext is null ? resources.ToList() : ResourceSnapshot(effectContext).ToList();
        var animationTime = _renderer.AnimationTime;
        var screenOrigin = _editor.ScreenOrigin;
        using var selectedWindowFrames = objects ? CaptureWindowPackage(session, selected, resources) : null;
        using var contextWindowFrames = effectContext is null ? null : CaptureWindowPackage(session, effectContext, rasterResources);
        Exception? failure = null;
        _documentBusy = true;
        try
        {
            if (selectedWindowFrames is not null)
            {
                var prepared = await Task.Run(() => selectedWindowFrames.Prepare(_documentLifetime.Token), _documentLifetime.Token);
                selected = prepared.Document; resources = prepared.Resources.ToList();
                ownerTransfer = ObjectClipboardCommand.RegisterTransfer(session, selected);
                snapshot = ObjectClipboardCommand.CreateRasterSnapshot(session, selected);
                rasterResources = resources.ToList();
                if (contextWindowFrames is not null)
                {
                    var context = await Task.Run(() => contextWindowFrames.Prepare(_documentLifetime.Token), _documentLifetime.Token);
                    effectContext = context.Document;
                    rasterResources = context.Resources.Concat(resources).DistinctBy(resource => resource.Id).ToList();
                }
            }
            string? captureWarning = !objects && snapshot.Kind == DocumentKind.FrozenCapture ? _documentFrozenCaptureWarning : null;
            CapturedDesktop? screenCapture = null;
            if ((!objects || SceneRenderer.HasLiveEffects(snapshot)) &&
                (effectContext?.Kind ?? snapshot.Kind) == DocumentKind.LiveOverlay)
            {
                var capture = await CaptureCleanDesktopAsync();
                captureWarning = CaptureWarning(capture);
                screenCapture = capture;
            }
            var encoded = await Task.Run(() =>
            {
                if (effectContext is not null) effectContext.Canvas.Grid.Visible = false;
                using var backdrop = CreateScreenBackdrop(screenCapture, screenOrigin);
                var assets = ResourceLibrary(rasterResources); using var renderer = new SceneRenderer { LiveEffectContext = effectContext, AnimationTime = animationTime, ScreenBackdrop = backdrop };
                windowRaster?.ApplyTo(renderer);
                byte[] png = renderer.ExportPng(snapshot, assets, objects, useAuthoredFrame: false);
                string? internalObjects = objects ? JsonSerializer.Serialize(new ClipboardObjects
                {
                    Document = selected, OwnerTransfer = ownerTransfer, Assets = resources.Select(r => new ClipboardAsset { Id = r.Id, MediaType = r.MediaType, Bytes = r.Data.ToArray() }).ToList()
                }) : null;
                return (png, internalObjects);
            }, _documentLifetime.Token);
            var data = PngClipboardData(encoded.png);
            if (encoded.internalObjects is not null) data.SetData(ObjectClipboardFormat, encoded.internalObjects);
            Wpf.Clipboard.SetDataObject(data, copy: true);
            if (!cut && objects && ReferenceEquals(session, Active)) RevealCanvasAfterAction();
            if (cut && objects && ReferenceEquals(Active, session) && session.SceneRevision == cutRevision &&
                session.Selection.SetEquals(cutSelection)) session.DeleteSelection();
            UpdateStatus(WithCaptureWarning(objects ? L.Get("Clipboard.CopiedObjects") : L.Get("Clipboard.CopiedImage"), captureWarning));
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { failure = ex; }
        finally { _documentBusy = false; PruneDocumentResources(); ScheduleRecovery(); }
        if (failure is not null)
        {
            _diagnostics.Write("Clipboard.CopyFailed", new { Cut = cut, failure.HResult }, exception: failure);
            UpdateStatus(failure.HResult == ClipboardCannotOpen ? L.Get("Clipboard.Busy") :
                L.Get("Clipboard.CopyFailed").TrimEnd() + " " + failure.Message);
        }
    }

    private async Task PasteAsync()
    {
        if (!CanAddCanvasContent()) return;
        if (DocumentOperationBusy) return;
        _editor.Cancel(); var target = Active;
        long editScopeVersion = target.EditScopeVersion;
        long placementVersion = _editor.PlacementContextVersion;
        double imageOpacity = ImageInsertionOpacity();
        var projection = _editor.CurrentCanvasMapping.PlaneToScreen;
        _documentBusy = true;
        try
        {
            var data = Wpf.Clipboard.GetDataObject();
            if (data is null) { UpdateStatus(L.Get("Clipboard.Empty")); return; }
            if (data.GetDataPresent(ObjectClipboardFormat))
            {
                string? json = data.GetData(ObjectClipboardFormat) as string;
                if (json is null || json.Length > ImageImportBudget.MaximumBatchBytes) throw new InvalidDataException(L.Get("Clipboard.InvalidObjects"));
                var payload = await Task.Run(() =>
                {
                    var objects = ClipboardObjects.Read(json);
                    if (objects.Assets.Count > ImageImportBudget.MaximumFiles) throw new InvalidDataException(L.Get("Images.ImportCapacityExceeded"));
                    ImageImportBudget.RequireBytes(objects.Assets.Sum(a => a.Bytes?.LongLength ?? 0), ImageImportBudget.MaximumBatchBytes);
                    var assets = new AssetLibrary();
                    foreach (var asset in objects.Assets)
                        if (asset.Bytes is null || assets.Add(asset.Bytes, asset.MediaType) != asset.Id) throw new InvalidDataException(L.Get("Clipboard.InvalidAsset"));
                    ImageImportBudget.ValidateImportBatch(assets.Resources);
                    foreach (string id in objects.Document.ReferencedAssets) _ = assets.Get(id);
                    return (objects.Document, assets, objects.OwnerTransfer);
                }, _documentLifetime.Token);
                if (!ReferenceEquals(Active, target) || target.EditScopeVersion != editScopeVersion || _editor.PlacementContextVersion != placementVersion || _editor.CurrentCanvasMapping.PlaneToScreen != projection || !CanAddCanvasContent()) return;
                ObjectClipboardCommand.Insert(target, payload.Document, payload.assets, VisibleDocumentArea(), payload.OwnerTransfer);
                SwitchToolState(EditorTool.Select); return;
            }
            // Prefer original copied files over a static bitmap preview when both exist.
            if (data.GetDataPresent(Wpf.DataFormats.FileDrop) && data.GetData(Wpf.DataFormats.FileDrop) is string[] paths)
            {
                _documentBusy = false; await ImportImagesAsync(paths); return;
            }
            byte[]? bytes = await ReadClipboardImageAsync(data, _documentLifetime.Token);
            if (bytes is not null)
            {
                var normalized = await Task.Run(() => AssetImport.Normalize(bytes), _documentLifetime.Token);
                if (ReferenceEquals(Active, target) && target.EditScopeVersion == editScopeVersion && _editor.PlacementContextVersion == placementVersion && _editor.CurrentCanvasMapping.PlaneToScreen == projection && CanAddCanvasContent())
                { if (!InsertImages(target, [normalized], false, imageOpacity)) SwitchToolState(EditorTool.Select); }
            }
            else UpdateStatus(L.Get("Clipboard.Empty"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { ShowError(L.Get("Clipboard.PasteFailed") + ex.Message); }
        finally { _documentBusy = false; PruneDocumentResources(); ScheduleRecovery(); }
    }
    internal static byte[]? ReadClipboardImage(Wpf.IDataObject data)
    {
        foreach (string format in new[] { "GIF", "image/gif", "WebP", "WEBP", "image/webp" })
        {
            if (!data.GetDataPresent(format, autoConvert: false)) continue;
            object? value = data.GetData(format, autoConvert: false);
            byte[]? encoded = value as byte[];
            if (value is Stream stream)
            {
                encoded = ImageImportBudget.Read(stream);
            }
            if (encoded is null) continue;
            ImageImportBudget.RequireBytes(encoded.LongLength);
            bool gif = format is "GIF" or "image/gif";
            bool valid = gif ? encoded.AsSpan().StartsWith("GIF87a"u8) || encoded.AsSpan().StartsWith("GIF89a"u8) :
                encoded.Length >= 12 && encoded.AsSpan(0, 4).SequenceEqual("RIFF"u8) && encoded.AsSpan(8, 4).SequenceEqual("WEBP"u8);
            if (!valid) throw new InvalidDataException(L.Get("Images.UnsupportedOrCorrupt"));
            return encoded;
        }
        return ReadClipboardPng(data);
    }
    internal static Wpf.DataObject PngClipboardData(byte[] png)
    {
        using var stream = new MemoryStream(png, writable: false);
        var bitmap = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        bitmap.Freeze();
        var data = new Wpf.DataObject();
        data.SetData("PNG", new MemoryStream(png, writable: false));
        data.SetData(Wpf.DataFormats.Bitmap, bitmap);
        return data;
    }

    private static byte[]? ReadClipboardPng(Wpf.IDataObject data)
    {
        if (data.GetDataPresent("PNG"))
        {
            object? value = data.GetData("PNG");
            if (value is byte[] bytes) { ImageImportBudget.RequireBytes(bytes.LongLength); return bytes; }
            if (value is Stream stream) return ImageImportBudget.Read(stream);
        }
        BitmapSource? bitmap = ReadClipboardBitmap(data);
        if (bitmap is null) return null;
        ImageDecodeBudget.ValidateDimensions(bitmap.PixelWidth, bitmap.PixelHeight);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new MemoryStream(); encoder.Save(output); ImageImportBudget.RequireBytes(output.Length); return output.ToArray();
    }

    private CanvasContentPreparation _prepareCanvasContent = CanvasContentImport.PrepareAsync;
    private async Task ImportImagesAsync(string[]? paths = null, bool replaceSelected = false)
    {
        if (!CanAddCanvasContent()) return;
        if (DocumentOperationBusy || Active.IsTransactionActive || !Active.CanInsertInEditScope) return;
        _editor.Cancel(); var target = Active;
        double imageOpacity = ImageInsertionOpacity();
        long transaction = target.TransactionId, revision = target.SceneRevision;
        var guard = new WindowSourceOperationGuard(target, _editor, _host.IsEditing, _host.EditingSessionVersion,
            _prefabEditContext, _host.Monitors, target, trackSelection: replaceSelected);
        bool IsCurrentPlacement() => !_disposed && !_documentStopped && !_documentExitRequested && CanAddCanvasContent() &&
            target.TransactionId == transaction && target.SceneRevision == revision && guard.IsCurrent(Active, _editor,
                _host.IsEditing, _host.EditingSessionVersion, _prefabEditContext, _host.Monitors, Active);
        _documentBusy = true;
        try
        {
        if (paths is null)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = WindowTitles.Format(L.Get(replaceSelected ? "Image.ReplaceTitle" : "Placement.ImportTitle"), !_host.IsEditing),
                Filter = L.Get(replaceSelected ? "Image.Filter" : "Placement.Filter"), Multiselect = !replaceSelected, CheckFileExists = true };
            if (SessionWindowCoordinator.ShowNativeModal(_toolbar, () => dialog.ShowDialog(_toolbar)) != true) return; paths = dialog.FileNames;
        }
        if (paths.Length == 0) return;
        if (replaceSelected && !ImageToolEligibility.TryGetReplaceTarget(target, out _))
        { UpdateStatus(L.Get("Image.SelectFirst")); return; }
        if (!IsCurrentPlacement()) { UpdateStatus(L.Get("Image.ImportChanged")); return; }
        if (!replaceSelected && paths.Any(CanvasContentImport.IsProjectPath))
        {
            var placement = VisibleDocumentArea();
            var prepared = await _prepareCanvasContent(target, paths, [], placement, VisibleDocumentInsertionCenter(placement),
                imageOpacity, FileState(target).Path, _documentLifetime.Token);
            if (!IsCurrentPlacement() || !prepared.TryCommit(target)) { UpdateStatus(L.Get("Image.ImportChanged")); return; }
            SwitchToolState(EditorTool.Select); RequestRender(); UpdateStatus(L.Format("Placement.Imported", prepared.NodeCount)); return;
        }
            var normalized = await ImageImportCommand.NormalizeFilesAsync(paths, _documentLifetime.Token);
            if (!IsCurrentPlacement())
            { UpdateStatus(L.Get("Image.ImportChanged")); return; }
            if (!InsertImages(target, normalized, replaceSelected, imageOpacity)) SwitchToolState(EditorTool.Select);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { ShowError(L.Get(replaceSelected ? "Image.ImportFailed" : "Placement.ImportFailed") + ex.Message); }
        finally { _documentBusy = false; PruneDocumentResources(); ScheduleRecovery(); }
    }
    // Importing while another tool is active still uses the Image tool's own working state.
    private double ImageInsertionOpacity() => _editor.Tool == EditorTool.Image ? _editor.Style.Opacity :
        ToolbarPreviewParameters(EditorTool.Image).Style.Opacity;

    private bool InsertImages(EditorSession target, IReadOnlyList<NormalizedImage> images, bool replace, double? opacity = null)
    {
        double imageOpacity = opacity ?? ImageInsertionOpacity();
        // A deferred placement owns the next canvas click, even when launched from
        // calibration, stamp or pointer-presentation tools.
        if (!replace && _editor.BillboardMode) SwitchToolState(EditorTool.Select);
        var document = target.Document;
        long revision = target.SceneRevision;
        var projection = CanvasMapping.Create(document).PlaneToScreen;
        if (!replace && _editor.BeginBillboardPlacement((depth, screenCenter) =>
        {
            if (_disposed || _documentStopped || !CanAddCanvasContent() || !ReferenceEquals(Active, target) ||
                !ReferenceEquals(target.Document, document) || target.SceneRevision != revision ||
                CanvasMapping.Create(document).PlaneToScreen != projection) return;
            ImageImportCommand.InsertBillboard(target, images, document.Viewport, depth, screenCenter, imageOpacity, _editor.CurrentCanvasMapping, NewBillboardImageBounds());
            SwitchToolState(EditorTool.Select);
            ScheduleRecovery(); RequestRender(); UpdateStatus(L.Format("Image.Imported", images.Count));
        }, (depth, center) =>
        {
            try { return ImageImportCommand.PrepareBillboard(target, images, document.Viewport, depth, center,
                imageOpacity, _editor.CurrentCanvasMapping, NewBillboardImageBounds()).FirstOrDefault(); }
            catch (InvalidOperationException) { return null; }
        }))
        {
            RequestRender();
            return true;
        }
        var placement = VisibleDocumentArea();
        ImageImportCommand.Insert(target, images, placement, replace, dropCenter: VisibleDocumentInsertionCenter(placement), opacity: imageOpacity);
        UpdateStatus(replace ? L.Get("Image.Replaced") : L.Format("Image.Imported", images.Count));
        return false;
    }

    private void ReturnToLive()
    {
        if (ReferenceEquals(Active, _live)) return;
        _editor.Cancel(); SynchronizeLiveDisplayLayout(); _editor.ReplaceSession(_live, _liveOrigin); SwitchToolState(_documentLiveTool);
        ScheduleRecovery(); RequestRender(); UpdateStatus(L.Get("Capture.ReturnedLive"));
    }
    private async Task<CapturedDesktop> CaptureCleanDesktopAsync()
    {
        var target = Active;
        var document = target.Document;
        long revision = target.SceneRevision, editingVersion = _host.EditingSessionVersion;
        bool ContentCurrent() => !_disposed && !_documentStopped && !_documentExitRequested &&
            ReferenceEquals(target, Active) && ReferenceEquals(document, target.Document) && target.SceneRevision == revision;
        _cleanCaptureDepth++;
        StopLiveEffectsCapture();
        try
        {
            // WPF Popup/ContextMenu/ToolTip HWNDs are not members of Application.Windows.
            // Include their presentation sources so transient editor chrome cannot enter a capture.
            var ownWindows = PresentationSource.CurrentSources.OfType<HwndSource>()
                .Where(source => source.RootVisual is UIElement { IsVisible: true }).Select(source => source.Handle)
                .Concat(_app.Windows.Cast<Window>().Where(w => w.IsVisible).Select(w => new WindowInteropHelper(w).Handle))
                .Where(h => h != 0).Distinct().ToArray();
            var scope = _host.BeginCleanCapture(ownWindows, ContentCurrent);
            CapturedDesktop captured;
            try { captured = await _documentCaptureService.CaptureAsync(_host.Monitors, scope.FrameBoundary, _documentLifetime.Token); }
            finally { scope.Dispose(); }
            if (!ContentCurrent() || scope.Continuation is not { } receipt ||
                !_host.TryConsumeCaptureContinuation(receipt, editingVersion, out _))
            {
                _diagnostics.Write("Capture.ResultRejected", new { scope.Status, scope.Strategy, ContentCurrent = ContentCurrent() });
                throw new OperationCanceledException(L.Get("Desktop.Cancelled"));
            }
            if (CaptureWarning(captured) is { } warning) UpdateStatus(warning);
            return captured;
        }
        finally { _cleanCaptureDepth--; RequestRender(); }
    }
    private static string? CaptureWarning(CapturedDesktop capture) => capture.Outputs.Any(output => output.ProtectedContentMaskedOut)
        ? L.Get("Capture.ProtectedRegions") : null;
    private static string WithCaptureWarning(string message, string? warning) => warning is null ? message : message + " " + warning;
    private MonitorInfo CurrentMonitor()
    {
        var cursor = System.Windows.Forms.Cursor.Position;
        return _host.Monitors.FirstOrDefault(m => m.Bounds.Contains(new(cursor.X, cursor.Y))) ?? _host.PrimaryMonitor;
    }
    private RectD VisibleCanvasScreenArea()
    {
        var b = CurrentMonitor().WorkArea;
        var view = CurrentGroupCanvasView();
        var visible = new RectD(b.Left - _editor.CanvasOrigin.X, b.Top - _editor.CanvasOrigin.Y, b.Width, b.Height).Intersect(view.Document.Viewport);
        return visible.IsEmpty ? view.Document.Viewport : visible;
    }
    private RectD VisibleDocumentArea()
    {
        var visible = VisibleCanvasScreenArea();
        var mapping = _editor.CurrentCanvasMapping;
        if (mapping.ScreenToPlane.TryTransformBounds(visible, out var plane)) return plane;
        return mapping.TryToPlane(visible.Center, out var center)
            ? new(center.X - 320, center.Y - 240, 640, 480) : Active.Document.Viewport;
    }
    private PointD VisibleDocumentInsertionCenter(RectD planePlacement)
    {
        var visible = VisibleCanvasScreenArea();
        return ResolveImageInsertionCenter(_editor.CurrentCanvasMapping, visible, planePlacement);
    }
    // Perspective does not preserve bounding-box centers. Keep the existing logical
    // fit area while placing new content at the inverse of the visible screen center.
    internal static PointD ResolveImageInsertionCenter(CanvasMapping mapping, RectD visibleScreenArea, RectD planePlacement) =>
        mapping.TryToPlane(visibleScreenArea.Center, out var center) ? center : planePlacement.Center;
    private static DesktopBackdrop? CreateScreenBackdrop(CapturedDesktop? capture, PointD origin = default) => capture is null ? null :
        DesktopBackdrop.FromEncoded(new(capture.Bounds.Left - origin.X, capture.Bounds.Top - origin.Y, capture.Bounds.Width, capture.Bounds.Height), capture.PngBytes);
    private PointD CenteredOrigin(RectD viewport)
    {
        return CaptureViewportPlacement.CenterOrigin(viewport, CurrentMonitor().Bounds);
    }
    private bool EnsureCaptureVisible()
    {
        if (_capture is null) return false;
        var origin = CaptureViewportPlacement.ResolveOrigin(_capture.Document.Viewport, _captureOrigin, _host.Monitors);
        if (origin == _captureOrigin) return false;
        _captureOrigin = origin;
        if (ReferenceEquals(Active, _capture)) _editor.ScreenOrigin = origin;
        return true;
    }
}
