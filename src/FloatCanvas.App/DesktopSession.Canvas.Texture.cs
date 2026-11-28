using System.IO;
using System.Windows;
using FloatCanvas.Core;
using FloatCanvas.Rendering;
using Microsoft.Win32;
using SkiaSharp;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal sealed partial class DesktopSession
{
    private async Task ImportCanvasTextureAsync()
    {
        if (DocumentOperationBusy || !_host.IsEditing || _canvasToolOptions is not { IsVisible: true } options || !IsCanvasWindowTargetCurrent ||
            Active.IsTransactionActive || _canvasWindowTarget is not { IsWritable: true, Settings.Texture: { Enabled:true, Kind:CanvasTextureKind.Custom } } target) return;
        var editing = _host.EditingSessionVersion;
        var originalTexture = target.Settings.Texture;
        bool SameTarget() => !_disposed && _host.IsEditing && _host.EditingSessionVersion == editing && target.IsCurrent &&
            ReferenceEquals(Active, target.Session) && _editor.Tool == EditorTool.Canvas;
        var owner = Window.GetWindow(options) ?? _toolbar;
        var previousWindows = new Window?[] { _layers, _inspector, _stampWindow }.OfType<Window>()
            .Where(window => window.IsVisible && !WindowRevealGate.IsConcealed(window)).ToArray();
        bool wasPinned = _toolOptionsPinned;
        var dialog = new OpenFileDialog { Title = L.Get("Canvas.Texture.ImportTitle"), Filter = L.Get("Canvas.Texture.ImageFilter"), CheckFileExists = true };
        options.SetTextureImportBusy(true);
        try
        {
            bool? picked;
            try { picked = SessionWindowCoordinator.ShowNativeModal(owner, () => dialog.ShowDialog(owner)); }
            finally
            {
                if (SameTarget())
                {
                    using var returning = _host.BeginInternalWindowTransition();
                    foreach (var window in previousWindows)
                        if (!window.IsVisible && _app.Windows.Cast<Window>().Contains(window)) SessionWindowCoordinator.Show(window);
                    if (!IsToolOptionsOpen)
                    {
                        SetToolOptionsPinned(wasPinned);
                        OpenCanvasSettings();
                        if (owner.IsVisible) SessionWindowCoordinator.Show(owner, activate: true);
                    }
                }
            }
            if (picked != true) return;
            byte[] bytes = await ReadCanvasTextureAsync(dialog.FileName, _documentLifetime.Token);
            if (!SameTarget() || !target.IsWritable || target.Settings.Texture != originalTexture ||
                target.Session.IsTransactionActive || DocumentOperationBusy)
            { if (!_disposed) UpdateStatus(L.Get("Canvas.Texture.ImportTargetChanged")); return; }
            var id = target.Session.Assets.Add(bytes);
            ChangeCanvas(settings => settings.Texture = originalTexture is { Kind: CanvasTextureKind.Custom }
                ? originalTexture with { AssetId = id } : new(CanvasTextureKind.Custom, CanvasTextureFit.Fill, 1, id));
            RefreshCanvasSettingsTarget();
            try { await options.RememberImportedTextureAsync(target.Session.Assets.Get(id)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _diagnostics.Write("Canvas.Texture.CacheWriteFailed", exception: ex);
                UpdateStatus(L.Get("Canvas.Texture.CacheFailed"));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        { ShowError(L.Get("Image.ImportFailed") + ex.Message); }
        finally { options.SetTextureImportBusy(false); }
    }
    internal static async Task<byte[]> ReadCanvasTextureAsync(string path, CancellationToken token)
    {
        var images = await ImageImportCommand.NormalizeFilesAsync([path], token).ConfigureAwait(false);
        var image = images.Single();
        if (image.MediaType == "image/png") { ImageImportBudget.RequireBytes(image.PngBytes.Length); return image.PngBytes; }
        using var still = SKImage.FromEncodedData(image.PngBytes);
        using var png = still?.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidDataException(L.Get("Images.ImportEncodingFailed"));
        ImageImportBudget.RequireBytes(png.Size);
        return png.ToArray();
    }
}
