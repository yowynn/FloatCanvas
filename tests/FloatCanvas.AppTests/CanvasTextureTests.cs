using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FloatCanvas.App;
using FloatCanvas.Core;
using FloatCanvas.Rendering;
using FloatCanvas.Storage;
using SkiaSharp;

internal static class CanvasTextureTests
{
    internal static void Run(Action<string,bool> check, string? output = null)
    {
        string folder = Path.Combine(Path.GetTempPath(), "FloatCanvas-texture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var previousProfile = ApplicationPaths.ProfileDirectory;
        var previousScope = ApplicationPaths.RequestedMonitorScope;
        ApplicationPaths.Configure(["--profile", folder]);
        try
        {
            string path = Path.Combine(folder, "original.png");
            using (var surface = SKSurface.Create(new SKImageInfo(40, 20)))
            {
                surface.Canvas.Clear(SKColors.Transparent);
                using var ink = new SKPaint { Color = SKColors.Red };
                surface.Canvas.DrawRect(8, 0, 18, 16, ink);
                ink.Color = SKColors.Lime; surface.Canvas.DrawRect(26, 4, 14, 16, ink);
                using var snap = surface.Snapshot(); using var encoded = snap.Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(path, encoded.ToArray());
            }
            var data = DesktopSession.ReadCanvasTextureAsync(path, default).GetAwaiter().GetResult();
            var session = new EditorSession(new SceneDocument { Viewport = new(0,0,80,80) });
            var id = session.Assets.Add(data);
            var doc = session.Document;
            var texture = new CanvasTexture(CanvasTextureKind.Custom, CanvasTextureFit.Tile, .5, id);
            var target = new CanvasSettingsTarget(session);
            target.Change(c => { c.BackgroundColor = 0xFF0000FF; c.Texture = texture; });
            using var renderer = new SceneRenderer();
            using var cached = new OverlaySceneCache(renderer);
            SKBitmap Draw(bool include = true)
            {
                var bitmap = new SKBitmap(80,80); using var canvas = new SKCanvas(bitmap);
                canvas.Clear(SKColors.Transparent); renderer.Draw(canvas, session.Document, session.Assets, includeCanvasBackground: include);
                return bitmap;
            }
            using (var image = Draw())
                check("texture opacity covers both the transparent image holes and the opaque image ink",
                    image.GetPixel(4,4) is { Alpha:128,Blue:255 } && image.GetPixel(12,4) is { Alpha:128,Red:255,Blue:0 } &&
                    image.GetPixel(12,4) == image.GetPixel(52,24));
            using (var image = Draw(false)) check("content-only rendering omits the texture as well as the base color", image.Pixels.All(p => p.Alpha == 0));
            var removed = System.Text.Json.JsonSerializer.Deserialize<CanvasTexture>("""{"Kind":14,"Enabled":false,"Opacity":0.4,"Scale":2}""");
            check("an unavailable material opens as plain paper and preserves the saved switch, opacity and scale",
                removed is {Kind:CanvasTextureKind.Paper, Enabled:false, Opacity:0.4, Scale:2, IsValid:true});
            using (var paperStream = CanvasTextureArtwork.Open(CanvasTextureKind.Paper))
            using (var sheet = SKBitmap.Decode(paperStream))
                check("warm white reference paper has no visible grain", sheet.Pixels.Distinct().Count() == 1);
            using (var silkStream = CanvasTextureArtwork.Open(CanvasTextureKind.Silk))
            using (var silk = SKBitmap.Decode(silkStream))
                check("silk contains a translucent woven structure", silk.Pixels.All(p => p.Alpha is > 0 and < 255) &&
                    silk.Pixels.Select(p => p.Alpha).Distinct().Count() > 8);
            CheckPreviewReuse(session.Assets, id, check);
            var looks = new HashSet<string>();
            foreach (var mode in Enum.GetValues<CanvasTextureFit>())
            {
                target.Change(c => c.Texture = texture with { Fit = mode });
                looks.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(renderer.ExportPng(session.Document,session.Assets))));
                using var surface = SKSurface.Create(new SKImageInfo(80,80,SKColorType.Bgra8888,SKAlphaType.Premul));
                surface.Canvas.Clear(SKColors.Transparent);
                cached.DrawOnClearedRasterTarget(surface,session.Document,session.Assets,session.SceneRevision,session.TransactionId);
                using var snap = surface.Snapshot(); using var actual = SKBitmap.FromImage(snap); using var reference = Draw();
                check("live canvas cache agrees with direct rendering for " + mode, actual.Pixels.SequenceEqual(reference.Pixels));
            }
            check("all five fits produce distinct exported pixels", looks.Count == 5);
            foreach (var fit in Enum.GetValues<CanvasTextureFit>())
            {
                var source = session.Document.Clone();
                source.Canvas.Texture = texture with { Fit = fit, Scale = 1.25 };
                source.Canvas.Grid.FlatOrigin = new(33,44);
                var view = new CanvasViewTransform(2, new(-22,-30));
                var viewed = SceneEvaluation.WithViewport(SceneEvaluation.Build(source).RenderDocument,
                    view.Matrix.Inverse().TransformBounds(source.Viewport), view.ViewingSettings(source.Canvas, source.Viewport));
                using var preview = new SKBitmap(80,80); using var canvas = new SKCanvas(preview);
                canvas.Clear(SKColors.Transparent); canvas.Translate(-22,-30); canvas.Scale(2);
                renderer.Draw(canvas,viewed,session.Assets);
                var applied = CanvasViewApplication.Prepare(source,view);
                using var result = SKBitmap.Decode(renderer.ExportPng(applied,session.Assets,useAuthoredFrame:false));
                check("applying pan and zoom preserves the displayed texture pixels for " + fit, preview.Pixels.SequenceEqual(result.Pixels) &&
                    applied.Canvas.Texture?.Scale == 2.5 && applied.Canvas.Grid.FlatOrigin == view.ToView(new(33,44)));
            }
            target.Change(c => { c.Texture = texture with { Opacity = 1, TintWithBaseColor = true }; c.BackgroundColor = 0xFF2383E2; });
            using (var tinted = Draw())
                check("at full texture opacity the blue base recolors visible pixels while the green and red originals retain different lightness",
                    tinted.GetPixel(12,8) is {Alpha:255} a && a.Blue > a.Red && tinted.GetPixel(30,8) is { } b && b.Blue > a.Blue &&
                    tinted.GetPixel(3,2) == new SKColor(0xFF2383E2));
            target.Change(c => c.BackgroundColor = 0xFF0000FF);
            target.Change(c => { c.BackgroundColor = 0xFFFFFFFF; c.Grid.FlatOrigin = default(PointD); c.Texture = new(CanvasTextureKind.Graph,CanvasTextureFit.Tile,1); });
            foreach (int pitch in new[] { 48, 64 })
            {
                target.Change(c => c.Texture = c.Texture! with { Scale = pitch / 48d });
                using var grid = Draw();
                check($"graph paper has a real {pitch}px interval with space for 36px lettering",
                    grid.GetPixel(pitch,13).Green + 10 < grid.GetPixel(pitch-6,13).Green &&
                    grid.GetPixel(pitch/2,13).Green > grid.GetPixel(pitch,13).Green + 10);
            }
            target.Change(c => c.BackgroundColor = 0xFF0000FF);
            target.Change(c => c.Texture = texture with { Opacity = 0 });
            using (var image = Draw()) check("zero texture opacity makes the complete background transparent", image.Pixels.All(p => p.Alpha == 0));
            var marked = session.Document.Clone();
            marked.Elements.Add(new CanvasElement { Kind = ElementKind.Rectangle, Width = 18, Height = 20,
                Transform = Affine2D.Translation(10,10), Style = new() { PrimaryColor = 0xFF009900, Fill = 0xFF009900 } });
            using (var image = SKBitmap.Decode(renderer.ExportPng(marked, session.Assets, useAuthoredFrame:false)))
                check("hiding the complete background preserves drawn layers", image.Pixels.Any(p => p.Alpha == 255) && image.GetPixel(75,75).Alpha == 0);
            target.Change(c => { c.BackgroundColor = 0; c.Texture = texture; });
            using (var image = Draw()) check("a transparent base leaves image ink visible and image holes transparent",
                image.GetPixel(12,4) is {Alpha:128,Red:255,Blue:0} && image.GetPixel(4,4).Alpha == 0);
            target.Change(c => { c.BackgroundColor = 0x000000FF; c.Texture = texture with { TintWithBaseColor = true }; });
            using (var image = Draw()) check("transparent blue contributes no tint to the red image", image.GetPixel(12,4) is {Alpha:128, Red:255, Blue:0});
            target.Change(c => c.BackgroundColor = 0x800000FF);
            using (var image = Draw()) check("partly opaque blue tints the red image without dimming its alpha",
                image.GetPixel(12,4) is {Alpha:128, Red:>100 and <245, Blue:>0});
            target.Change(c => c.Texture = texture);
            using (var image = Draw()) check("50 percent texture covers ink at 50 percent and a half-opacity base in holes at 25 percent",
                image.GetPixel(12,4).Alpha == 128 && image.GetPixel(4,4).Alpha == 64);
            session.Document.LayerOpacity = .5;
            using (var image = Draw()) check("overall canvas opacity applies once to the layered texture", image.GetPixel(12,4).Alpha == 64 && image.GetPixel(4,4).Alpha == 32);
            session.Document.LayerOpacity = 1;
            using (var transparent = SKBitmap.Decode(renderer.ExportPng(session.Document, session.Assets, transparent: true)))
                check("transparent annotation export excludes canvas backgrounds", transparent.Pixels.All(pixel => pixel.Alpha == 0));
            target.Change(c => c.Texture = null);
            check("undo restores both the texture and the retained asset", session.Undo() && session.Document.Canvas.Texture == texture &&
                session.ReferencedAssetsIncludingHistory().Contains(id));
            string project = Path.Combine(folder,"project.floatcanvas");
            var store = new ProjectStore();
            Task.Run(() => store.SaveAsync(project, session.Document, session.Assets)).GetAwaiter().GetResult();
            var before = renderer.ExportPng(session.Document,session.Assets);
            string libraryPath = Path.Combine(folder, "presets.json");
            var library = new CanvasPresetLibrary(libraryPath) { HistorySession = () => session };
            var saved = library.Save("Custom",session.Document.Canvas);
            File.Delete(path);
            var reopened = Task.Run(() => store.LoadAsync(project)).GetAwaiter().GetResult();
            check("reopened project includes image bytes and produces identical output without the source file",
                before.SequenceEqual(renderer.ExportPng(reopened.Document,reopened.Assets)));
            var fresh = new EditorSession(new SceneDocument { Viewport = doc.Viewport });
            var reloaded = new CanvasPresetLibrary(libraryPath) { HistorySession = () => fresh };
            fresh.Document.Canvas = reloaded.Apply(saved.Id,fresh.Document.Canvas,doc.Viewport,doc.Viewport);
            check("a personal preset restores its image into a new workspace", fresh.Assets.TryGet(id,out _) &&
                before.SequenceEqual(renderer.ExportPng(fresh.Document,fresh.Assets)));
            var paper = library.Save("Paper", new CanvasSettings { Texture = new CanvasTexture(CanvasTextureKind.Graph,CanvasTextureFit.Tile,.65)
                { TintWithBaseColor = true, Scale = 1.25 } });
            var again = new CanvasPresetLibrary(libraryPath);
            check("a built-in texture and its opacity survive preset reload", again.Apply(paper.Id,new(),doc.Viewport,doc.Viewport).Texture == paper.Parameters.Texture);
            var independent = SubprojectCanvasSettings.FromDocument(session.Document);
            var group = new CanvasGroup { PreviewCanvas = independent };
            var independentDoc = new SceneDocument { Groups = [group] };
            check("independent canvas texture participates in resource collection", independentDoc.ReferencedAssets.Contains(id));
            string remap = new('a',64);
            check("cloning or importing an independently textured group remaps its resource", independent.Clone(new Dictionary<string,string>{{id,remap}}).Canvas.Texture?.AssetId == remap);
            LargeImagePreset(folder, check);
            if (output is not null)
            {
                Directory.CreateDirectory(output);
                var example = new SceneDocument { Viewport = new(0,0,288,144),
                    Canvas = new() { Texture = new CanvasTexture(CanvasTextureKind.Graph,CanvasTextureFit.Tile,1) { TintWithBaseColor = true } },
                    Elements = [new() { Kind = ElementKind.Text, Text = "正文  24 px", Width = 216, Height = 45, Transform = Affine2D.Translation(52,6),
                        Style = new() { FontSize = 24, PrimaryColor = 0xFF252525 } },
                        new() { Kind = ElementKind.Text, Text = "手写  36 px", Width = 236, Height = 58, Transform = Affine2D.Translation(50,48),
                        Style = new() { FontSize = 36, PrimaryColor = 0xFF252525 } }] };
                foreach (var (name,color) in new[] { ("natural",0xFFFFFFFFu), ("blue",(uint)new SKColor(134,188,223)), ("green",(uint)new SKColor(158,197,151)) })
                {
                    example.Canvas.BackgroundColor = color;
                    example.Canvas.Texture = example.Canvas.Texture! with { TintWithBaseColor = name != "natural" };
                    File.WriteAllBytes(Path.Combine(output,"graph-48-"+name+".png"),renderer.ExportPng(example,session.Assets));
                }
            }
            var uiCanvas = session.Document.Canvas.Clone();
            string language = FloatCanvas.Localization.AppText.Preference;
            try
            {
                foreach (string locale in new[] { "zh-CN", "en" })
                {
                    FloatCanvas.Localization.AppText.Initialize(locale);
                    session.Document.Canvas = uiCanvas.Clone();
                    CheckControls(folder, session, check, output is null ? null : Path.Combine(output, locale));
                }
            }
            finally { FloatCanvas.Localization.AppText.Initialize(language); }
        }
        finally
        {
            var args = new List<string> { "--profile", previousProfile };
            if (previousScope is { } scope) args.Add(scope == FloatCanvas.Windows.OverlayMonitorScope.PrimaryScreen ? "--primary-screen" : "--all-screens");
            ApplicationPaths.Configure(args.ToArray()); Directory.Delete(folder, true);
        }
    }

    private static void CheckPreviewReuse(AssetLibrary assets, string customId, Action<string,bool> check)
    {
        var original = new SceneDocument { Viewport = new(0,0,960,540), LayerOpacity = .85,
            Canvas = new() { BackgroundColor = 0x80C7DACC, Texture = new(CanvasTextureKind.Silk,CanvasTextureFit.Tile,.55)
                { Scale = 2.9, TintWithBaseColor = true } } };
        using var worker = new CanvasPreviewRenderer();
        using var reference = new SceneRenderer();
        var context = new CanvasPreviewContext(new object(),new object(),default,false,false,false);
        var camera = CanvasViewTransform.Identity;
        long sequence = 0;
        void Compare(string action, bool rebuild)
        {
            var builds = worker.TextureBackgroundBuilds;
            var scene = original.Clone();
            using var snap = new CanvasPreviewSnapshot { Context = context with { View = camera }, SceneIdentity = original, Document = scene,
                Resources = assets.Resources.ToArray(), Outputs = [new(0,0,480,540),new(480,0,480,540)], Revision = ++sequence, ContentRevision = sequence };
            using var frame = worker.Render(snap);
            using var actual = new SKBitmap(960,540); using var canvas = new SKCanvas(actual); canvas.Clear(SKColors.Transparent);
            frame.Pixels.Draw(canvas);
            using var expected = new SKBitmap(960,540); using var combined = new SKCanvas(expected); combined.Clear(SKColors.Transparent);
            var display = camera == CanvasViewTransform.Identity ? scene : SceneEvaluation.WithViewport(SceneEvaluation.Build(scene).RenderDocument,
                camera.Matrix.Inverse().TransformBounds(scene.Viewport), camera.ViewingSettings(scene.Canvas,scene.Viewport));
            foreach (var output in snap.Outputs)
            {
                using var raster = SKSurface.Create(new SKImageInfo(output.Width,output.Height,SKColorType.Bgra8888,SKAlphaType.Premul));
                var direct=raster.Canvas; direct.Clear(SKColors.Transparent); direct.Translate(-output.Left,-output.Top);
                direct.Translate((float)camera.Offset.X,(float)camera.Offset.Y); direct.Scale((float)camera.Zoom);
                reference.Draw(direct,display,assets);
                using var image=raster.Snapshot(); combined.DrawImage(image,output.Left,output.Top,new SKSamplingOptions(SKFilterMode.Nearest));
            }
            check(action + " matches a fresh render on both outputs", actual.GetPixelSpan().SequenceEqual(expected.GetPixelSpan()));
            check(action + " uses the expected background raster count", worker.TextureBackgroundBuilds - builds == (rebuild ? 2 : 0));
        }
        Compare("opening a translucent textured canvas",true);
        var element = new CanvasElement {Kind=ElementKind.Rectangle, Width=84,Height=65,Transform=Affine2D.Translation(45,355),
            Style=new(){Foreground=0xFF306060,Background=0xFF306060}};
        original.Elements.Add(element); Compare("drawing the first mark",false);
        element.Transform=Affine2D.Translation(512,40); Compare("moving the mark across monitors",false);
        camera=new(1.25,new(-32,11)); Compare("zooming and panning",true);
        element.Transform = Affine2D.Translation(95,220);
        Compare("moving a zoomed mark back across the output boundary",false);
        original.Elements.Clear(); Compare("removing the last mark in a zoomed view",false);
        var stroke = new CanvasElement {Kind = ElementKind.Freehand, Points = [new(102,90), new(124,120)],
            Style = new() { StrokeWidth = 13, Foreground = 0x9A365670 } };
        original.Elements.Add(stroke); Compare("starting a translucent freehand stroke over silk",false);
        stroke.Points.AddRange([new(445,212),new(578,239),new(682,315)]);
        Compare("extending the stroke across block and monitor boundaries",false);
        original.Elements.Clear(); Compare("undoing the stroke",false);
        original.Canvas.Grid.FlatOrigin=new(65,37); Compare("changing the texture origin",true);
        original.Canvas.Texture=original.Canvas.Texture! with {Scale=.8,Opacity=.7}; Compare("rescaling the texture and changing opacity",true);
        original.Canvas.BackgroundColor=0x604060FF; Compare("changing the tint",true);
        original.Canvas.Texture=new(CanvasTextureKind.Custom,CanvasTextureFit.Fit,1,customId); Compare("selecting a custom fit image",true);
        original.Canvas.Texture=original.Canvas.Texture with {Enabled=false}; Compare("turning texture off",false);
        original.Canvas.Texture=original.Canvas.Texture with {Enabled=true}; Compare("turning texture back on",true);
    }

    private static void LargeImagePreset(string folder, Action<string,bool> check)
    {
        using var image = new SKBitmap(new SKImageInfo(1360,1200,SKColorType.Bgra8888,SKAlphaType.Opaque));
        var pixels = image.GetPixelSpan();
        new Random(87).NextBytes(pixels);
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        using var png = image.Encode(SKEncodedImageFormat.Png,100);
        var session = new EditorSession();
        string id = session.Assets.Add(png.ToArray());
        string file = Path.Combine(folder, "large-presets.json");
        var library = new CanvasPresetLibrary(file) { HistorySession = () => session };
        var settings = new CanvasSettings { Texture = new(CanvasTextureKind.Custom, CanvasTextureFit.Center, 1, id) };
        var first = library.Save("One",settings); library.Save("Two",settings);
        var fresh = new EditorSession();
        var reopened = new CanvasPresetLibrary(file) { HistorySession = () => fresh };
        reopened.Apply(first.Id, new(), fresh.Document.Viewport, fresh.Document.Viewport);
        check("an image larger than the settings-file limit survives two presets with one stored image",
            png.Size > 4*1024*1024 && new FileInfo(file).Length < 4096 &&
            Directory.GetFiles(Path.GetDirectoryName(library.ImagePath(first.Parameters))!).Length == 1 && fresh.Assets.Get(id).Data.Length == png.Size);
    }

    private static void CheckControls(string folder, EditorSession session, Action<string,bool> check, string? output)
    {
        _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; AppTheme.Apply("light");
        var window = new CanvasOptionsTestWindow(new CanvasPresetLibrary(Path.Combine(folder,"ui.json")), () => session);
        var panel = window.Options;
        T Field<T>(string name) => (T)typeof(CanvasToolOptions).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(panel)!;
        var source = Field<ComboBox>("textureSource"); var fit = Field<ComboBox>("textureFit");
        int changes = 0;
        panel.TextureChanged += texture => { changes++; session.Document.Canvas.Texture = texture; window.Refresh(session.Document.Canvas); window.PrepareForShow(); };
        try
        {
            window.Show(); window.Refresh(session.Document.Canvas); window.PrepareForShow(); window.UpdateLayout();
            check("a saved custom background is selected when the panel opens", source.SelectedItem is ComboBoxItem {Tag: CanvasTextureKind.Custom} && changes == 0);
            var toggle = Field<CheckBox>("textureEnabled");
            var region = Field<PropertyChangeRegion>("textureRegion");
            toggle.IsChecked = false; toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            check("turning texture off hides the whole group and retains the custom image", session.Document.Canvas.Texture is {Enabled:false,AssetId:not null} &&
                !fit.IsVisible && !source.IsVisible);
            window.UpdateLayout(); window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            check("collapsing the texture block cues the remaining switch", region.CueStrength > 0 && region.ActualHeight > 0);
            toggle.IsChecked = true; toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            window.UpdateLayout(); window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            check("expanding the texture block uses the shared property cue", region.CueStrength > 0);
            check("turning texture back on restores the selected material", session.Document.Canvas.Texture is {Enabled:true,Kind:CanvasTextureKind.Custom});
            session.Document.Canvas.BackgroundColor = 0x000000FF;
            window.Refresh(session.Document.Canvas); window.UpdateLayout();
            byte[] PreviewIcon(bool enabled)
            {
                var parameters = CanvasPresetParameters.From(session.Document.Canvas);
                parameters.Texture = parameters.Texture! with { Enabled = enabled, Fit = CanvasTextureFit.Stretch, TintWithBaseColor = true };
                var icon = new CanvasParameterIcon(parameters, 48, assets:session.Assets);
                icon.Measure(new Size(48,48)); icon.Arrange(new Rect(0,0,48,48));
                var bitmap = new RenderTargetBitmap(48,48,96,96,PixelFormats.Pbgra32); bitmap.Render(icon);
                var pixels = new byte[48*48*4]; bitmap.CopyPixels(pixels,48*4,0); return pixels;
            }
            check("a saved preset with a transparent blue base still previews the image", !PreviewIcon(true).SequenceEqual(PreviewIcon(false)));
            source.IsDropDownOpen = true;
            source.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var popup = source.Template.FindName("PART_Popup", source);
            var popupBody = (FrameworkElement)(popup is OverlayPopup hosted ? hosted.Child! :
                ((System.Windows.Controls.Primitives.Popup)popup).Child);
            var viewer = (ScrollViewer)((Decorator)popupBody).Child;
            viewer.ScrollToBottom(); viewer.UpdateLayout();
            var last = (ComboBoxItem)source.Items[^1];
            double gap = popupBody.ActualHeight - last.TranslatePoint(new Point(0,last.ActualHeight), popupBody).Y;
            Console.WriteLine($"Texture list bottom gap={gap:F2} DIP, popup={popupBody.ActualHeight:F2}, items={source.Items.Count}, scroll={viewer.VerticalOffset}/{viewer.ScrollableHeight}");
            source.IsDropDownOpen = false;
            check("last material ends at the popup padding when scrolled to the bottom", gap >= 0 && gap <= 7);
            var heading = (ComboBoxItem)source.Items[^2];
            check("Custom has its own nonselectable heading and exactly one material", !heading.IsEnabled && heading.Content is TextBlock {Text: var caption} &&
                caption == FloatCanvas.Localization.AppText.Get("Canvas.TextureGroup.Custom") && last.Tag is CanvasTextureKind.Custom);
            var images = new HashSet<string>(); using var renderer = new SceneRenderer();
            session.Document.Canvas.BackgroundColor = 0xFFFFFFFF;
            session.Document.Viewport = new(0,0,480,240);
            if (output is not null) Directory.CreateDirectory(output);
            var choices = source.Items.Cast<ComboBoxItem>().Select(item => item.Tag).OfType<CanvasTextureKind>().Where(kind => kind != CanvasTextureKind.Custom).ToArray();
            check("the 16 materials start with six functional papers, then drawing surfaces and specialty papers",
                choices.SequenceEqual(new[] {CanvasTextureKind.Dots, CanvasTextureKind.Graph, CanvasTextureKind.Isometric, CanvasTextureKind.Ruled,
                    CanvasTextureKind.WritingGrid, CanvasTextureKind.Storyboard, CanvasTextureKind.Paper, CanvasTextureKind.Watercolor,
                    CanvasTextureKind.Sketch, CanvasTextureKind.Linen, CanvasTextureKind.Grain, CanvasTextureKind.Concrete,
                    CanvasTextureKind.Kraft, CanvasTextureKind.Pastel, CanvasTextureKind.RicePaper, CanvasTextureKind.Silk}));
            check("the picker lists every built-in material once", choices.Order().SequenceEqual(Enum.GetValues<CanvasTextureKind>().Where(k => k != CanvasTextureKind.Custom).Order()));
            foreach (var kind in choices)
            {
                source.SelectedItem = source.Items.Cast<ComboBoxItem>().Single(option => Equals(option.Tag,kind));
                window.UpdateLayout();
                var png = renderer.ExportPng(session.Document, session.Assets);
                images.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png)));
                if (output is not null) File.WriteAllBytes(Path.Combine(output,kind+".png"),png);
                check(kind + " selects a tiled background and shows its controls", session.Document.Canvas.Texture is {Fit: CanvasTextureFit.Tile} t &&
                    t.Kind == kind && fit.IsVisible);
            }
            check("all shipped textures render different artworks", images.Count == choices.Length);
            session.Document.Canvas.BackgroundColor = 0xFFFFE5CC;
            source.SelectedItem = source.Items.Cast<ComboBoxItem>().Single(option => Equals(option.Tag, CanvasTextureKind.Ruled));
            var scale = Field<NumericValueField>("textureScale"); scale.Input.Text = "150";
            check("the scale control sets a material-independent factor", session.Document.Canvas.Texture?.Scale == 1.5);
            fit.SelectedItem = fit.Items.Cast<ComboBoxItem>().Single(option => Equals(option.Tag,CanvasTextureFit.Fit));
            check("the placement control updates the authored texture", session.Document.Canvas.Texture?.Fit == CanvasTextureFit.Fit);
            var tint = Field<CheckBox>("tintTexture");
            check("new built-in paper follows the chosen base color by default", tint.IsChecked == true && session.Document.Canvas.Texture!.TintWithBaseColor);
            tint.IsChecked = false; tint.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            check("the original paper colors can be restored", !session.Document.Canvas.Texture!.TintWithBaseColor);
            tint.IsChecked = true; tint.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Field<NumericValueField>("textureOpacity").Input.Text = "45";
            check("the opacity field edits the texture independently of its base color", session.Document.Canvas.Texture?.Opacity == .45 &&
                session.Document.Canvas.BackgroundColor == 0xFFFFE5CC);
            window.Width = window.MinWidth; window.Height = window.MinHeight; window.UpdateLayout();
            var import = Field<Button>("importTexture");
            check("built-in textures hide the custom import action and the scale remains available in fit mode",
                source.ActualWidth > 90 && !import.IsVisible && scale.IsVisible);
            window.Width = 699; window.Height = 590; window.UpdateLayout();
            if (output is not null)
            {
                window.UpdateLayout();
                var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight,96,96,PixelFormats.Pbgra32);
                bitmap.Render(window); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(output,"canvas-settings.png")); encoder.Save(file);
            }
            source.SelectedItem = source.Items.Cast<ComboBoxItem>().Single(option => Equals(option.Tag,CanvasTextureKind.Custom));
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            check("revealing the import button cues the material row", Field<PropertyChangeRegion>("materialRegion").CueStrength > 0);
            check("switching back to the imported image reuses its asset and shows the import action", import.IsVisible && session.Document.Canvas.Texture is {Kind:CanvasTextureKind.Custom, AssetId:not null});
        }
        finally { window.Close(); }
    }
}
