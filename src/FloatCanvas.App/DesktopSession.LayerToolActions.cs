using System.Windows;
using System.Windows.Controls;
using FloatCanvas.Core;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal sealed partial class DesktopSession
{
    private void AddLayerToolActions(OverlayContextMenu menu, Window owner, Guid? rowId)
    {
        var apply = new MenuItem { Header = L.Get("LayerTool.ApplyGeneric") };
        var create = new MenuItem { Header = L.Get("LayerTool.CreateGeneric") };
        menu.Items.Add(apply);
        menu.Items.Add(create);
        EditorSession? session = null;
        Guid? sourceId = null;
        menu.PreparingToOpen += () =>
        {
            session = Active;
            var layer = SelectedLayer();
            sourceId = layer?.Id;
            var target = layer is null ? null : LayerToolParameters.Target(layer.Kind);
            string toolName = target is { } tool ? ToolDisplayName.Get(tool) : "";
            apply.Header = target is null ? L.Get("LayerTool.ApplyGeneric") : L.Format("LayerTool.Apply", toolName);
            create.Header = target is null ? L.Get("LayerTool.CreateGeneric") : L.Format("LayerTool.Create", toolName);
            apply.IsEnabled = target.HasValue && !_editor.HasPointerGesture && !DocumentOperationBusy && _inspector?.HasInvalidLayerDraft != true;
            create.IsEnabled = apply.IsEnabled && !session.IsReadOnly;
            apply.ToolTip = create.ToolTip = target is null ? L.Get("LayerTool.SelectOne") : null;
            ToolTipService.SetShowOnDisabled(apply, true);
            ToolTipService.SetShowOnDisabled(create, true);
        };
        apply.Click += (_, _) => Transfer(false);
        create.Click += (_, _) => Transfer(true);

        CanvasElement? SelectedLayer()
        {
            if (Active.Selection.Count != 1) return null;
            var id = Active.Selection.Single();
            return rowId is null || rowId == id ? SceneGraph.Read(Active.Document).FindElement(id) : null;
        }

        void Transfer(bool createPreset)
        {
            if (_editor.HasPointerGesture || DocumentOperationBusy || _inspector?.HasInvalidLayerDraft == true) return;
            _inspector?.CompletePendingEdit();
            if (!ReferenceEquals(session, Active) || Active.IsTransactionActive ||
                SelectedLayer() is not { } layer || layer.Id != sourceId ||
                LayerToolParameters.Target(layer.Kind) is not { } family || createPreset && Active.IsReadOnly) return;
            try
            {
                var parameters = LayerToolParameters.Extract(layer, WorkingParameters(family));
                string toolName = ToolDisplayName.Get(family);
                string? name = null;
                if (createPreset)
                {
                    var initial = InspectorWindow.ElementName(layer);
                    if (initial.Length > 80) initial = initial[..(char.IsHighSurrogate(initial[79]) ? 79 : 80)];
                    name = NamePrompt.Show(owner, L.Format("LayerTool.Prompt", toolName), initial);
                    if (name is null || DocumentOperationBusy || !ReferenceEquals(session, Active) || Active.IsTransactionActive ||
                        Active.IsReadOnly || SelectedLayer()?.Id != sourceId) return;
                }
                SetLayerToolParameters(family, parameters, name);
                _toolbarParameterFingerprint = null;
                RefreshToolbarState();
                var message = name is null ? L.Format("LayerTool.Applied", toolName) : L.Format("LayerTool.Created", toolName, name);
                if (layer.Style.Opacity != 1) message += " · " + L.Get("LayerTool.Opacity");
                UpdateStatus(message);
            }
            catch (Exception ex) { ShowError(ex.Message); }
        }
    }

    private void SetLayerToolParameters(EditorTool family, ToolParameters parameters, string? presetName)
    {
        if (presetName is not null)
        {
            var saved = _toolPresets.Save(presetName, parameters);
            _toolStateStore!.Selections[family] = saved.Id;
        }
        _toolbarToolMemory[family] = parameters;
        if (ToolFamily(_editor.Tool) == family) _editor.ApplyParameters(parameters, followNumberStart: false);
        else if (family == EditorTool.Number) _editor.Numbering = parameters.Numbering ?? NumberSequenceSettings.Default;
        _toolStateStore?.MarkChanged();
    }
}
