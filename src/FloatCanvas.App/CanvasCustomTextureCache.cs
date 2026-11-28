using System.IO;
using System.Windows.Media.Imaging;
using FloatCanvas.Core;
using FloatCanvas.Rendering;

namespace FloatCanvas.App;

internal sealed class CanvasCustomTextureCache
{
    private readonly string path = Path.Combine(ApplicationPaths.ProfileDirectory, "canvas-textures", "last-custom.png");
    private AssetResource? image;
    private bool loaded, previewLoaded;
    private BitmapImage? thumbnail;

    internal BitmapImage? Thumbnail
    {
        get
        {
            if (!previewLoaded)
            {
                previewLoaded = true;
                thumbnail = CanvasTexturePreview.Get(new(CanvasTextureKind.Custom, CanvasTextureFit.Fill, 1), path: path);
            }
            return thumbnail;
        }
    }

    internal AssetResource? Image
    {
        get
        {
            if (loaded) return image;
            loaded = true;
            try
            {
                using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                var bytes = ImageImportBudget.Read(input);
                ImageDecodeBudget.ReadPixelCount(bytes);
                var assets = new AssetLibrary();
                var resource = assets.Get(assets.Add(bytes));
                // Decode the thumbnail before accepting the cache so a damaged file
                // cannot prevent the user from selecting Custom and importing again.
                CanvasTexturePreview.Get(resource);
                image = resource;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or FormatException or NotSupportedException)
            { image = null; }
            return image;
        }
    }

    internal async Task SaveAsync(AssetResource imported)
    {
        loaded = true;
        image = imported;
        thumbnail = CanvasTexturePreview.Get(imported); previewLoaded = true;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, imported.Data);
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
