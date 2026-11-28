using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using FloatCanvas.Core;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

internal sealed partial class CanvasToolOptions
{
    private readonly ComboBox textureSource = new OverlayComboBox(), textureFit = new OverlayComboBox();
    private readonly Button importTexture = new() { Height = PropertyPanelLayout.ControlHeight, Padding = new Thickness(8,0,8,0), Margin = new Thickness(4,0,0,0) };
    private readonly NumericValueField textureOpacity = new(0, 100, sliderMaximum: 100) { Unit = "%", KeyboardStep = 1 };
    private readonly StackPanel textureOptions = new();
    private readonly CheckBox tintTexture = new();
    private readonly CheckBox textureEnabled = new();
    private readonly NumericValueField textureScale = new(.0001,1e8,sliderMinimum:25,sliderMaximum:400) { Unit = "%", KeyboardStep = 1 };
    private readonly Image customThumbnail = new();
    private readonly CanvasCustomTextureCache customCache = new();
    private PropertyChangeRegion textureRegion = null!, materialRegion = null!;
    private CanvasTexture? recentCustomTexture;
    private AssetResource? recentImage;
    private EditorSession? recentOwner;
    private Func<EditorSession>? textureSession;
    internal event Action<CanvasTexture?>? TextureChanged;
    internal event Action? ImportTextureRequested;
    internal bool IsImportingTexture { get; private set; }

    private void InitializeTextureControls(Func<EditorSession>? session)
    {
        textureSession = session;
        var textureBlock = new StackPanel();
        textureBlock.Children.Add(PropertyPanelLayout.BooleanRow(L.Get("Canvas.Texture.Enabled"), textureEnabled));
        ScrollViewer.SetCanContentScroll(textureSource, false);
        textureEnabled.Click += (_, _) =>
        {
            if (!refreshing)
                TextureChanged?.Invoke((current.Texture ?? new CanvasTexture { TintWithBaseColor = true }) with { Enabled = textureEnabled.IsChecked == true });
        };
        textureSource.MaxDropDownHeight = 370;
        AddTextureGroup("Canvas.TextureGroup.Ruling", CanvasTextureKind.Dots, CanvasTextureKind.Graph, CanvasTextureKind.Isometric,
            CanvasTextureKind.Ruled, CanvasTextureKind.WritingGrid, CanvasTextureKind.Storyboard);
        AddTextureGroup("Canvas.TextureGroup.Drawing", CanvasTextureKind.Paper, CanvasTextureKind.Watercolor, CanvasTextureKind.Sketch,
            CanvasTextureKind.Linen, CanvasTextureKind.Grain, CanvasTextureKind.Concrete);
        AddTextureGroup("Canvas.TextureGroup.Specialty", CanvasTextureKind.Kraft, CanvasTextureKind.Pastel, CanvasTextureKind.RicePaper, CanvasTextureKind.Silk);
        AddTextureGroup("Canvas.TextureGroup.Custom", CanvasTextureKind.Custom);
        textureSource.DropDownOpened += (_, _) => RefreshCustomThumbnail();
        SetTextureImportBusy(false);
        importTexture.Click += (_, _) => ImportTextureRequested?.Invoke();
        var sourceRow = new DockPanel();
        DockPanel.SetDock(importTexture, Dock.Right); sourceRow.Children.Add(importTexture); sourceRow.Children.Add(textureSource);
        AutomationProperties.SetName(textureSource, L.Get("Canvas.Texture"));
        var materialRow = new StackPanel();
        AddField(materialRow, "Canvas.Texture.Material", sourceRow);
        materialRegion = new(materialRow);
        textureOptions.Children.Add(materialRegion);
        foreach (var fit in Enum.GetValues<CanvasTextureFit>())
            textureFit.Items.Add(new ComboBoxItem { Content = L.Get("Canvas.Texture." + fit), Tag = fit });
        AddField(textureOptions, "Canvas.Texture.Layout", textureFit);
        AddField(textureOptions, "Canvas.Texture.Scale", textureScale);
        textureOptions.Children.Add(PropertyPanelLayout.BooleanRow(L.Get("Canvas.Texture.Tint"), tintTexture));
        tintTexture.Click += (_, _) =>
        {
            if (!refreshing && current.Texture is { } texture)
                TextureChanged?.Invoke(texture with { TintWithBaseColor = tintTexture.IsChecked == true });
        };
        AddField(textureOptions, "Canvas.Texture.Opacity", textureOpacity);
        textureBlock.Children.Add(textureOptions);
        textureRegion = new(textureBlock); authoringControls.Children.Add(textureRegion);
        textureSource.SelectionChanged += (_, _) =>
        {
            if (refreshing || !textureEnabled.IsChecked.GetValueOrDefault() || textureSource.SelectedItem is not ComboBoxItem { Tag: CanvasTextureKind kind }) return;
            if (kind == CanvasTextureKind.Custom && textureSession?.Invoke() is { } owner &&
                (customCache.Image ?? recentImage) is { } asset)
            {
                owner.Assets.Add(asset);
                var settings = recentCustomTexture?.AssetId == asset.Id ? recentCustomTexture! :
                    new CanvasTexture(kind, CanvasTextureFit.Fill, current.Texture?.Opacity ?? 1, asset.Id)
                    { Scale = current.Texture?.Scale ?? 1 };
                TextureChanged?.Invoke(settings with { Enabled = true });
            }
            else if (current.Texture?.Kind != kind)
                TextureChanged?.Invoke(new CanvasTexture(kind, kind == CanvasTextureKind.Custom ? CanvasTextureFit.Fill : CanvasTextureFit.Tile, current.Texture?.Opacity ?? 1)
                    { Scale = current.Texture?.Scale ?? 1, TintWithBaseColor = kind != CanvasTextureKind.Custom &&
                        (current.Texture?.Kind == CanvasTextureKind.Custom || (current.Texture?.TintWithBaseColor ?? true)) });
        };
        textureFit.SelectionChanged += (_, _) =>
        {
            if (!refreshing && current.Texture is { } texture && textureFit.SelectedItem is ComboBoxItem { Tag: CanvasTextureFit fit } && texture.Fit != fit)
                TextureChanged?.Invoke(texture with { Fit = fit });
        };
        textureOpacity.CanBeginGesture = () => BeginNumericGesture?.Invoke() != false;
        textureScale.CanBeginGesture = () => BeginNumericGesture?.Invoke() != false;
        BindTextGesture(textureScale);
        textureScale.GestureCompleted += commit => NumericGestureCompleted?.Invoke(commit);
        textureScale.ValueChanged += value =>
        {
            if (!refreshing && current.Texture is { } texture && texture.Scale != value / 100)
                TextureChanged?.Invoke(texture with { Scale = value / 100 });
        };
        BindTextGesture(textureOpacity);
        textureOpacity.GestureCompleted += commit => NumericGestureCompleted?.Invoke(commit);
        textureOpacity.ValueChanged += value =>
        {
            if (!refreshing && current.Texture is { } texture && texture.Opacity != value / 100)
                TextureChanged?.Invoke(texture with { Opacity = value / 100 });
        };
    }

    private void AddTextureGroup(string label, params CanvasTextureKind[] kinds)
    {
        var heading = new TextBlock { Text = L.Get(label), FontSize = 11, FontWeight = FontWeights.SemiBold };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "CanvasMuted");
        textureSource.Items.Add(new ComboBoxItem { Content = heading, IsEnabled = false, Focusable = false, IsHitTestVisible = false });
        foreach (var kind in kinds) textureSource.Items.Add(TextureOption(new(kind, CanvasTextureFit.Tile, 1)));
    }

    internal void SetTextureImportBusy(bool busy)
    {
        IsImportingTexture = busy;
        importTexture.IsEnabled = !busy;
        importTexture.Content = L.Get(busy ? "Canvas.Texture.Importing" : "Canvas.Texture.Import");
        AutomationProperties.SetName(importTexture, L.Get("Canvas.Texture.ImportTitle"));
    }

    private ComboBoxItem TextureOption(CanvasTexture texture)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var image = texture.Kind == CanvasTextureKind.Custom ? customThumbnail : new Image { Source = CanvasTexturePreview.Get(texture) };
        image.Width = 32; image.Height = 20; image.Stretch = System.Windows.Media.Stretch.UniformToFill; image.Margin = new Thickness(0,0,7,0);
        row.Children.Add(image);
        var name = L.Get("Canvas.Texture." + texture.Kind);
        row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
        var item = new ComboBoxItem { Content = row, Tag = texture.Kind };
        AutomationProperties.SetName(item, name); TextSearch.SetText(item, name);
        return item;
    }

    private void RefreshTextureControls()
    {
        var texture = current.Texture;
        var owner = textureSession?.Invoke();
        if (!ReferenceEquals(recentOwner, owner))
        {
            recentOwner = owner; recentImage = null; recentCustomTexture = null;
        }
        if (texture is { Kind: CanvasTextureKind.Custom, AssetId: { } id } && owner?.Assets.TryGet(id, out var resource) == true)
        {
            recentCustomTexture = texture; recentImage = resource;
        }
        if (texture?.Kind == CanvasTextureKind.Custom || textureSource.IsDropDownOpen) RefreshCustomThumbnail();
        textureEnabled.IsChecked = texture?.Enabled == true;
        textureSource.SelectedItem = textureSource.Items.Cast<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, texture?.Kind ?? CanvasTextureKind.Paper));
        if (texture?.Enabled != true) return;
        if (!textureScale.IsInteracting && !textureScale.IsKeyboardFocusWithin) textureScale.SetModelValue(texture.Scale * 100);
        tintTexture.IsChecked = texture.TintWithBaseColor;
        textureFit.SelectedItem = textureFit.Items.Cast<ComboBoxItem>().First(item => Equals(item.Tag, texture.Fit));
        if (!textureOpacity.IsInteracting && !textureOpacity.IsKeyboardFocusWithin) textureOpacity.SetModelValue(texture.Opacity * 100);
    }

    private void RefreshCustomThumbnail()
    {
        var source = current.Texture is { Kind: CanvasTextureKind.Custom, AssetId: { } id } &&
            textureSession?.Invoke().Assets.TryGet(id, out var embedded) == true
            ? CanvasTexturePreview.Get(embedded)
            : customCache.Thumbnail ?? (recentImage is null ? null : CanvasTexturePreview.Get(recentImage));
        if (!ReferenceEquals(customThumbnail.Source, source)) customThumbnail.Source = source;
    }

    internal Task RememberImportedTextureAsync(AssetResource image) => customCache.SaveAsync(image);
}
