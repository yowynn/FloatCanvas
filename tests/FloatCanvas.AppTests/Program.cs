using FloatCanvas.App;
using FloatCanvas.Core;
using FloatCanvas.Rendering;
using FloatCanvas.Windows;
using SkiaSharp;
using System.IO;

internal static class Program
{
    private static int checks;
    [STAThread]
    private static int Main(string[] args)
    {
        if (EnhancedKeyboardIsolationTests.TryRunChild(args, out int keyboardObserverCode)) return keyboardObserverCode;
        if (UpdateStartupProcessTests.TryRunChild(args, out int startupCode)) return startupCode;
        if (args.FirstOrDefault() == "--update-fault-child")
            return args is [_, var planPath, var stage, var index] && int.TryParse(index, out int faultIndex)
                ? UpdateProcessRecoveryTests.Child(planPath, stage, faultIndex) : 72;
        if (args is ["--overlay-probe-exit"]) return 73;
        if (args is ["--overlay-probe-wait"]) { Thread.Sleep(10000); return 0; }
        try
        {
            if (args is ["--canvas-custom-material-child", var profile, var imageId]) { CanvasTextureNativePickerTests.VerifyColdCache(profile, imageId, Assert); return 0; }
            if (args is ["--canvas-cold-recovery-child", var recoveryProfile]) { CanvasApplyTests.RunColdRecoveryChild(Assert, recoveryProfile); return 0; }
            if (args is ["--project-performance", _] or ["--project-performance", _, _])
                return ProjectPerformanceGate.Run(args[1], args.Length == 3 ? args[2] : null);
            if (args.Contains("--isolated-ui-desktop")) return IsolatedUiDesktop.Run(args);
            if (args is ["--composite-export-only", var exportDirectory]) { CompositeExportTests.Run(Assert, exportDirectory); return 0; }
            if (args is ["--view-capture-only" or "--view-capture-desktop-only", var viewCaptureDirectory])
            { CanvasViewCaptureTests.Run(Assert, viewCaptureDirectory, desktop: args[0] == "--view-capture-desktop-only"); return 0; }
            if (args.Contains("--update-preview")) { AppUpdateWindowTests.ShowPreview(args); return 0; }
            if (args is ["--large-layer-project", var layerProject, var layerOutput]) { GroupCanvasRootEditingTests.RunLargeProject(Assert, layerProject, layerOutput); return 0; }
            if (args is ["--screenshot-peer", var peerMode]) { ScreenshotPeerFixture.Run(peerMode); return 0; }
            if (args.Contains("--panel-review-only")) { PanelReviewRegressionTests.Run(Assert, args.SkipWhile(a => a != "--panel-review-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--window-spacing-only")) { WindowSpacingTests.Run(Assert); return 0; }
            if (args.Contains("--property-visuals-only")) { PropertyVisualTests.Run(Assert); return 0; }
            if (args.Contains("--shortcut-system-only")) { ShortcutSystemTests.Run(Assert); return 0; }
            if (args.Contains("--frozen-global-capture-only")) { FrozenGlobalCaptureTests.Run(Assert,args.SkipWhile(a=>a!="--frozen-global-capture-only").Skip(1).First()); return 0; }
            if (args is ["--multiscreen-capture-only", var multiscreenOutput]) { MultiscreenCaptureTests.Run(Assert, multiscreenOutput); return 0; }
            if (args is ["--multiscreen-capture-native-only"]) { MultiscreenCaptureTests.Native(Assert); return 0; }
            if (args.Contains("--numeric-controls-only")) { NumericControlTests.Run(Assert, args.SkipWhile(a => a != "--numeric-controls-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--numeric-rails-only")) { NumericRailRangeTests.Run(Assert); return 0; }
            if (args.Contains("--numeric-pointer-regression-only")) { NumericPointerRegressionTests.Run(Assert); return 0; }
            if (args.Contains("--session-keyboard-router-only")) { SessionKeyboardRouterTests.Run(Assert); return 0; }
            if (args.Contains("--keyboard-focus-appearance-only")) { KeyboardFocusAppearanceTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-numeric-preview-only")) { CanvasNumericPreviewTests.Run(Assert); return 0; }
            if (args.Contains("--toolbar-opacity-only")) { ToolbarOpacitySliderTests.Run(Assert, args.SkipWhile(a => a != "--toolbar-opacity-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--toolbar-opacity-pointer-only")) { ToolbarOpacitySliderTests.RunPointer(Assert); return 0; }
            if (string.Equals(Path.GetFileName(Environment.ProcessPath), "FloatCanvas.SafetyPreview.exe", StringComparison.OrdinalIgnoreCase)) args = ["--canvas-safety-dialog-preview"];
            ApplicationPaths.Configure(["--profile", Path.Combine(Path.GetTempPath(), "FloatCanvas-AppTests", Guid.NewGuid().ToString("N"))]);
            if (args.Contains("--exit-save-policy-only")) { ExitSavePolicyTests.Run(Assert); return 0; }
            if (args.Contains("--new-canvas-confirmation-only")) { CanvasWorkflowRegressionTests.NewCanvas(Assert); return 0; }
            if (args.Contains("--canvas-preset-selection-only")) { CanvasWorkflowRegressionTests.PresetSelection(Assert, args.SkipWhile(a => a != "--canvas-preset-selection-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--project-preview-navigation-only")) { ProjectPreviewNavigationTests.Run(Assert, args.SkipWhile(a => a != "--project-preview-navigation-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--shortcut-desktop-only")) { ShortcutDesktopTests.Run(Assert); return 0; }
            if (args.Contains("--local-eraser-only")) { LocalEraserTests.Run(Assert); LocalEraserTests.EdgeCases(Assert); return 0; }
            if (args.Contains("--local-eraser-benchmark")) { LocalEraserTests.Benchmark(Assert); return 0; }
            if (args.Contains("--controller-contracts-only"))
            { CreationTools(); SelectionAndTransforms(); CancellationAndReplacement(); EraserTransactions(); return 0; }
            if (args.Contains("--canvas-feedback-only")) { CanvasFeedbackTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-text-exit-only")) { CanvasTextExitTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-feedback-native-only")) { CanvasFeedbackNativeTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-feedback-native-preview")) { CanvasFeedbackNativeTests.Run(Assert, true); return 0; }
            if (args.Contains("--canvas-ime-feedback-preview")) { CanvasFeedbackNativeTests.Run(Assert, true, true); return 0; }
            if (args.Contains("--canvas-ime-packets-preview")) { CanvasFeedbackNativeTests.Run(Assert, true, probeIme: true); return 0; }
            if (args.Contains("--canvas-ime-candidate-preview")) { CanvasFeedbackNativeTests.Run(Assert, true, probeIme: true, reviewCandidate: true); return 0; }
            if (args.Contains("--canvas-monitor-message-preview")) { CanvasFeedbackNativeTests.Run(Assert, true, probeDisplayMessages: true); return 0; }
            if (args.Contains("--canvas-toolbar-space-preview")) { CanvasFeedbackNativeTests.Run(Assert, true, probeToolbarSpace: true); return 0; }
            if (args.Contains("--canvas-monitor-enhanced-preview")) { CanvasFeedbackNativeTests.Run(Assert, true, probeDisplayMessages: true, enhanced: true); return 0; }
            if (args.Contains("--canvas-viewing-only")) { CanvasViewingTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-navigation-benchmark")) { CanvasViewingTests.Benchmark(Assert); return 0; }
            if (args.Contains("--raster-preview-ranges-only")) { RasterPreviewRanges(); return 0; }
            if (args.Contains("--canvas-apply-only")) { CanvasApplyTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-physical-monitors-only")) { InlineTextViewMappingTests.RunPhysical(Assert); CanvasPhysicalMonitorTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-resolution-workflow-only")) { CanvasResolutionWorkflowTests.Run(Assert); return 0; }
            if (args is ["--numeric-pointer-preview", var pointerOutput]) { NumericPointerFixture.Preview(pointerOutput); return 0; }
            if (args is ["--numeric-pointer-system-preview", var systemPointerOutput]) { NumericPointerFixture.Preview(systemPointerOutput, true); return 0; }
            if (args is ["--numeric-pointer-desktop-preview", var desktopPointerOutput]) { NumericPointerFixture.Preview(desktopPointerOutput, desktop: true); return 0; }
            if (args is ["--numeric-pointer-inspector-preview", var inspectorPointerOutput]) { NumericPointerFixture.Preview(inspectorPointerOutput, desktop: true, inspector: true); return 0; }
            FloatCanvas.Localization.AppText.Initialize("zh-CN");
            if (args.Contains("--grid-count-picker-only")) { GridCountPickerTests.Run(Assert, args.SkipWhile(a => a != "--grid-count-picker-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--tooltip-lifecycle-only")) { TooltipLifecycleTests.Run(Assert); return 0; }
            if (args is ["--hint-placement-only", var hintBackend]) { HintPlacementTests.Run(Assert, hintBackend); return 0; }
            if (args.Contains("--canvas-ui-ux-only")) { CanvasUiUxTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-systems-fixes-only")) { CanvasSystemsFixTests.Run(Assert); return 0; }
            if (args is ["--canvas-systems-perf", var moveProject, var moveOutput]) { CanvasSystemsFixTests.Performance(moveProject, moveOutput); return 0; }
            if (args is ["--canvas-systems-lists-perf", var listsOutput]) { CanvasSystemsPerformance.Run(listsOutput); return 0; }
            if (args is ["--canvas-systems-ui", var systemsUiOutput]) { CanvasSystemsUiEvidence.Run(systemsUiOutput); return 0; }
            if (args.Contains("--caption-mode-input-only")) { CaptionModeSwitchInputTests.Run(Assert); return 0; }
            if (args.Contains("--flat-canvas-options-only")) { FlatCanvasOptionsTests.Run(Assert,args.Last()); return 0; }
            if (args.Contains("--property-control-metrics-only")) { PropertyControlMetricsTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-options-refinement-only")) { CanvasOptionsRefinementTests.Run(Assert, args.Last()); return 0; }
            if (args.Contains("--unified-tool-options-only")) { UnifiedToolOptionsTests.Run(Assert, args.Last()); return 0; }
            if (args.Contains("--tool-options-regression-only"))
            {
                Round2CanvasTests.Run(Assert); WindowSpacingTests.Run(Assert); AuxiliaryShortcutRoutingTests.Run(Assert);
                CanvasPresetTests.Run(Assert); CanvasSettingsControlTests.Run(Assert); CanvasIndependentUiTests.Run(Assert);
                CanvasGuideUiTests.Run(Assert); CanvasNumericPreviewTests.Run(Assert); CanvasHiddenRefreshTests.Run(Assert);
                ToolPresetAndColorTests.Run(Assert); PresetFallbackTests.Run(Assert); PresetSizingCompatibilityTests.Run(Assert);
                ConfigurationCompatibilityTests.Run(Assert); CanonicalToolAppearanceTests.Run(Assert); PresentationUiTests.Run(Assert);
                ToolStateStoreTests.Run(Assert); PresetIsolationTests.Run(Assert); ToolOptionsPanelTests.Run(Assert);
                Feedback4OptionsTests.Run(Assert); PaletteLayoutTests.Run(Assert); RetiredToolTests.Run(Assert);
                TypeSpecificInspectorTests.Run(Assert); ToolOptionsKeyboardRouteTests.Run(Assert); CanvasToolOptionsLifecycleTests.Run(Assert);
                Console.WriteLine("PASS affected tool options regression"); return 0;
            }
            if (args.Contains("--layer-round-two-only")) { LayerRoundTwoTests.Run(Assert); return 0; }
            if (args.Contains("--locate-selection-only")) { LocateSelectionTests.Run(Assert, args.SkipWhile(a => a != "--locate-selection-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--layer-experience-only")) { LayerExperienceTests.Run(Assert, args.SkipWhile(a => a != "--layer-experience-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--canvas-mode-switch-only")) { CanvasModeSwitchTests.Run(Assert, args.SkipWhile(a => a != "--canvas-mode-switch-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--scope-navigation-only")) { ScopeNavigationTests.Run(Assert, args.SkipWhile(a => a != "--scope-navigation-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--scope-recovery-only")) { GroupCanvasRootEditingTests.RunScopeRecovery(Assert, args.SkipWhile(a => a != "--scope-recovery-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--root-canvases-only")) { RootCanvasIntegrationTests.Run(Assert); return 0; }
            if (args.Contains("--root-canvas-indicator-only")) { RootCanvasIndicatorTests.Run(Assert, args.SkipWhile(a => a != "--root-canvas-indicator-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--presentation-keyboard-state-only")) { PresentationKeyboardStateTests.Run(Assert); return 0; }
            if (args.Contains("--presentation-chords-only")) { PresentationChordSequenceTests.Run(Assert); return 0; }
            if (args.Contains("--presentation-physical-state-only")) { PresentationPhysicalStateTests.Run(Assert); return 0; }
            if (args.Contains("--presentation-tools-desktop-only")) { PresentationToolsDesktopTests.Run(Assert); return 0; }
            if (args.Contains("--pointer-presentation-tool-only")) { PointerPresentationToolTests.Run(Assert); return 0; }
            if (args.Contains("--presentation-styles-ui-only")) { PresentationStylesUiTests.Run(Assert, args.SkipWhile(a => a != "--presentation-styles-ui-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--keyboard-layout-modal-only")) { KeyboardLayoutModalTests.Run(Assert); return 0; }
            if (args.Contains("--keyboard-layout-editor-features-only")) { KeyboardLayoutEditorFeatureTests.Run(Assert); return 0; }
            if (args.Contains("--presentation-editing-route-only")) { PresentationEditingInputRouteTests.Run(Assert); return 0; }
            if (args.Contains("--presentation-scope-runtime-only")) { PresentationScopeRuntimeTests.Run(Assert); return 0; }
            if (args.Contains("--presentation-inspector-persistence-only")) { PresentationInspectorPersistenceTests.Run(Assert); return 0; }
            if (args.Contains("--presentation-global-ui-only")) { PresentationGlobalUiTests.Run(Assert, args.SkipWhile(a => a != "--presentation-global-ui-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--presentation-followup-ui-only")) { PresentationFollowupWindowTests.Run(Assert, args.SkipWhile(a => a != "--presentation-followup-ui-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--group-controller-only")) { GroupControllerTests.Run(Assert); return 0; }
            if (args.Contains("--node-controller-audit-only")) { NodeControllerAuditTests.Run(Assert); return 0; }
            if (args.Contains("--node-opacity-only")) { NodeOpacityTests.Run(Assert,args.SkipWhile(a=>a!="--node-opacity-only").Skip(1).First()); return 0; }
            if (args.Contains("--groups-creation-only")) { GroupedCreationTests.Run(Assert); return 0; }
            if (args.Contains("--groups-recovery-only")) { GroupedRecoveryTests.Run(Assert); return 0; }
            if (args.Contains("--prefab-boundaries-only")) { PrefabInstanceBoundaryTests.Run(Assert); return 0; }
            if (args.Contains("--prefab-preview-only")) { PrefabPreviewTests.Run(Assert); return 0; }
            if (args.Contains("--group-canvas-scene-only")) { GroupCanvasSceneTests.Run(Assert); return 0; }
            if (args.Contains("--group-canvas-refresh-only")) { GroupCanvasRootEditingTests.RunTemporaryRefresh(Assert, args.SkipWhile(a => a != "--group-canvas-refresh-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--group-canvas-root-editing-only")) { GroupCanvasRootEditingTests.Run(Assert, args.SkipWhile(a => a != "--group-canvas-root-editing-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--inline-text-view-mapping-only")) { InlineTextViewMappingTests.Run(Assert); return 0; }
            if (args.Contains("--layers-workflow-qa-only")) { LayersWorkflowQaTests.Run(Assert, args.SkipWhile(a => a != "--layers-workflow-qa-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--linked-content-lifecycle-only")) { Task.Run(() => LinkedContentLifecycleTests.RunAsync(Assert, args.SkipWhile(a => a != "--linked-content-lifecycle-only").Skip(1).FirstOrDefault())).GetAwaiter().GetResult(); return 0; }
            if (args.Contains("--linked-content-desktop-only")) { LinkedContentDesktopTests.Run(Assert, args.SkipWhile(a => a != "--linked-content-desktop-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--group-canvas-ui-only")) { GroupCanvasUiTests.Run(Assert, args.SkipWhile(a => a != "--group-canvas-ui-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--effect-scope-only")) { EffectScopeRequestTests.Run(Assert); return 0; }
            if (args.Contains("--groups-preview-only")) { GroupedPreviewTests.Run(Assert); return 0; }
            if (args.Contains("--layer-tree-only")) { LayerTreeTests.Run(Assert, args.SkipWhile(a => a != "--layer-tree-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--icon-clipping-only")) { IconClippingRegressionTests.Run(Assert, args.SkipWhile(a => a != "--icon-clipping-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--prefab-ui-only")) { PrefabUiTests.Run(Assert, args.SkipWhile(a => a != "--prefab-ui-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--prefab-desktop-only")) { PrefabDesktopContextTests.Run(Assert, args.SkipWhile(a => a != "--prefab-desktop-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--prefab-owner-preview-only")) { PrefabOwnerPreviewTests.Run(Assert, args.SkipWhile(a => a != "--prefab-owner-preview-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--layer-tree-virtualization-only")) { LayerTreeTests.Virtualization(Assert); return 0; }
            if (args.Contains("--layer-tree-drag-only")) { LayerTreeTests.Dragging(Assert); return 0; }
            if (args.Contains("--canvas-geometry-ui-only")) { CanvasIndependentUiTests.Run(Assert, args.SkipWhile(a => a != "--canvas-geometry-ui-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--canvas-geometry-lifecycle-only")) { CanvasAnchorCaptureTests.Run(Assert, geometryOnly: true); return 0; }
            if (args.Contains("--canvas-panel-handoff-only")) { CanvasAnchorCaptureTests.CanvasPanelHandoff(Assert); return 0; }
            if (args.Contains("--selection-layer-actions-only")) { InspectorLayerPanelTests.RunHeaderActions(Assert); CanvasAnchorCaptureTests.CanvasContextProperties(Assert); return 0; }
            if (args.Contains("--canvas-options-lifecycle-only")) { CanvasToolOptionsLifecycleTests.Run(Assert); return 0; }
            if (args.Contains("--appearance-only")) { StyleVariantTests.Run(Assert); ToolStyleCoverageTests.Run(Assert); return 0; }
            if (args.Contains("--enhanced-keyboard-isolation-only")) { EnhancedKeyboardIsolationTests.Run(Assert); return 0; }
            if (args.Contains("--enhanced-monitor-messages-only")) { EnhancedKeyboardIsolationTests.Run(Assert, monitorMessagesOnly: true); return 0; }
            if (args.Contains("--private-keyboard-bridge-state-only")) { PrivateKeyboardBridgeStateTests.Run(Assert); return 0; }
            if (args.Contains("--toolbar-opacity-gesture-only")) { ToolbarOpacityGestureTests.Run(Assert); return 0; }
            if (args.Contains("--toolbar-screen-bounds-only")) { ToolbarScreenBoundsTests.Run(Assert); return 0; }
            if (args.Contains("--toolbar-window-bounds-only")) { ToolbarWindowBoundsTests.Run(Assert, args.SkipWhile(a => a != "--toolbar-window-bounds-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--color-robustness-only")) { ColorRobustnessTests.Run(Assert); return 0; }
            if (args.Contains("--color-clipboard-only")) { ColorClipboardTests.Run(Assert); ColorClipboardMenuTests.Run(Assert); return 0; }
            if (args.Contains("--color-picker-visuals-only")) { ColorPickerVisualTests.Run(Assert, args.SkipWhile(a => a != "--color-picker-visuals-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--color-copy-lifecycle-only")) { ColorCopyFeedbackLifecycleTests.Run(Assert, args.SkipWhile(a => a != "--color-copy-lifecycle-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--color-picker-escape-only")) { ColorPickerEscapeTests.Run(Assert, args.SkipWhile(a => a != "--color-picker-escape-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--inspector-color-menu-only")) { InspectorColorMenuLifecycleTests.Run(Assert, args.SkipWhile(a => a != "--inspector-color-menu-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--window-robustness-only")) { WindowRobustnessTests.RunNative(Assert); return 0; }
            if (args.Contains("--canvas-history-presentation-only")) { CanvasHistoryPresentationTests.Run(Assert); return 0; }
            if (args.Contains("--foreground-presentation-only")) { ForegroundPresentationTests.Run(Assert); return 0; }
            if (args.Contains("--native-presentation-lifecycle-only")) { NativePresentationLifecycleTests.Run(Assert); return 0; }
            if (args.Contains("--archive-worker-only")) { Task.Run(() => ArchiveWorkerTests.RunAsync(Assert)).GetAwaiter().GetResult(); return 0; }
            if (args.Contains("--preview-request-recovery-only")) { PreviewRequestRecoveryTests.Run(Assert); return 0; }
            if (args.Contains("--presented-picking-only")) { PresentedPickingTests.Run(Assert); return 0; }
            if (args.Contains("--segmented-choices-only")) { SegmentedChoiceTests.Run(Assert, args.SkipWhile(a => a != "--segmented-choices-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--property-changes-only")) { PropertyChangeRegionTests.Run(Assert, args.SkipWhile(a => a != "--property-changes-only").Skip(1).FirstOrDefault()); return 0; }
            if (args is ["--color-modal-receiver", var receiverOutput]) { ColorModalReceiver.Run(receiverOutput); return 0; }
            if (args.Contains("--color-modal-input-only")) { ColorModalInputTests.Run(Assert); return 0; }
            if (args.Contains("--color-modal-input-preview")) { ColorModalInputTests.Run(Assert, interactive: true); return 0; }
            if (args.Contains("--color-window-stack-only")) { ColorModalInputTests.Run(Assert, externalReceiver: true); return 0; }
            if (args.Contains("--audit-data-only")) { DataRemediationTests.Run(Assert); return 0; }
            if (args.Contains("--audit-ux-only")) { AuditUxTests.Run(Assert); return 0; }
            if (args.Contains("--preset-history-only")) { PresetHistoryTests.Run(Assert); PresetHistoryKeyboardTests.Run(Assert); return 0; }
            if (args.Contains("--preset-fallback-only")) { PresetFallbackTests.Run(Assert); return 0; }
            if (args.Contains("--text-double-click-only")) { TextDoubleClick(); return 0; }
            if (args.Contains("--audit-ux-preview")) { AuditUxPreview.Run(); return 0; }
            if (args.Contains("--audit-engineering-only")) { EngineeringAuditTests.Run(Assert); UpdateInstallerTests.Run(Assert); UpdateCacheTests.Run(Assert); return 0; }
            if (args.Contains("--update-cache-only")) { UpdateCacheTests.Run(Assert); return 0; }
            if (args.Contains("--update-process-recovery-only")) { UpdateProcessRecoveryTests.Run(Assert); return 0; }
            if (args.Contains("--configuration-compatibility-only")) { ConfigurationCompatibilityTests.Run(Assert); return 0; }
            if (args.Contains("--canonical-appearance-only")) { CanonicalToolAppearanceTests.Run(Assert, args.SkipWhile(a => a != "--canonical-appearance-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--presentation-ui-only")) { PresentationUiTests.Run(Assert, args.SkipWhile(a => a != "--presentation-ui-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--preset-sizing-only")) { PresetSizingCompatibilityTests.Run(Assert); return 0; }
            if (args.Contains("--overlay-protection-only")) { OverlayProtectionTests.Run(Assert); return 0; }
            if (args.Contains("--overlay-modes-only")) { OverlayModeTests.Run(Assert); return 0; }
            if (args.Contains("--overlay-protection-runtime")) { OverlayProtectionRuntimeTests.Run(Assert); return 0; }
            if (args.Contains("--ordinary-mode-switch-runtime")) { OverlayProtectionRuntimeTests.Run(Assert, manual: true); return 0; }
            if (args.Contains("--overlay-mode-round-trip-only")) { OverlayProtectionRuntimeTests.RoundTrip(Assert); return 0; }
            if (args.Contains("--system-input-entry-recovery-only")) { SystemInputEntryRecoveryTests.Run(Assert); return 0; }
            if (args.Contains("--keyboard-state-trace-only")) { KeyboardStateTraceTests.Run(Assert, args.SkipWhile(a=>a!="--keyboard-state-trace-only").Skip(1).First()); return 0; }
            if (args.Contains("--system-overlay-production")) return SystemOverlayProof.Production();
            if (args is ["--system-overlay-watchdog-gate"]) return SystemOverlayWatchdogFixture.Run();
            if (args is ["--system-overlay-watchdog-owner", var watchdogRun]) return SystemOverlayWatchdogFixture.Owner(watchdogRun);
            if (args.Contains("--system-overlay-performance")) return SystemOverlayProof.Production(measurePerformance:true);
            if (args.Contains("--system-overlay-native-dialog")) return SystemOverlayProof.Production(measurePerformance:true,nativeDialogOnly:true);
            if (args.Contains("--system-overlay-native-dialog-interaction")) return SystemOverlayProof.Production(measurePerformance:true,nativeDialogOnly:true);
            if (args.Contains("--system-overlay-document-dialog")) return SystemOverlayProof.Production(measurePerformance:true,nativeDialogOnly:true);
            if (args.Contains("--system-overlay-document-dialog-interaction")) return SystemOverlayProof.Production(measurePerformance:true,nativeDialogOnly:true);
            if (args.Contains("--system-overlay-aux-only")) { SystemOverlayProof.AuxiliaryGate(); return 0; }
            if (args.Contains("--system-overlay-popup-only")) { SystemOverlayProof.PopupGate(); return 0; }
            if (args.Contains("--system-overlay-ime-focus-only")) { SystemOverlayProof.ImeFocusGate(); return 0; }
            if (args.Contains("--ordinary-overlay-ime-focus-only")) { SystemOverlayProof.ImeFocusGate(desktop: true); return 0; }
            if (args.Contains("--system-overlay-options-focus-only")) { SystemOverlayProof.OptionsFocusGate(); return 0; }
            if (args.Contains("--system-overlay-window-contract")) { SystemOverlayProof.WindowContract(); return 0; }
            if (args.Contains("--ordinary-overlay-window-contract")) { SystemOverlayProof.WindowContract(desktop: true); return 0; }
            if (args.Contains("--system-overlay-receiver")) { SystemOverlayProof.Receiver(); return 0; }
            if (args.Contains("--relative-input-receiver")) { RelativeInputReceiver.Run(); return 0; }
            if (args.Contains("--system-overlay-confinement-observation")) { SystemOverlayProof.ConfinementObservation(); return 0; }
            if (args.Contains("--projection-hover-runtime-preview")) { ProjectionHoverRuntimeFixture.Run(Assert); return 0; }
            if (args.Contains("--projection-hover-only")) { ProjectionUnsafeHoverTests.Run(Assert); RetainedBillboardInteractionTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-tool-only")) { CanvasToolInteractionTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-settings-target-only")) { CanvasSettingsTargetTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-pin-only")) { CanvasPinCalibrationTests.Run(Assert); CanvasSettingsControlTests.Run(Assert); return 0; }
            if (args.Contains("--new-canvas-settings-only")) { NewCanvasSettingsTests.Run(Assert); return 0; }
            if (args.Contains("--new-canvas-escape-only")) { NewCanvasEscapeRuntimeTests.Run(Assert); return 0; }
            if (args.Contains("--number-sequences-only")) { NumberSequenceTests.Run(Assert); return 0; }
            if (args.Contains("--signed-number-only")) { SignedNumberTests.Run(Assert); return 0; }
            if (args.Contains("--image-outside-stroke-only")) { ImageOutsideStrokeTests.Run(Assert); return 0; }
            if (args.Contains("--type-specific-inspector-only")) { TypeSpecificInspectorTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-guide-ui-only")) { CanvasGuideUiTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-tool-rendering-only")) { CanvasToolRenderingTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-anchor-capture-only")) { CanvasAnchorCaptureTests.Run(Assert); return 0; }
            if (args.Contains("--eyedropper-window-restore-only")) { EyedropperWindowRestoreTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-safety-dialog-runtime-only")) { CanvasSafetyDialogRuntimeTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-safety-dialog-preview")) { CanvasSafetyDialogRuntimeTests.RunPreview(Assert); return 0; }
            if (args.Contains("--canvas-safety-resolution-only")) { CanvasSafetyResolutionTests.Run(Assert); return 0; }
            if (args.Contains("--native-window-progress-only")) { NativeWindowProgressTests.Run(Assert); return 0; }
            if (args.Contains("--perspective-safety-only")) { PerspectiveSafetyInputTests.Run(Assert); CanvasSafetyResolutionTests.Run(Assert); GeometrySafetySnapshotTests.Run(Assert); PerspectiveSafetyCommandTests.Run(Assert); return 0; }
            if (args.Contains("--startup-dialog-only")) { StartupDialogTests.Run(Assert); return 0; }
            if (args.Contains("--project-open-dispatch-only")) { ProjectOpenDispatchTests.Run(Assert); return 0; }
            if (args.Contains("--project-open-mode-only")) { ProjectOpenModeTests.Run(Assert); return 0; }
            if (args.Contains("--prefab-open-mode-only")) { ProjectOpenModeTests.Run(Assert, startWithPrefab: true); return 0; }
            if (args.Contains("--subproject-canvas-view-only")) { SubprojectCanvasViewTests.Run(Assert); return 0; }
            if (args.Contains("--independent-canvas-extent-only")) { IndependentCanvasExtentTests.Run(Assert); return 0; }
            if (args.Contains("--persistent-root-selector-only")) { GroupCanvasRootEditingTests.RunPersistentRoots(Assert, args.SkipWhile(a => a != "--persistent-root-selector-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--depth-occlusion-ui-only")) { DepthOcclusionUiRuntimeTests.Run(Assert); return 0; }
            if (args.Contains("--depth-occlusion-only")) { DepthOcclusionSettingsTests.Run(Assert); DepthOcclusionInteractionTests.Run(Assert); return 0; }
            if (args.Contains("--billboard-only")) { BillboardControllerTests.Run(Assert); return 0; }
            if (args.Contains("--billboard-screen-only")) { BillboardScreenCreationTests.Run(Assert); return 0; }
            if (args.Contains("--billboard-logical-only")) { BillboardLogicalCreationTests.Run(Assert); return 0; }
            if (args.Contains("--billboard-handoff-only")) { ScreenBillboardDesktopTests.Run(Assert, checkEscape: false, handoffOnly: true); return 0; }
            if (args.Contains("--container-billboard-only")) { ContainerBillboardAppTests.Run(Assert); return 0; }
            if (args.Contains("--container-billboard-ui-only")) { ContainerBillboardEvidence.Ui(Assert, args.Last()); return 0; }
            if (args.Contains("--container-billboard-performance-only")) { ContainerBillboardEvidence.Performance(Assert, args.Last()); return 0; }
            if (args.Contains("--screen-billboard-desktop-only")) { ScreenBillboardDesktopTests.Run(Assert); return 0; }
            if (args.Contains("--screen-billboard-preview-only")) { ScreenBillboardDesktopTests.Run(Assert, checkEscape: false); return 0; }
            if (args.Contains("--screen-draft-preview-only")) { ScreenDraftPreviewTests.Run(Assert); return 0; }
            if (args.Contains("--presentation-preview-only")) { PresentationPreviewTests.Run(Assert); return 0; }
            if (args.Contains("--presentation-privacy-only")) { PresentationKeyboardPrivacyProbeTests.Run(Assert); return 0; }
            if (args.Contains("--presentation-runtime-only")) { PresentationRuntimeTests.Run(Assert); return 0; }
            if (args.Contains("--presentation-native-only")) { PresentationNativeInputTests.Run(Assert); return 0; }
            if (args.Contains("--presentation-desktop-only") || args.Contains("--presentation-desktop-rework-only"))
            { string flag = args.Contains("--presentation-desktop-rework-only") ? "--presentation-desktop-rework-only" : "--presentation-desktop-only";
                PresentationDesktopReworkTests.Run(Assert, args.SkipWhile(a => a != flag).Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--presentation-capture-only")) { PresentationCaptureTests.Run(Assert); return 0; }
            if (args.Contains("--presentation-privacy-gate-only")) { PresentationPrivacyGateTests.Run(Assert); return 0; }
            if (args.Contains("--window-source-ui-only")) { WindowSourceUiTests.Run(Assert, args.SkipWhile(a => a != "--window-source-ui-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--window-preview-only")) { WindowPreviewTests.Run(Assert); return 0; }
            if (args.Contains("--window-source-runtime-only")) { WindowSourceRuntimeTests.Run(Assert); return 0; }
            if (args.Contains("--window-source-replace-only")) { WindowSourceImageReplaceTests.Run(Assert); return 0; }
            if (args.Contains("--window-source-insertion-only")) { WindowSourceInsertionTests.Run(Assert); return 0; }
            if (args.Contains("--window-source-persistence-only")) { Task.Run(() => WindowSourcePersistenceTests.RunAsync(Assert)).GetAwaiter().GetResult(); return 0; }
            if (args.Contains("--window-source-desktop-only")) { WindowSourceDesktopTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-transition-only")) { ForegroundPresentationTests.Run(Assert, transitions: true); return 0; }
            if (args.Contains("--window-crop-focus-native-only")) { WindowSourceCommandTests.Run(Assert, args.SkipWhile(a => a != "--window-crop-focus-native-only").Skip(1).FirstOrDefault(), focusOnly: true); return 0; }
            if (args.Contains("--window-source-persistence-desktop-only")) { WindowSourcePersistenceDesktopTests.Run(Assert, args.SkipWhile(a => a != "--window-source-persistence-desktop-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--window-source-guard-only")) { WindowSourceOperationGuardTests.Run(Assert); return 0; }
            if (args.Contains("--layer-creation-desktop-only")) { WindowSourceCommandTests.Run(Assert, args.SkipWhile(a => a != "--layer-creation-desktop-only").Skip(1).FirstOrDefault(), creationOnly: true); return 0; }
            if (args.Contains("--window-source-commands-desktop-only")) { WindowSourceCommandTests.Run(Assert, args.SkipWhile(a => a != "--window-source-commands-desktop-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--window-source-document-boundary-only")) { WindowSourceDocumentBoundaryTests.Run(Assert, args.SkipWhile(a => a != "--window-source-document-boundary-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--window-source-prefab-binding-only")) { WindowSourcePrefabBindingTests.Run(Assert, args.SkipWhile(a => a != "--window-source-prefab-binding-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--window-raster-capture-only")) { WindowRasterCaptureTests.Run(Assert); return 0; }
            if (args.Contains("--billboard-creation-only")) { BillboardCreationTests.Run(Assert); return 0; }
            if (args.Contains("--billboard-audit-only")) { BillboardInteractionAuditTests.Run(Assert); return 0; }
            if (args.Contains("--billboard-ui-runtime-only")) { BillboardUiRuntimeTests.Run(Assert); return 0; }
            if (args.Contains("--billboard-canvas-runtime-only")) { BillboardCanvasRuntimeTests.Run(Assert); return 0; }
            if (args.FirstOrDefault(a=>a.StartsWith("--round2-ui-")) is { } round2) { Round2UiTests.Run(Assert,round2[12..]); return 0; }
            if (args.Contains("--round2-canvas-only")) {Round2CanvasTests.Run(Assert);return 0;}
            if (args.Contains("--preview4-canvas-only")) { Preview4CanvasTests.Run(Assert); return 0; }
            if (args.Contains("--preview4-settings-only")) { Preview4SettingsTests.Run(Assert); LauncherGestureStateTests.Run(Assert); return 0; }
            if (args.Contains("--preview4-menu-only")) { Preview4MenuTests.Run(Assert, true); LauncherMenuTests.Run(Assert); return 0; }
            if (args.Contains("--move-into-view-only")) { MoveIntoViewTests.Run(Assert); return 0; }
            if (args.Contains("--move-into-view-runtime-only")) { NativeInputRoutingFixture.Run(Assert, "move-into-view"); return 0; }
            if (args.Contains("--round2-stamps-runtime-only")) { NativeInputRoutingFixture.Run(Assert, "round2-stamps"); return 0; }
            if (args.Contains("--preview4-menu-runtime-only")) { NativeInputRoutingFixture.Run(Assert, "preview4-menu"); return 0; }
            if (args.Contains("--avatar-right-release-only")) { NativeInputRoutingFixture.Run(Assert, "avatar-right-release"); return 0; }
            if (args.Contains("--root-menu-layer-only")) { NativeInputRoutingFixture.Run(Assert, "root-menu-layer"); return 0; }
            if (args.Contains("--monitor-presentation-only")) { MonitorPresentationRecoveryTests.Run(Assert); return 0; }
            if (args.Contains("--monitor-canvas-origin-only")) { MonitorCanvasOriginTests.Run(Assert); return 0; }
            if (args.Contains("--monitor-window-placement-only")) { MonitorWindowPlacementTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-layout-regression-only")) { CanvasLayoutRegressionTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-hidden-refresh-only")) { CanvasHiddenRefreshTests.Run(Assert); return 0; }
            if (args.Contains("--preview4-settings-runtime-only")) { NativeInputRoutingFixture.Run(Assert, "preview4-settings"); return 0; }
            if (args.Contains("--preview4-properties-only")) { Preview4PropertiesTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-commands-runtime-only")) { NativeInputRoutingFixture.Run(Assert, "canvas-commands"); return 0; }
            if (args.Contains("--shortcut-matrix-runtime-only")) { NativeInputRoutingFixture.Run(Assert, "shortcut-matrix"); return 0; }
            if (args.Contains("--shortcut-surfaces-only")) { ShortcutSurfaceRoutingTests.Run(Assert); return 0; }
            if (args.Contains("--aux-shortcuts-only")) { AuxiliaryShortcutRoutingTests.Run(Assert); return 0; }
            if (args.Contains("--aux-shortcut-runtime-only")) { NativeInputRoutingFixture.Run(Assert, "aux-shortcut-runtime"); return 0; }
            if (args.Contains("--phase2-windows-runtime-only")) { NativeInputRoutingFixture.Run(Assert, "phase2-windows"); return 0; }
            if (args.Contains("--phase3-canvas-escape-only")) { NativeInputRoutingFixture.Run(Assert, "phase3-canvas-escape"); return 0; }
            if (args.Contains("--phase2-save-runtime-only")) { NativeInputRoutingFixture.Run(Assert, "phase2-save"); return 0; }
            if (args.Contains("--phase2-focus-runtime-only")) { NativeInputRoutingFixture.Run(Assert, "phase2-focus"); return 0; }
            if (args.Contains("--phase2-creation-click-only")) { NativeInputRoutingFixture.Run(Assert, "phase2-creation-click"); return 0; }
            if (args.Contains("--phase2-hidden-canvas-only")) { NativeInputRoutingFixture.Run(Assert, "phase2-hidden"); return 0; }
            if (args is ["--selection-frames-only", var outputDirectory]) { GroupCanvasRootEditingTests.SelectionFrames(Assert, outputDirectory); return 0; }
            if (args.Contains("--phase2-selection-only")) { Phase2SelectionTests.Run(Assert); return 0; }
            if (args.Contains("--workspace-controller-only")) { WorkspaceToolControllerTests.Run(Assert); return 0; }
            if (args.Contains("--phase2-color-window-only")) { Phase2ColorWindowTests.Run(Assert); return 0; }
            if (args.Contains("--phase2-render-only")) { Phase2RenderTests.Run(Assert); return 0; }
            if (args.Contains("--phase3-preview-investigation")) { Phase3PreviewInvestigation.Run(Assert); return 0; }
            if (args.Contains("--phase3-preview-routing-investigation")) { Phase3PreviewRuntimeInvestigation.Run(Assert); return 0; }
            if (args.Contains("--phase3-screenclip-probe")) return Phase3ScreenClipProbe.Run();
            if (args.Contains("--phase3-window-band-inventory")) { Phase3ScreenClipProbe.Inventory(); return 0; }
            if (args.Contains("--phase3-screenclip-observe")) { Phase3ScreenClipProbe.Observe(); return 0; }
            if (args.Contains("--phase3-band-transfer-probe")) { Phase3ScreenClipProbe.BandTransfer(); return 0; }
            if (args.Contains("--phase3-system-screenshot-only")) { Phase3SystemScreenshotTests.Run(Assert); return 0; }
            if (args.Contains("--third-party-screenshot-only")) { Phase3SystemScreenshotTests.Run(Assert, captureProcess: "ShareX"); return 0; }
            if (args.Contains("--phase3-screenclip-receiver")) { Phase3ScreenClipProbe.Receiver(); return 0; }
            if (args.Contains("--brush-preview-only")) { BrushPreviewTests.Run(Assert); return 0; }
            if (args.Contains("--preview-animation-schedule-only")) { PreviewAnimationScheduleTests.Run(Assert); return 0; }
            if (args.Contains("--unified-preview-performance-only")) { UnifiedPreviewPerformanceTests.Run(Assert); return 0; }
            if (args.Contains("--unified-preview-blocked-only")) { UnifiedPreviewPerformanceTests.RunBlockedOnly(Assert); return 0; }
            if (args.Contains("--unified-preview-blocked-enhanced-only")) { UnifiedPreviewPerformanceTests.RunBlockedOnly(Assert, true); return 0; }
            if (args.Contains("--unified-preview-correctness-only")) { UnifiedPreviewCorrectnessTests.Run(Assert); return 0; }
            if (args.Contains("--unified-preview-enhanced-performance-only")) { UnifiedPreviewPerformanceTests.Run(Assert, true); return 0; }
            if (args.Contains("--async-preview-freeze-only")) { AsyncPreviewFreezeTests.Run(Assert); return 0; }
            if (args.Contains("--unified-preview-visual-fixture")) { UnifiedPreviewVisualFixture.Run(Assert); return 0; }
            if (args.Contains("--phase2-render-runtime-only")) { NativeInputRoutingFixture.Run(Assert, "phase2-render"); return 0; }
            if (args.Contains("--input-method-ui-runtime-only")) { NativeInputRoutingFixture.Run(Assert, "input-method-ui"); return 0; }
            if (args.Contains("--temporary-move-controller-only")) { TemporaryMoveControllerTests.Run(Assert); return 0; }
            if (args.Contains("--selection-shortcut-regression-only")) { SelectionShortcutRegressionTests.Run(Assert); return 0; }
            if (args.Contains("--additional-shortcuts-only")) { AdditionalShortcutTests.Run(Assert); return 0; }
            if (args.Contains("--text-tool-transforms-only")) { TextToolTransformTests.Run(Assert); return 0; }
            if (args.Contains("--properties-click-sequence-only")) { PropertiesClickSequenceTests.Run(Assert); return 0; }
            if (args.Contains("--preview4-shift-only")) { Preview4ShiftTests.Run(Assert); return 0; }
            if (args.Contains("--preview4-drag-only")) { Preview4DragTests.Run(Assert); return 0; }
            if (args.Contains("--layer-drag-dpi-only")) { LayerDragDpiTests.Run(Assert); return 0; }
            if (args.Contains("--preview4-drag-runtime-only")) { Preview4DragRuntimeFixture.Run(Assert); return 0; }
            if (args.Contains("--preview4-shift-runtime-only")) { InlineTextRuntimeFixture.Run(Assert,shifts:true); return 0; }
            if (args.Contains("--preview4-properties-runtime-only")) { InlineTextRuntimeFixture.Run(Assert,properties:true); return 0; }
            if (args.Contains("--inline-text-only")) { Preview4InlineTextTests.Run(Assert); return 0; }
            if (args.Contains("--inline-text-runtime-only")) { InlineTextRuntimeFixture.Run(Assert); return 0; }
            if (args.Contains("--inline-text-preview")) { InlineTextRuntimeFixture.Run(Assert,true); return 0; }
            if (args.Contains("--preview4-colors-only")) { Preview4ColorTests.Run(Assert); return 0; }
            if (args.Contains("--preview4-colors-runtime-only")) { Preview4ColorRuntimeFixture.Run(Assert); return 0; }
            if (args.Contains("--monitor-scope-only")) { MonitorScopeSettingsTests.Run(Assert); MonitorScopeRuntimeTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-presets-only")) { CanvasPresetTests.Run(Assert); CanvasSettingsControlTests.Run(Assert); return 0; }
            if (args.Contains("--canvas-texture-stroke-benchmark")) { CanvasTextureStrokeBenchmark.Run(); return 0; }
            if (args.Contains("--canvas-textures-only")) { CanvasTextureTests.Run(Assert, args.SkipWhile(a => a != "--canvas-textures-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--canvas-texture-picker-only")) { CanvasToolOptionsLifecycleTests.Run(Assert, exerciseNativeTexturePicker: true); return 0; }
            if (args.Contains("--stamp-shelf-only")) { Task.Run(() => StampShelfOrderingTests.RunAsync(Assert)).GetAwaiter().GetResult(); StampLibraryUiTests.Run(Assert); return 0; }
            if (args.Contains("--stamp-shelf-native-geometry-only")) { StampLibraryUiTests.RunNativeGeometry(Assert); return 0; }
            if (args.Contains("--shell-integration-only")) { Task.Run(() => ShellIntegrationTests.Run(Assert)).GetAwaiter().GetResult(); return 0; }
            if (args.Contains("--installer-registration-only")) { Task.Run(() => InstallerRegistrationTests.Run(Assert)).GetAwaiter().GetResult(); return 0; }
            if (args.Contains("--shell-runtime-only")) { ShellRuntimeFixture.Run(Assert); return 0; }
            if (args.Contains("--menu-acceptance-only")) { MenuAcceptanceTests.Run(Assert); return 0; }
            if (args.Contains("--avatar-menu-only")) { AvatarMenuGestureTests.Run(Assert); LauncherGestureStateTests.Run(Assert); return 0; }
            if (args.Contains("--welcome-focus-only")) { WelcomeForegroundTests.Run(Assert, false); return 0; }
            if (args.Contains("--welcome-focus-enhanced-only")) { WelcomeForegroundTests.Run(Assert, true); return 0; }
            if (args.Contains("--launcher-menu-only")) { LauncherMenuTests.Run(Assert); RetiredToolTests.Run(Assert); return 0; }
            if (args.Contains("--launcher-tab-runtime-only")) { NativeInputRoutingFixture.Run(Assert, "launcher-tab"); return 0; }
            if (args.Contains("--canvas-projection-preview")) { CanvasProjectionRuntimeFixture.Run(Assert, true); return 0; }
            if (args.Contains("--canvas-projection-runtime-only")) { CanvasProjectionRuntimeFixture.Run(Assert); return 0; }
            if (args.Contains("--perspective-input-only")) { PerspectiveInputTests.Run(Assert); CanvasCalibrationTests.Run(Assert); PerspectiveSafetyInputTests.Run(Assert); CanvasSafetyResolutionTests.Run(Assert); GeometrySafetySnapshotTests.Run(Assert); PerspectiveSafetyCommandTests.Run(Assert); return 0; }
            if (args.Contains("--session-capture-background-helper")) { SessionCaptureRoutingFixture.RunBackgroundHelper(args); return 0; }
            if (args.Contains("--focus-external-helper")) { FocusSessionRoutingFixture.RunExternalHelper(args); return 0; }
            if (args.Contains("--focus-session-only")) { FocusSessionRoutingFixture.Run(Assert); return 0; }
            if (args.Contains("--capture-selection-only")) { CaptureSelectionTests.Run(Assert); return 0; }
            if (args.Contains("--image-tools-only")) { ImageToolEligibilityTests.Run(Assert); ImageToolTargetTests.Run(Assert); WorkspaceToolControllerTests.Run(Assert); ImageEffectsAndCrop(); DocumentRegions(); return 0; }
            if (args.Contains("--clipboard-bitmap-only")) { ClipboardBitmapImportTests.Run(Assert, args.SkipWhile(a => a != "--clipboard-bitmap-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--image-import-only")) { ClipboardBitmapImportTests.Run(Assert); EncodedPngImportTests.Run(Assert); ImageDropTests.Run(Assert); return 0; }
            if (args.Contains("--image-drop-reader-only")) { ImageDropDataReaderTests.Run(Assert); return 0; }
            if (args.Contains("--gpu-settings-only")) { GpuSettingsTests.Run(Assert); LocalizationTests.Run(Assert); return 0; }
            if (args.Contains("--localization-only")) { LocalizationTests.Run(Assert); return 0; }
            if (args.Contains("--animation-integration-only")) { AnimatedImageIntegrationTests.Run(Assert); return 0; }
            if (args.Contains("--snapshot-image-only")) { SnapshotImageTests.Run(Assert); return 0; }
            if (args.Contains("--snapshot-coordinates-only")) { SnapshotCoordinateTests.Run(Assert); return 0; }
            if (args.Contains("--diagnostics-only")) { ApplicationDiagnosticsTests.Run(Assert); return 0; }
            if (args.Contains("--windows-compatibility-only")) { LegacyWindowsEffectsTests.Run(Assert); return 0; }
            if (args.Contains("--tool-state-store-only")) { ToolStateStoreTests.Run(Assert); return 0; }
            if (args.Contains("--layer-tool-actions-only")) { ToolWorkingStateTests.Run(Assert, layerActionsOnly: true); return 0; }
            if (args.Contains("--tool-state-only")) { ToolStateStoreTests.Run(Assert); ToolWorkingStateTests.Run(Assert); return 0; }
            if (args.Contains("--clear-canvas-only")) { NewCanvasButtonTests.Run(Assert); return 0; }
            if (args.Contains("--updates-client-only")) { Task.Run(() => GitHubUpdateClientTests.Run(Assert)).GetAwaiter().GetResult(); return 0; }
            if (args.Contains("--updates-recovery-only")) { Task.Run(() => UpdateRecoveryTests.Run(Assert)).GetAwaiter().GetResult(); return 0; }
            if (args.Contains("--update-installer-only")) { UpdateInstallerTests.Run(Assert); return 0; }
            if (args.Contains("--update-window-only")) { AppUpdateWindowTests.Run(Assert); return 0; }
            if (args.Contains("--update-startup-process-only")) { UpdateStartupProcessTests.Run(Assert); return 0; }
            if (args.Contains("--window-titles-only")) { WindowTitleTests.Run(Assert); return 0; }
            if (args.Contains("--panel-acceptance-only")) { PanelAcceptanceTests.Run(Assert); return 0; }
            if (args.Contains("--font-interaction-only")) { FontInteractionAcceptanceTests.Run(Assert); return 0; }
            if (args.Contains("--font-editing-only")) { FontEditingStateTests.Run(Assert); return 0; }
            if (args.Contains("--font-inspector-only")) { FontInspectorCommitTests.Run(Assert); return 0; }
            if (args.Contains("--window-focus-only")) { WindowFocusLifecycleTests.Run(Assert); return 0; }
            if (args.Contains("--caption-help-input-only")) { WindowFocusLifecycleTests.CaptionHelpInput(Assert); return 0; }
            if (args.Contains("--font-layout-only")) { FontLayoutRegressionTests.Run(Assert); return 0; }
            if (args.Contains("--popup-scrollbar-only")) { PopupScrollbarRegressionTests.Run(Assert); return 0; }
            if (args.Contains("--popup-opening-gesture-only")) { PopupOpeningGestureTests.Run(Assert); return 0; }
            if (args.Contains("--menu-escape-only")) { MenuEscapeLifecycleTests.Run(Assert); return 0; }
            if (args.Contains("--hidden-tool-properties-only")) { HiddenToolPropertiesTests.Run(Assert); return 0; }
            if (args.Contains("--tool-panel-hidden-only")) { ToolPanelVisibilityTests.Run(Assert); return 0; }
            if (args.Contains("--hidden-secondary-panels-only")) { HiddenSecondaryPanelsTests.Run(Assert); return 0; }
            if (args.Contains("--popup-acceptance-only")) { PopupInteractionAcceptanceTests.Run(Assert); return 0; }
            if (args.Contains("--popup-window-acceptance-only")) { NativeInputRoutingFixture.Run(Assert,"popup-window-acceptance"); return 0; }
            if (args.Contains("--theme-acceptance-only")) { ThemeAcceptanceTests.Run(Assert); return 0; }
            if (args.Contains("--theme-menu-only")) { ThemeMenuRegressionTests.Run(Assert); return 0; }
            if (args.Contains("--menu-layer-only")) { MenuLayerAndPanelSizeTests.Run(Assert,false); return 0; }
            if (args.Contains("--panel-minimum-only")) { MenuLayerAndPanelSizeTests.Run(Assert,true); return 0; }
            if (args.Contains("--preset-isolation-only")) { PresetIsolationTests.Run(Assert); return 0; }
            if (args.Contains("--palette-layout-only")) { PaletteLayoutTests.Run(Assert); return 0; }
            if (args.Contains("--color-popup-ownership-only")) { ColorPopupOwnershipTests.Run(Assert); return 0; }
            if (args is ["--color-popup-ownership-preview", var colorPopupOutput, var colorPopupBackend])
            { ColorPopupOwnershipTests.Preview(colorPopupOutput, colorPopupBackend == "overlay"); return 0; }
            if (args.Contains("--preset-selection-appearance-only")) { PresetSelectionAppearanceTests.Run(Assert); return 0; }
            if (args.Contains("--feedback4-geometry-only")) { Feedback4GeometryTests.Run(Assert); return 0; }
            if (args.Contains("--feedback4-panels-only")) { NativeInputRoutingFixture.Run(Assert, "feedback4-panels"); return 0; }
            if (args.Contains("--feedback4-workspace-only")) { NativeInputRoutingFixture.Run(Assert, "feedback4-workspace"); return 0; }
            if (args.Contains("--live-effect-stamp-only")) { Task.Run(() => LiveEffectStampTests.RunAsync(Assert)).GetAwaiter().GetResult(); return 0; }
            if (args.Contains("--tool-options-keyboard-only")) { ToolOptionsKeyboardRouteTests.Run(Assert); return 0; }
            if (args.Contains("--tile-interaction-only")) { TileInteractionTests.Run(Assert); TileDragReorderTests.Run(Assert); return 0; }
            if (args.Contains("--tile-drag-only")) { TileDragReorderTests.Run(Assert); return 0; }
            if (args.Contains("--feedback4-options-only")) { Feedback4OptionsTests.Run(Assert); return 0; }
            if (args.Contains("--settings-window-only")) { SettingsWindowFixture.Run(Assert); return 0; }
            if (args.Contains("--corner-client-only")) { CornerClientTests.Run(Assert); return 0; }
            if (args.Contains("--lcd-only")) { LcdPaletteTests.Run(Assert); return 0; }
            if (args.Contains("--stamp-library-ui-only")) { StampLibraryUiTests.Run(Assert); return 0; }
            if (args.Contains("--stamp-library-theme-only")) { StampLibraryThemeTests.Run(Assert, args.SkipWhile(a => a != "--stamp-library-theme-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--inspector-geometry-visibility-only")) { InspectorGeometryVisibilityTests.Run(Assert); return 0; }
            if (args.Contains("--inspector-only")) { InspectorTests.Run(Assert); return 0; }
            if (args.Contains("--inspector-hidden-only")) { InspectorVisibilityLifecycleTests.Run(Assert); return 0; }
            if (args.Contains("--inspector-behavior-only")) { InspectorScrubTests.Run(Assert); InspectorLiveTests.Run(Assert); InspectorColorTests.Run(Assert); BillboardInspectorTests.Run(Assert); return 0; }
            if (args.Contains("--inspector-validation-only")) { InspectorValidationLifecycleTests.Run(Assert,windowLifecycle:true); return 0; }
            if (args.Contains("--inspector3-only")) { InspectorFeedbackTests.Run(Assert); return 0; }
            if (args.Contains("--tool-icons-only")) { ToolParameterIconTests.Run(Assert); return 0; }
            if (args.Contains("--feedback-options-only")) { OptionsFeedbackTests.Run(Assert); return 0; }
            if (args.Contains("--colors3-only")) { Feedback3ColorTests.Run(Assert); return 0; }
            if (args.Contains("--number-bounds-only")) { NumberBoundsTests.Run(Assert); return 0; }
            if (args.Contains("--native-input-routing-only")) { NativeInputRoutingFixture.Run(Assert); return 0; }
            if (args.Contains("--stamp-selection-only")) { StampSelectionIntegrationTests.Run(Assert); return 0; }
            if (args.Contains("--toolbar-header-only")) { ToolbarAcceptanceTests.Run(Assert, headerOnly: true); return 0; }
            if (args.Contains("--toolbar-icon-centering-only")) { ToolbarIconCenteringTests.Run(Assert); return 0; }
            if (args.Contains("--toolbar2-only")) { ToolbarAcceptanceTests.Run(Assert); return 0; }
            if (args.Contains("--creation-selection-only")) { CreationSelectionTests.Run(Assert); return 0; }
            if (args.Contains("--click-placement-threshold-only")) { ClickPlacementThresholdTests.Run(Assert); return 0; }
            if (args.Contains("--drag-sized-objects-only")) { DragSizedObjectsTests.Run(Assert); return 0; }
            if (args.Contains("--stamp-preview-only")) { StampPreviewTests.Run(Assert); return 0; }
            if (args.Contains("--billboard-stamp-preview-only")) { BillboardStampPreviewTests.Run(Assert); return 0; }
            if (args.Contains("--emoji-only"))
            {
                EmojiTests.Run(Assert, args.SkipWhile(arg => arg != "--emoji-only").Skip(1).FirstOrDefault());
                return 0;
            }
            if (args.Contains("--emoji-font-download-only"))
            {
                EmojiFontDownloadTests.Run(Assert, args.SkipWhile(arg => arg != "--emoji-font-download-only").Skip(1).First());
                return 0;
            }
            if (args.Contains("--emoji-text-fonts-only"))
            {
                var paths = args.SkipWhile(arg => arg != "--emoji-text-fonts-only").Skip(1).ToArray();
                EmojiFontDownloadTests.ManagedTextFonts(Assert, paths[0], paths[1]);
                return 0;
            }
            if (args.Contains("--layer-names-only")) { LayerRenameTests.Run(Assert); return 0; }
            if (args.Contains("--layer-row-polish-only")) { LayerRowPolishTests.Run(Assert, args.SkipWhile(a => a != "--layer-row-polish-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--project-drop-only")) { ProjectDropIntegrationTests.Run(Assert, args.SkipWhile(a => a != "--project-drop-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--canvas-content-import-only")) { Task.Run(() => CanvasContentImportTests.RunAsync(Assert, args.SkipWhile(a => a != "--canvas-content-import-only").Skip(1).FirstOrDefault())).GetAwaiter().GetResult(); return 0; }
            if (args.Contains("--canvas-content-import-desktop-only")) { CanvasContentImportDesktopTests.Run(Assert, args.SkipWhile(a => a != "--canvas-content-import-desktop-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--stamp-placement-names-only")) { Task.Run(() => StampPlacementNamesTests.RunAsync(Assert)).GetAwaiter().GetResult(); return 0; }
            if (args.Contains("--stamp-placement-request-only")) { Task.Run(() => StampPlacementRequestTests.RunAsync(Assert)).GetAwaiter().GetResult(); return 0; }
            if (args.Contains("--welcome-only")) { WelcomeSessionTests.Run(Assert); HotkeyHintTests.Run(Assert); return 0; }
            if (args.Contains("--session-lifecycle-only")) { SessionLifecycleFixture.Run(Assert); return 0; }
            if (args.Contains("--window-layout-only")) { WindowLayoutFixture.Run(Assert); return 0; }
            if (args.Contains("--icons-only")) { AppIconTests.Run(Assert); return 0; }
            if (args.Contains("--launcher-position-only")) { LauncherPositionTests.Run(Assert); return 0; }
            if (args.Contains("--window-reveal-only")) { WindowRevealGateTests.RunState(Assert); bool pixels = WindowRevealGateTests.Run(Assert); WindowRevealGateTests.RunCanvasTextInput(Assert); WindowRevealGateTests.RunPopupOpenFailure(Assert); WindowRevealGateTests.RunOverlayPopupConstructionFailure(Assert); WindowRevealGateTests.RunSession(Assert); return pixels ? 0 : 3; }
            if (args.Contains("--canvas-text-input-only")) { WindowRevealGateTests.RunCanvasTextInput(Assert); return 0; }
            if (args.Contains("--tray-gestures-only")) { TrayLauncherGestureTests.Run(Assert); return 0; }
            if (args.Contains("--toolbar-only")) { LauncherGestureStateTests.Run(Assert); TrayLauncherGestureTests.Run(Assert); ToolbarInteractionTests.Run(Assert); return 0; }
            if (args.Contains("--window-chrome-only")) { WindowChromeTests.Run(Assert); return 0; }
            if (args.Contains("--panel-ui-only"))
            {
                WindowChromeTests.Run(Assert); InspectorTests.Run(Assert); ThemeTests.Run(Assert); return 0;
            }
            if (args.Contains("--recovery-only")) { Task.Run(() => WorkspaceRecoveryHistoryTests.RunAsync(Assert)).GetAwaiter().GetResult(); return 0; }
            if (args.Contains("--workspace-preview-only")) { WorkspacePreviewTests.RunAsync(Assert).GetAwaiter().GetResult(); return 0; }
            if (args.Contains("--clipboard-only")) { ObjectClipboardTests.Run(Assert); return 0; }
            if (args.Contains("--clipboard-busy-only")) { ClipboardBusyTests.Run(Assert); return 0; }
            if (args.Contains("--tool-options-input-only")) { ToolOptionsInputFixture.Run(Assert); return 0; }
            if (args.Contains("--tool-options-only")) { ToolOptionsPanelTests.Run(Assert); return 0; }
            if (args.Contains("--tool-compatibility-only")) { ToolCompatibilityTests.Run(Assert); return 0; }
            if (args.Contains("--official-preset-design-only")) { OfficialPresetDesignTests.Run(Assert, args.SkipWhile(a => a != "--official-preset-design-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--custom-symbols-only")) { CustomSymbolTests.Run(Assert); return 0; }
            if (args.Contains("--symbol-style-presets-only")) { SymbolStylePresetTests.Run(Assert); return 0; }
            if (args.Contains("--capture-aspect-policy-only")) { CaptureAspectPolicyTests.Run(Assert, args.SkipWhile(a => a != "--capture-aspect-policy-only").Skip(1).FirstOrDefault()); return 0; }
            if (args.Contains("--aspect-policy-only")) { AspectPolicyRegressionTests.Run(Assert); AspectInspectorRegressionTests.Run(Assert); return 0; }
            if (args.Contains("--aspect-inspector-only")) { AspectInspectorRegressionTests.Run(Assert); return 0; }
            if (args.Contains("--number-start-link-only")) { NumberStartLinkTests.Run(Assert); return 0; }
            if (args.Contains("--complete-presets-only")) { CompletePresetContractTests.Run(Assert); return 0; }
            if (args is ["--tool-preset-audit", var auditOutput]) { ToolPresetAuditTests.Run(Assert, auditOutput); return 0; }
            if (args.Contains("--presets-only")) { ToolPresetAndColorTests.Run(Assert); return 0; }
            if (args.Contains("--stamps-only")) { Task.Run(() => StampLibraryTests.RunAsync(Assert)).GetAwaiter().GetResult(); return 0; }
            if (args.Contains("--data-remediation-only")) { DataRemediationTests.Run(Assert); return 0; }
            LocalizationTests.Run((name, condition) => Assert(name, condition));
            StyleVariantTests.Run(Assert);
            ToolStyleCoverageTests.Run(Assert);
            GroupControllerTests.Run(Assert);
            SubprojectCanvasViewTests.Run(Assert);
            IndependentCanvasExtentTests.Run(Assert);
            CanvasViewingTests.Run(Assert);
            CanvasFeedbackTests.Run(Assert);
            ProjectPreviewNavigationTests.Run(Assert);
            CanvasApplyTests.Run(Assert);
            RootCanvasIntegrationTests.Run(Assert);
            RootCanvasIndicatorTests.Run(Assert);
            NodeControllerAuditTests.Run(Assert);
            OfficialPresetDesignTests.Run(Assert);
            CustomSymbolTests.Run(Assert);
            SymbolStylePresetTests.Run(Assert);
            CaptureAspectPolicyTests.Run(Assert);
            NumberStartLinkTests.Run(Assert);
            NumberSequenceTests.Run(Assert);
            DepthOcclusionSettingsTests.Run(Assert); DepthOcclusionInteractionTests.Run(Assert);
            Round2CanvasTests.Run(Assert);
            foreach(string group in new[]{"colors","welcome","pins","logo","text"})Round2UiTests.Run(Assert,group);
            Preview4CanvasTests.Run(Assert);
            Preview4InlineTextTests.Run(Assert);
            TextToolTransformTests.Run(Assert);
            Preview4PropertiesTests.Run(Assert);
            MenuAcceptanceTests.Run(Assert);
            WindowTitleTests.Run(Assert);
            if (args.Contains("--background-regression"))
                Console.WriteLine("SKIP native avatar capture fixture on the isolated desktop; verify separately with --avatar-menu-only.");
            else AvatarMenuGestureTests.Run(Assert);
            PropertyVisualTests.Run(Assert);
            SegmentedChoiceTests.Run(Assert);
            ColorRobustnessTests.Run(Assert);
            ColorClipboardTests.Run(Assert); ColorClipboardMenuTests.Run(Assert);
            ColorPickerVisualTests.Run(Assert);
            WindowRobustnessTests.Run(Assert);
            PreviewRequestRecoveryTests.Run(Assert);
            PresentedPickingTests.Run(Assert);
            // Earlier HWND fixtures may leave a Dispatcher synchronization context.
            // This storage-only async suite must not capture the UI thread which waits for it.
            Task.Run(() => ArchiveWorkerTests.RunAsync(Assert)).GetAwaiter().GetResult();
            if (args.Contains("--background-regression"))
                Console.WriteLine("SKIP desktop-composition cue fixture on the isolated desktop; verify separately with --property-changes-only.");
            else PropertyChangeRegionTests.Run(Assert);
            WindowSpacingTests.Run(Assert);
            ShortcutSystemTests.Run(Assert);
            TemporaryMoveControllerTests.Run(Assert);
            PropertiesClickSequenceTests.Run(Assert);
            ShortcutSurfaceRoutingTests.Run(Assert);
            AuxiliaryShortcutRoutingTests.Run(Assert);
            Preview4ShiftTests.Run(Assert);
            Preview4DragTests.Run(Assert);
            Preview4SettingsTests.Run(Assert);
            ToolbarScreenBoundsTests.Run(Assert);
            Preview4MenuTests.Run(Assert);
            Preview4ColorTests.Run(Assert);
            CanvasPresetTests.Run(Assert);
            CanvasTextureTests.Run(Assert);
            CanvasIndependentUiTests.Run(Assert);
            GroupedPreviewTests.Run(Assert);
            GroupedCreationTests.Run(Assert);
            GroupedRecoveryTests.Run(Assert);
            PrefabInstanceBoundaryTests.Run(Assert);
            PrefabPreviewTests.Run(Assert);
            EffectScopeRequestTests.Run(Assert);
            Task.Run(() => StampShelfOrderingTests.RunAsync(Assert)).GetAwaiter().GetResult();
            Task.Run(() => ShellIntegrationTests.Run(Assert)).GetAwaiter().GetResult();
            Task.Run(() => InstallerRegistrationTests.Run(Assert)).GetAwaiter().GetResult();
            OverlayProtectionTests.Run(Assert);
            LauncherMenuTests.Run(Assert); RetiredToolTests.Run(Assert);
            BillboardControllerTests.Run(Assert); BillboardCreationTests.Run(Assert); BillboardScreenCreationTests.Run(Assert); BillboardLogicalCreationTests.Run(Assert); ScreenDraftPreviewTests.Run(Assert);
            ContainerBillboardAppTests.Run(Assert);
            PresentationPreviewTests.Run(Assert);
            ForegroundPresentationTests.Run(Assert);
            PresentationKeyboardStateTests.Run(Assert);
            PresentationChordSequenceTests.Run(Assert);
            PresentationPhysicalStateTests.Run(Assert);
            PointerPresentationToolTests.Run(Assert);
            PresentationEditingInputRouteTests.Run(Assert);
            PresentationScopeRuntimeTests.Run(Assert);
            PresentationInspectorPersistenceTests.Run(Assert);
            PresentationKeyboardPrivacyProbeTests.Run(Assert); PresentationPrivacyGateTests.Run(Assert); PresentationRuntimeTests.Run(Assert); PresentationCaptureTests.Run(Assert);
            WindowSourceUiTests.Run(Assert);
            WindowPreviewTests.Run(Assert);
            WindowSourceRuntimeTests.Run(Assert);
            WindowSourceImageReplaceTests.Run(Assert);
            WindowSourceInsertionTests.Run(Assert);
            Task.Run(() => WindowSourcePersistenceTests.RunAsync(Assert)).GetAwaiter().GetResult();
            WindowSourceOperationGuardTests.Run(Assert);
            WindowRasterCaptureTests.Run(Assert);
            PerspectiveInputTests.Run(Assert); CanvasCalibrationTests.Run(Assert);
            PerspectiveSafetyInputTests.Run(Assert); CanvasSafetyResolutionTests.Run(Assert);
            ProjectionUnsafeHoverTests.Run(Assert);
            CanvasToolInteractionTests.Run(Assert);
            CanvasAnchorCaptureTests.Run(Assert, geometryOnly: true);
            CanvasGuideUiTests.Run(Assert);
            CanvasToolRenderingTests.Run(Assert);
            RetainedBillboardInteractionTests.Run(Assert);
            GeometrySafetySnapshotTests.Run(Assert); PerspectiveSafetyCommandTests.Run(Assert);
            GpuSettingsTests.Run(Assert);
            OverlayModeTests.Run(Assert);
            ApplicationDiagnosticsTests.Run(Assert);
            AuditUxTests.Run(Assert);
            PresetHistoryTests.Run(Assert);
            PresetHistoryKeyboardTests.Run(Assert);
            EngineeringAuditTests.Run(Assert);
            NewCanvasButtonTests.Run(Assert);
            CanvasWorkflowRegressionTests.NewCanvas(Assert);
            CanvasWorkflowRegressionTests.PresetSelection(Assert);
            WelcomeSessionTests.Run(Assert);
            Task.Run(() => GitHubUpdateClientTests.Run(Assert)).GetAwaiter().GetResult();
            UpdateInstallerTests.Run(Assert);
            UpdateStartupProcessTests.Run(Assert);
            UpdateCacheTests.Run(Assert);
            UpdateProcessRecoveryTests.Run(Assert);
            Task.Run(() => UpdateRecoveryTests.Run(Assert)).GetAwaiter().GetResult();
            AppUpdateWindowTests.Run(Assert);
            LayerRenameTests.Run(Assert);
            LocateSelectionTests.Run(Assert);
            LayerExperienceTests.Run(Assert);
            CanvasSystemsFixTests.Run(Assert);
            CanvasUiUxTests.Run(Assert);
            GridCountPickerTests.Run(Assert);
            TooltipLifecycleTests.Run(Assert);
            LayerRoundTwoTests.Run(Assert);
            CanvasModeSwitchTests.Run(Assert);
            ScopeNavigationTests.Run(Assert);
            PrefabUiTests.Run(Assert);
            PrefabOwnerPreviewTests.Run(Assert);
            EmojiTests.Run(Assert);
            CreationSelectionTests.Run(Assert);
            ClickPlacementThresholdTests.Run(Assert);
            DragSizedObjectsTests.Run(Assert);
            AspectPolicyRegressionTests.Run(Assert);
            AspectInspectorRegressionTests.Run(Assert);
            CaptureSelectionTests.Run(Assert);
            SnapshotImageTests.Run(Assert);
            ImageOutsideStrokeTests.Run(Assert);
            SnapshotCoordinateTests.Run(Assert);
            Feedback4GeometryTests.Run(Assert);
            StampPreviewTests.Run(Assert);
            BillboardStampPreviewTests.Run(Assert);
            HotkeyHintTests.Run((name, condition) => Assert(name, condition));
            InlineTextEditSafetyTests.Run((name, condition) => Assert(name, condition));
            CaptureViewportPlacementTests.Run((name, condition) => Assert(name, condition));
            MoveIntoViewTests.Run((name, condition) => Assert(name, condition));
            ImageToolTargetTests.Run((name, condition) => Assert(name, condition));
            WorkspaceToolControllerTests.Run(Assert);
            ToolCompatibilityTests.Run(Assert);
            ImageDropTests.Run((name, condition) => Assert(name, condition));
            ImageDropDataReaderTests.Run((name, condition) => Assert(name, condition));
            AnimatedImageIntegrationTests.Run(Assert);
            ObjectClipboardTests.Run(Assert);
            ClipboardBitmapImportTests.Run(Assert);
            LauncherGestureStateTests.Run(Assert);
            ToolbarInteractionTests.Run(Assert);
            ToolbarOpacitySliderTests.Run(Assert);
            CompletePresetContractTests.Run(Assert);
            ToolWorkingStateTests.Run(Assert, layerActionsOnly: true);
            ToolPresetAndColorTests.Run(Assert);
            PresetFallbackTests.Run(Assert);
            PresetSizingCompatibilityTests.Run(Assert);
            ConfigurationCompatibilityTests.Run(Assert);
            CanonicalToolAppearanceTests.Run(Assert);
            PresentationUiTests.Run(Assert);
            ToolStateStoreTests.Run(Assert);
            PresetIsolationTests.Run(Assert);
            ToolOptionsPanelTests.Run(Assert);
            Feedback4OptionsTests.Run(Assert);
            PaletteLayoutTests.Run(Assert);
            ColorPopupOwnershipTests.Run(Assert);
            PresetSelectionAppearanceTests.Run(Assert);
            ToolOptionsKeyboardRouteTests.Run(Assert);
            DataRemediationTests.Run(Assert);
            Task.Run(() => StampLibraryTests.RunAsync(Assert)).GetAwaiter().GetResult();
            Task.Run(() => LiveEffectStampTests.RunAsync(Assert)).GetAwaiter().GetResult();
            Task.Run(() => StampPlacementRequestTests.RunAsync(Assert)).GetAwaiter().GetResult();
            EncodedPngImportTests.Run((name, condition) => Assert(name, condition));
            CreationTools(); SelectionAndTransforms(); CancellationAndReplacement(); EraserTransactions(); LocalEraserTests.Run(Assert); LocalEraserTests.EdgeCases(Assert);
            ImageToolEligibilityTests.Run(Assert); ImageEffectsAndCrop(); DocumentRegions(); TextDoubleClick(); RasterPreviewRanges();
            PointerNoOpTests.Run((name, condition) => Assert(name, condition));
            InspectorTests.Run((name, condition) => Assert(name, condition));
            TypeSpecificInspectorTests.Run(Assert);
            AppIconTests.Run(Assert);
            WindowChromeTests.Run(Assert);
            Task.Run(() => WorkspaceRecoveryHistoryTests.RunAsync(Assert)).GetAwaiter().GetResult();
            ExitSavePolicyTests.Run(Assert);
            WorkspacePreviewTests.RunAsync(Assert).GetAwaiter().GetResult();
            NumericControlTests.Run(Assert);
            NumericRailRangeTests.Run(Assert);
            CanvasNumericPreviewTests.Run(Assert);
            PanelReviewRegressionTests.Run(Assert);
            ThemeTests.Run((name, condition) => Assert(name, condition));
            MonitorScopeSettingsTests.Run((name, condition) => Assert(name, condition));
            Console.WriteLine($"PASS {checks} controller/session/render/inspector checks. Native test hosts remain offscreen; no desktop input injected."); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static void CreationTools()
    {
        foreach (var tool in new[] { EditorTool.Freehand, EditorTool.Highlighter, EditorTool.Line, EditorTool.Arrow, EditorTool.DoubleArrow,
                     EditorTool.Rectangle, EditorTool.RoundedRectangle, EditorTool.Ellipse, EditorTool.Triangle })
        {
            var session = Session(); var controller = new EditorController(session) { Tool = tool };
            Gesture(controller, new(20, 25), new(120, 85));
            var created = session.Document.Elements.Single();
            Assert(tool + " creates correct element", tool == EditorTool.Triangle
                ? created.Kind == ElementKind.Symbol && created.Symbol == SymbolKind.Triangle : created.Kind.ToString() == tool.ToString());
            Assert(tool + " commits one undo step with the tool-specific selection policy", session.UndoCount == 1 && !session.IsTransactionActive &&
                (tool is EditorTool.Freehand or EditorTool.Highlighter or EditorTool.Line or EditorTool.Arrow or EditorTool.DoubleArrow
                    ? session.Selection.Count == 0 : session.Selection.Contains(created.Id)));
            using var renderer = new SceneRenderer(); using var bitmap = Decode(renderer.ExportPng(session.Document, session.Assets, true));
            Assert(tool + " produces actual PNG pixels", CountPixels(bitmap) > 40);
            Assert(tool + " undo/redo preserves editable object", session.Undo() && session.Document.Elements.Count == 0 && session.Redo() && session.Document.Elements.Single().Kind == created.Kind);
        }
        var numbered = Session(); var numbers = new EditorController(numbered) { Tool = EditorTool.Number };
        Down(numbers, new(60, 60)); Up(numbers, new(60, 60)); Down(numbers, new(120, 60)); Up(numbers, new(120, 60));
        Assert("number tool advances monotonically", numbered.Document.Elements.Select(e => e.Number).SequenceEqual([1, 2]) && numbered.Document.NextNumber == 3);
        var controllerText = new EditorController(Session()) { Tool = EditorTool.Text };
        int editRequests = 0; PointD? point = null;
        controllerText.EditText += (element, p) => { if (element is null) { editRequests++; point = p; } };
        Down(controllerText, new(25, 35)); Up(controllerText, new(25, 35));
        Assert("text tool requests editor without empty transaction", editRequests == 1 && point == new PointD(25, 35) && !controllerText.Session.IsTransactionActive);
        var imageController = new EditorController(Session()) { Tool = EditorTool.Image }; int messages = 0;
        imageController.Message += _ => messages++; Down(imageController, new(10, 10));
        Assert("image tool gives import action guidance", messages == 1 && imageController.Session.Document.Elements.Count == 0);
        var highlighter = Session(); var pen = new EditorController(highlighter) { Tool = EditorTool.Highlighter }; pen.Style.Opacity = .8;
        Gesture(pen, new(20, 30), new(120, 30));
        using var r = new SceneRenderer(); using var png = Decode(r.ExportPng(highlighter.Document, highlighter.Assets, true));
        Assert("highlighter opacity applied once", Math.Abs(png.GetPixel(60, 30).Alpha - 71) <= 2 && highlighter.Document.Elements[0].Style.Opacity == .8);
    }

    private static void SelectionAndTransforms()
    {
        SingleLayerResizeTests.Run(Assert);
        var session = Session(); var shape = Rectangle(80, 60, new(50, 70)); session.Add(shape);
        var controller = new EditorController(session) { Tool = EditorTool.Select };
        var before = session.Document.Elements.Single().Transform;
        Gesture(controller, new(90, 100), new(110, 115));
        var moved = session.Document.Elements.Single();
        Assert("selection drag moves by document pixels", moved.Transform.OffsetX == before.OffsetX + 20 && moved.Transform.OffsetY == before.OffsetY + 15);
        int undo = session.UndoCount;
        var bounds = session.SelectionBounds()!.Value; var center = bounds.Center;
        Gesture(controller, new(center.X, bounds.Top - 28), new(center.X + 100, center.Y), OverlayModifiers.Shift);
        var rotated = session.Document.Elements.Single();
        double angle = Math.Atan2(rotated.Transform.M21, rotated.Transform.M11) * 180 / Math.PI;
        Assert("rotation handle snaps 90 degrees", Math.Abs(angle - 90) < 1e-8 && session.UndoCount == undo + 1);
        Assert("rotation leaves element center fixed", rotated.Transform.TransformPoint(new(40, 30)).DistanceTo(center) < 1e-8);
        session.Undo(); var beforeResize = session.Document.Elements.Single().Transform; bounds = session.SelectionBounds()!.Value; center = bounds.Center;
        Gesture(controller, new(bounds.Right, bounds.Bottom), center + (new PointD(bounds.Right, bounds.Bottom) - center) * 2, OverlayModifiers.Alt);
        var resized = session.Document.Elements.Single();
        Assert("shape resize changes vector dimensions without scaling its stroke matrix", Math.Abs(resized.Transform.M11 - 1) < 1e-8 && Math.Abs(resized.Transform.M22 - 1) < 1e-8 && resized.Width == 160 && resized.Height == 120);
        Assert("resize remains undoable as one operation", session.Undo() && session.Document.Elements.Single().Transform == beforeResize);

        // Nonuniform resize after rotation must preserve perpendicular axes instead of introducing a shear.
        session.UpdateSelection(e => e.Transform = Affine2D.Translation(150, 90).Compose(Affine2D.Rotation(30)));
        var rotatedCorner = controller.SelectionScreenCorners[2];
        Gesture(controller, rotatedCorner, rotatedCorner + new PointD(35, 10));
        Assert("rotated resize moves the grabbed handle", controller.SelectionScreenCorners[2].DistanceTo(rotatedCorner + new PointD(35, 10)) < 1e-7);
        var transform = session.Document.Elements.Single().Transform;
        Assert("rotated shape nonuniform resize preserves orthogonal local axes", Math.Abs(transform.M11 * transform.M12 + transform.M21 * transform.M22) < 1e-7);
        Assert("rotated shape resize preserves rotation", Math.Abs(Math.Atan2(transform.M21, transform.M11) * 180 / Math.PI - 30) < 1e-7);

        var lineSession = Session();
        var line = new CanvasElement { Kind = ElementKind.Arrow, Points = [new(0, 0), new(100, 0)], Transform = Affine2D.Translation(50, 100).Compose(Affine2D.Rotation(30)) };
        lineSession.Add(line); var lineController = new EditorController(lineSession) { Tool = EditorTool.Select };
        var oldEnd = line.Transform.TransformPoint(line.Points[^1]); var newEnd = oldEnd + new PointD(25, 40);
        Gesture(lineController, oldEnd, newEnd);
        var edited = lineSession.Document.Elements.Single();
        Assert("endpoint edit uses inverse element transform", edited.Transform.TransformPoint(edited.Points[^1]).DistanceTo(newEnd) < 1e-8 && edited.Transform == line.Transform);

        var multi = Session(); var first = Rectangle(40, 40, new(30, 50)); var second = Rectangle(40, 40, new(150, 50));
        multi.Add(first); multi.Add(second); multi.SetSelection([first.Id]);
        var multiselect = new EditorController(multi) { Tool = EditorTool.Select };
        Down(multiselect, new(170, 70), OverlayModifiers.Shift); Up(multiselect, new(170, 70), OverlayModifiers.Shift);
        Assert("Shift toggles a second selected object", multi.Selection.SetEquals([first.Id, second.Id]));
        var positions = multi.Document.Elements.Select(e => e.Transform).ToArray();
        Gesture(multiselect, new(50, 70), new(60, 85));
        Assert("multi-selection drag moves both objects", multi.Document.Elements.Select((e, i) => e.Transform.OffsetX == positions[i].OffsetX + 10 && e.Transform.OffsetY == positions[i].OffsetY + 15).All(v => v));
        multi.SetSelection([]); Gesture(multiselect, new(0, 0), new(240, 140));
        Assert("marquee selects intersecting visible objects", multi.Selection.SetEquals([first.Id, second.Id]));
        var groupBounds = multi.SelectionBounds()!.Value; var groupCenter = groupBounds.Center;
        Gesture(multiselect, new(groupBounds.Right, groupBounds.Bottom), groupCenter + (new PointD(groupBounds.Right, groupBounds.Bottom) - groupCenter) * 1.5);
        Assert("group resize preserves uniform aspect", multi.Document.Elements.All(e => Math.Abs(e.Transform.M11 - e.Transform.M22) < 1e-8));
        var imageSession = Session();
        imageSession.Add(new() { Kind = ElementKind.Image, Width = 100, Height = 60, Transform = Affine2D.Translation(80, 80) });
        var imageController = new EditorController(imageSession) { Tool = EditorTool.Select };
        var imageBounds = imageSession.SelectionBounds()!.Value; var imageCenter = imageBounds.Center;
        Gesture(imageController, new(imageBounds.Right, imageBounds.Bottom), new(imageBounds.Right + 40, imageBounds.Bottom + 15));
        var scaledImage = imageSession.Document.Elements.Single();
        Assert("image resize locks original aspect ratio", Near(scaledImage.Transform.M11, scaledImage.Transform.M22) && scaledImage.Transform.M11 > 1);
        imageSession.Undo(); imageBounds = imageSession.SelectionBounds()!.Value; imageCenter = imageBounds.Center;
        Gesture(imageController, new(imageBounds.Right, imageBounds.Bottom), imageCenter - (new PointD(imageBounds.Right, imageBounds.Bottom) - imageCenter));
        Assert("drag across resize center clamps instead of reflecting or growing", Near(imageSession.Document.Elements.Single().Transform.M11, .02) && Near(imageSession.Document.Elements.Single().Transform.M22, .02));
    }

    private static void CancellationAndReplacement()
    {
        var session = Session(); var controller = new EditorController(session);
        Down(controller, new(15, 15)); Move(controller, new(100, 100));
        Assert("pending draw visible before commit", session.Document.Elements.Count == 1 && session.IsTransactionActive);
        controller.Cancel();
        Assert("Escape cancellation restores document and history", session.Document.Elements.Count == 0 && session.UndoCount == 0 && !session.IsTransactionActive);
        Down(controller, new(15, 15)); Move(controller, new(100, 100)); controller.Tool = EditorTool.Select;
        Assert("tool switch cancels pending transaction", session.Document.Elements.Count == 0 && !session.IsTransactionActive);
        controller.Tool = EditorTool.Rectangle; Down(controller, new(15, 15)); Move(controller, new(60, 60));
        controller.Pointer(new(OverlayPointerKind.Cancel, new(0, 0), OverlayMouseButton.None, OverlayModifiers.None));
        Assert("native capture cancellation removes preview", session.Document.Elements.Count == 0 && controller.Marquee is null && controller.EffectPreviewPolygon is null);
        controller.Tool = EditorTool.Line; Down(controller, new(20, 20)); Move(controller, new(30, 30));
        var replacement = Session(); controller.ReplaceSession(replacement, new(1000, 500));
        Assert("session replacement cancels old gesture", !session.IsTransactionActive && session.Document.Elements.Count == 0 && ReferenceEquals(controller.Session, replacement));
        int changes = 0; controller.Changed += () => changes++;
        session.NotifyChanged(); Assert("old session events detached", changes == 0);
        replacement.NotifyChanged(); Assert("new session events subscribed exactly once", changes == 1);
        controller.Tool = EditorTool.Rectangle; Gesture(controller, new(1010, 520), new(1050, 550));
        Assert("new session applies screen origin", replacement.Document.Elements.Single().Transform.OffsetX == 10 && replacement.Document.Elements.Single().Transform.OffsetY == 20);
        Up(controller, new(1060, 560)); Assert("stray pointer up does not create a second operation", replacement.UndoCount == 1);
    }

    private static void EraserTransactions()
    {
        var session = Session(); var a = Rectangle(30, 30, new(20, 20)); var b = Rectangle(30, 30, new(100, 20)); var locked = Rectangle(30, 30, new(180, 20)); locked.Locked = true;
        session.Add(a); session.Add(b); session.Add(locked); int undo = session.UndoCount;
        var controller = new EditorController(session) { Tool = EditorTool.Eraser };
        Down(controller, new(30, 30)); Move(controller, new(110, 30)); Move(controller, new(190, 30)); Up(controller, new(200, 30));
        Assert("eraser affects unlocked objects in one transaction", session.Document.Elements.Count == 1 && session.Document.Elements[0].Id == locked.Id && session.UndoCount == undo + 1);
        session.Undo(); Assert("one undo restores entire eraser gesture", session.Document.Elements.Count == 3);
        Down(controller, new(30, 30)); Move(controller, new(110, 30)); controller.Cancel();
        Assert("cancel eraser restores all removed elements", session.Document.Elements.Count == 3 && !session.IsTransactionActive);
    }

    private static void ImageEffectsAndCrop()
    {
        // Frozen screenshot/image effects remain bound to their image. Live canvas
        // Pixelate has a separate desktop-region contract exercised below elsewhere.
        var session = Session(); session.Document.Kind = DocumentKind.FrozenCapture;
        using var source = new SKBitmap(100, 80);
        for (int y = 0; y < 80; y++) for (int x = 0; x < 100; x++) source.SetPixel(x, y, new((byte)(80 + x), (byte)(80 + y), 230));
        using var originalImage = SKImage.FromBitmap(source); using var data = originalImage.Encode(SKEncodedImageFormat.Png, 100);
        var image = new CanvasElement { Kind = ElementKind.Image, Width = 100, Height = 80, AssetId = session.Assets.Add(data.ToArray()),
            Transform = Affine2D.Translation(180, 40).Compose(Affine2D.Rotation(30)), ImageCrop = new(.25, .2, .5, .6) };
        session.Add(image); var controller = new EditorController(session) { Tool = EditorTool.Blur };
        controller.Style.Stroke = 0xFF112233;
        PointD a = image.Transform.TransformPoint(new(20, 10)), b = image.Transform.TransformPoint(new(70, 50));
        Down(controller, a, OverlayModifiers.Control); Move(controller, b, OverlayModifiers.Control);
        var preview = controller.EffectPreviewPolygon!;
        Assert("rotated effect preview uses actual image-local corners", preview.Count == 4 && preview[0].DistanceTo(a) < 1e-8 && preview[2].DistanceTo(b) < 1e-8 && Math.Abs(preview[1].Y - preview[0].Y) > 10);
        Up(controller, b, OverlayModifiers.Control);
        var effect = session.Document.Elements.Single().Effects.Single();
        Assert("rotated cropped image effect maps to original normalized coordinates", Near(effect.Bounds.X, .35) && Near(effect.Bounds.Y, .275) && Near(effect.Bounds.Width, .25) && Near(effect.Bounds.Height, .3));

    }

    private static void DocumentRegions()
    {
        var session = Session(); var controller = new EditorController(session) { Tool = EditorTool.CaptureRegion, ScreenOrigin = new(1000, 500) };
        RectD? requested = null; controller.CaptureSelectionCompleted += selection => requested = selection.Bounds;
        Gesture(controller, new(1020, 530), new(1100, 600));
        Assert("capture region emits document coordinates without editing source", requested == new RectD(20, 30, 80, 70) && session.UndoCount == 0 && controller.Marquee is null);
        controller.ScreenOrigin = new(0, 0); controller.Tool = EditorTool.Crop; int messages = 0; controller.Message += _ => messages++;
        var original = session.Document.Viewport; Gesture(controller, new(20, 20), new(100, 100));
        Assert("live canvas crop without image returns to selection instead of shrinking desktop", controller.Tool == EditorTool.Select && session.Document.Viewport == original && session.UndoCount == 0);
        session.Document.Kind = DocumentKind.FrozenCapture;
        Gesture(controller, new(20, 30), new(120, 110));
        Assert("frozen screenshot background alone does not enable crop", controller.Tool == EditorTool.Select && session.Document.Viewport == original && session.UndoCount == 0);
        Gesture(controller, new(900, 900), new(950, 950));
        Assert("selection outside a frozen screenshot cannot crop its background", session.Document.Viewport == original && session.UndoCount == 0);
        controller.Tool = EditorTool.CaptureRegion; Down(controller, new(40, 40)); Move(controller, new(90, 90)); controller.Cancel(); requested = null; Up(controller, new(100, 100));
        Assert("cancelled region cannot trigger later capture", requested is null && controller.Marquee is null);
    }

    private static void TextDoubleClick()
    {
        var session = Session(); var text = new CanvasElement { Kind = ElementKind.Text, Text = "中文文字", Width = 160, Height = 70, Transform = Affine2D.Translation(50, 70) }; session.Add(text);
        var controller = new EditorController(session) { Tool = EditorTool.Select }; Guid? edited = null;
        controller.PropertiesRequested += _ => edited = session.Selection.SingleOrDefault();
        using var renderer = new SceneRenderer(); using var pixels = Decode(renderer.ExportPng(session.Document, session.Assets, true));
        // Use rendered glyph ink; the former fixed point could fall in Chinese glyph whitespace.
        PointD? ink = null;
        for (int y = 80; y < 140 && ink is null; y++)
            for (int x = 60; x < 210; x++)
                if (pixels.GetPixel(x, y).Alpha > 0) { ink = new(x, y); break; }
        Assert("text properties fixture targets rendered glyph ink", ink.HasValue);
        var point = ink!.Value;
        Down(controller, point); Move(controller, point + new PointD(5, 5));
        controller.Pointer(new(OverlayPointerKind.DoubleClick, new(point.X, point.Y), OverlayMouseButton.Left, OverlayModifiers.None));
        Assert("text double click cancels transform before opening properties", edited == text.Id && !session.IsTransactionActive && session.Document.Elements.Single().Transform == text.Transform);
        var number = new CanvasElement { Kind = ElementKind.Number, Number = 5, Width = 40, Height = 40, Transform = Affine2D.Translation(250, 50) }; session.Add(number);
        controller.Pointer(new(OverlayPointerKind.DoubleClick, new(270, 70), OverlayMouseButton.Left, OverlayModifiers.None));
        Assert("number double click requests properties", edited == number.Id && !session.IsTransactionActive);
    }

    private static void RasterPreviewRanges()
    {
        var session = Session(); var controller = new EditorController(session);
        Assert("idle raster uses committed scene", controller.RasterPreview == (-1, -1, false));
        Down(controller, new(20, 20)); Move(controller, new(60, 60));
        Assert("new drawing alone is the dynamic span", controller.RasterPreview == (0, 0, false));
        Up(controller, new(60, 60));
        Assert("committed drawing leaves dynamic span", controller.RasterPreview == (-1, -1, false));
        session.Add(new() { Kind = ElementKind.Rectangle, Width = 40, Height = 40, Transform = Affine2D.Translation(120, 30) });
        session.Add(new() { Kind = ElementKind.Rectangle, Width = 40, Height = 40, Transform = Affine2D.Translation(220, 30) });
        session.SetSelection([session.Document.Elements[0].Id, session.Document.Elements[2].Id]);
        controller.Tool = EditorTool.Select; Down(controller, new(40, 40));
        Console.WriteLine($"RASTER_SELECTION_RANGE actual={controller.RasterPreview} transaction={session.IsTransactionActive} selection={session.Selection.Count}");
        Assert("noncontiguous selection keeps intervening z-order in dynamic span", controller.RasterPreview == (0, 2, false));
        controller.Cancel();
        controller.Tool = EditorTool.Eraser; Down(controller, new(30, 30));
        Assert("erasure bypasses raster reuse while list mutates", controller.RasterPreview.BypassCache);
        controller.Cancel();
        session.BeginTransaction("external preview"); session.NotifyChanged();
        Assert("unknown transactions bypass raster reuse", controller.RasterPreview.BypassCache);
        session.Cancel();
    }

    private static EditorSession Session() => new(new() { Viewport = new(0, 0, 500, 300) });
    private static CanvasElement Rectangle(double width, double height, PointD origin) => new() { Kind = ElementKind.Rectangle, Width = width, Height = height,
        Transform = Affine2D.Translation(origin.X, origin.Y), Style = new() { Fill = 0xFF2383E2, Stroke = 0xFF2383E2 } };
    private static void Gesture(EditorController c, PointD a, PointD b, OverlayModifiers modifiers = OverlayModifiers.None) { Down(c, a, modifiers); Move(c, b, modifiers); Up(c, b, modifiers); }
    private static void Down(EditorController c, PointD p, OverlayModifiers m = OverlayModifiers.None) => Send(c, OverlayPointerKind.Down, p, m);
    private static void Move(EditorController c, PointD p, OverlayModifiers m = OverlayModifiers.None) => Send(c, OverlayPointerKind.Move, p, m);
    private static void Up(EditorController c, PointD p, OverlayModifiers m = OverlayModifiers.None) => Send(c, OverlayPointerKind.Up, p, m);
    private static void Send(EditorController c, OverlayPointerKind kind, PointD p, OverlayModifiers m) => c.Pointer(new(kind, new(p.X, p.Y), OverlayMouseButton.Left, m));
    private static SKBitmap Decode(byte[] png) => SKBitmap.Decode(png) ?? throw new Exception("PNG decode failed.");
    private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-8;
    private static int CountPixels(SKBitmap bitmap) { int count = 0; for (int y = 0; y < bitmap.Height; y++) for (int x = 0; x < bitmap.Width; x++) if (bitmap.GetPixel(x, y).Alpha > 0) count++; return count; }
    private static void Assert(string name, bool condition) { if (!condition) throw new InvalidOperationException("FAIL " + name); checks++; Console.WriteLine("PASS " + name); }
}
