using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using FloatCanvas.Core;
using FloatCanvas.Storage;
using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.App;

/// <summary>Portable canvas values; omitted calibration uses default reference geometry.</summary>
internal sealed class CanvasPresetParameters
{
    [JsonIgnore] internal bool ResetProjection { get; set; }
    public uint BackgroundColor { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CanvasTexture? Texture { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public PointD? TextureGridOrigin { get; set; }
    public bool DepthPriorityOcclusion { get; set; }
    public bool ProjectionEnabled { get; set; }
    public int Columns { get; set; } = 8;
    public int Rows { get; set; } = 6;
    public bool GridVisible { get; set; }
    public uint GridColor { get; set; } = 0x80FFFFFF;
    public double GridWidth { get; set; } = 1;
    public StrokePattern GridPattern { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? FlatCellSize { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CanvasProjectionSettings? Calibration { get; set; }
    public PointD FlatTranslation { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? PlaneCellSize { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public PointD? PlaneOrigin { get; set; }
    internal bool IsValid => Texture?.IsValid != false && Columns is >= 1 and <= CanvasCalibration.MaximumGridCount &&
        Rows is >= 1 and <= CanvasCalibration.MaximumGridCount && double.IsFinite(GridWidth) && GridWidth is > 0 and <= 64 && Enum.IsDefined(GridPattern) &&
        (FlatCellSize is null || double.IsFinite(FlatCellSize.Value) && FlatCellSize is >= CanvasGridGeometry.MinimumCellSize and <= CanvasGridGeometry.MaximumCellSize) &&
        (PlaneCellSize is null || double.IsFinite(PlaneCellSize.Value) && PlaneCellSize is >= CanvasGridGeometry.MinimumCellSize and <= CanvasGridGeometry.MaximumCellSize) &&
        (PlaneOrigin is null || double.IsFinite(PlaneOrigin.Value.X) && double.IsFinite(PlaneOrigin.Value.Y)) &&
        (TextureGridOrigin is null || double.IsFinite(TextureGridOrigin.Value.X) && double.IsFinite(TextureGridOrigin.Value.Y)) && ValidCalibration();
    internal CanvasPresetParameters Clone()
    {
        var copy = (CanvasPresetParameters)MemberwiseClone(); copy.Calibration = Calibration?.Clone(); return copy;
    }
    internal bool Matches(CanvasPresetParameters other) => BackgroundColor == other.BackgroundColor && Texture == other.Texture && DepthPriorityOcclusion == other.DepthPriorityOcclusion && ProjectionEnabled == other.ProjectionEnabled &&
        (TextureGridOrigin is null || TextureGridOrigin == other.TextureGridOrigin) && FlatTranslation == other.FlatTranslation && MatchesGrid(other) && Columns == other.Columns && Rows == other.Rows && GridVisible == other.GridVisible && GridColor == other.GridColor &&
        GridWidth == other.GridWidth && GridPattern == other.GridPattern && (FlatCellSize is null || FlatCellSize == other.FlatCellSize) && (Calibration is null || other.Calibration is { } c &&
            Calibration.Enabled == c.Enabled && Calibration.Columns == c.Columns && Calibration.Rows == c.Rows &&
            Calibration.Origin == c.Origin && Calibration.CellSize == c.CellSize && CanvasProjectionGeometry.ResolvePlaneBounds(Calibration) == CanvasProjectionGeometry.ResolvePlaneBounds(c) && Calibration.PinPoint == c.PinPoint && Calibration.Matrix == c.Matrix &&
            Calibration.PinLocation == c.PinLocation && Calibration.ReferenceBounds == c.ReferenceBounds && Calibration.Quad.SequenceEqual(c.Quad));
    private bool MatchesGrid(CanvasPresetParameters other) =>
        (Calibration is null && PlaneCellSize is null || (PlaneCellSize ?? Calibration?.CellSize) == (other.PlaneCellSize ?? other.Calibration?.CellSize)) &&
        (Calibration is null && PlaneOrigin is null || (PlaneOrigin ?? Calibration?.PinPoint) == (other.PlaneOrigin ?? other.Calibration?.PinPoint));
    internal static CanvasPresetParameters From(CanvasSettings settings) => new()
    {
        BackgroundColor = settings.BackgroundColor, Texture = settings.Texture, DepthPriorityOcclusion = settings.DepthPriorityOcclusion, ProjectionEnabled = settings.Projection.Enabled,
        TextureGridOrigin = settings.Texture is null ? null : settings.Grid.FlatOrigin,
        Columns = settings.Projection.Columns, Rows = settings.Projection.Rows, GridVisible = settings.Grid.Visible,
        GridColor = settings.Grid.Color, GridWidth = settings.Grid.Width, GridPattern = settings.Grid.Pattern,
        // Capture logical spacing, pin and ordinary-mode placement together.
        FlatCellSize = settings.Projection.PlaneBounds is null && settings.Projection.Enabled && settings.Projection.Quad.Count == 4
            ? settings.Projection.CellSize
            : settings.Grid.FlatCellSize ?? (settings.Projection.Quad.Count == 4 ? settings.Projection.GridCellSize : null),
        Calibration = settings.Projection.Quad.Count == 0 ? null : settings.Projection.Clone(), FlatTranslation = settings.Grid.FlatTranslation,
        PlaneCellSize = settings.Grid.PlaneCellSize, PlaneOrigin = settings.Grid.PlaneOrigin
    };
    private bool ValidCalibration()
    {
        if (Calibration is null) return true;
        if (Calibration.Quad is not { Count: 4 } || Calibration.Columns != Columns || Calibration.Rows != Rows || Calibration.Enabled != ProjectionEnabled) return false;
        // Disabled calibrations remain restorable after a desktop change. Apply checks the actual viewport before enabling.
        var projection = Calibration.Clone(); projection.Enabled = false;
        try { SceneValidation.Validate(new SceneDocument { Canvas = new() { Projection = projection } }); return true; }
        catch (InvalidDataException) { return false; }
    }
}

internal sealed class CanvasPreset
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public CanvasPresetParameters Parameters { get; set; } = new();
    [JsonIgnore] public bool IsOfficial { get; internal set; }
    internal CanvasPreset Clone() => new() { Id = Id, Name = Name, Parameters = Parameters.Clone(), IsOfficial = IsOfficial };
}

internal sealed class CanvasPresetLibrary
{
    private sealed class State
    {
        public int Version { get; set; } = 4;
        public List<CanvasPreset> Presets { get; set; } = [];
    }
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();
    private readonly string path;
    private readonly CompatibleConfiguration compatibility;
    private List<CanvasPreset> presets = [];
    private readonly PresetHistory<CanvasPreset> history;
    internal Func<EditorSession>? HistorySession { get; set; }
    internal bool CanEdit { get; } = true;
    internal static CanvasPresetLibrary OfficialOnly() => new(readOnly: true);
    private CanvasPresetLibrary(bool readOnly) { path = ""; compatibility=new(path); history = new(path, preset => preset.Id, preset => preset.Clone(), JsonOptions); CanEdit = !readOnly; }

    internal CanvasPresetLibrary(string? path = null)
    {
        this.path = Path.GetFullPath(path ?? Path.Combine(ApplicationPaths.ProfileDirectory, "canvas-presets.json"));
        compatibility=new(this.path);
        history = new(this.path, preset => preset.Id, preset => preset.Clone(), JsonOptions);
        if (!File.Exists(this.path)) return;
        try
        {
            var state = compatibility.Read<State>(JsonOptions);
            foreach(var preset in state.Presets.Where(p=>p?.Parameters is not null && !p.Parameters.IsValid && p.Parameters.Calibration is not null))
                preset.Parameters.Calibration=null;
            if (state is null || state.Version is not (1 or 2 or 3 or 4) || state.Presets is null || state.Presets.Count > 1000 ||
                state.Presets.Any(p => p is null || p.Id is not { Length: > 5 and <= 80 } || !p.Id.StartsWith("user-", StringComparison.Ordinal) ||
                    !ValidName(p.Name) || p.Parameters is null || !p.Parameters.IsValid) ||
                state.Presets.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != state.Presets.Count)
                throw new InvalidDataException(L.Get("CanvasPreset.InvalidLibrary"));
            presets = state.Presets.Select(p => p.Clone()).ToList();
            compatibility.Capture(state,JsonOptions);
        }
        catch (JsonException ex) { throw new InvalidDataException(L.Get("CanvasPreset.InvalidLibrary"), ex); }
    }

    internal IReadOnlyList<CanvasPreset> Official =>
    [
        OfficialPreset("transparent", new() { GridColor = ColorLibrary.ForegroundRed }),
        OfficialPreset("whiteboard", new() { BackgroundColor = 0xFFFFFFFF, GridColor = ColorLibrary.ForegroundRed }),
        OfficialPreset("blackboard", new() { BackgroundColor = BuiltInColors.Black, Texture = new(CanvasTextureKind.Pastel, CanvasTextureFit.Tile, 1), GridColor = ColorLibrary.ForegroundRed }),
        OfficialPreset("notes", new() { BackgroundColor = 0xFFFFFFFF, Texture = new(CanvasTextureKind.Ruled, CanvasTextureFit.Tile, 1), GridColor = ColorLibrary.ForegroundRed }),
        OfficialPreset("graph", new() { BackgroundColor = 0xFFFFFFFF, GridVisible = true, FlatCellSize = 48, GridColor = 0x40000000 | (BuiltInColors.Blue & 0x00FFFFFF) }),
        OfficialPreset("storyboard", new() { BackgroundColor = 0xFFFFFFFF, Texture = new CanvasTexture(CanvasTextureKind.Storyboard, CanvasTextureFit.Tile, 1) { Scale = 1.5 }, GridColor = ColorLibrary.ForegroundRed }),
        OfficialPreset("perspective", new() { ProjectionEnabled = true, GridVisible = true, Columns = 10, Rows = 6, GridWidth = 1.5, GridColor = 0x99000000 | (BuiltInColors.Blue & 0x00FFFFFF) })
    ];
    internal IReadOnlyList<CanvasPreset> User => presets.Select(p => p.Clone()).ToArray();
    internal IReadOnlyList<CanvasPreset> All => Official.Concat(User).ToArray();

    internal CanvasPreset Save(string name, CanvasSettings settings)
    {
        var parameters = CanvasPresetParameters.From(settings); Validate(name, parameters);
        if (presets.Count >= 1000) throw new InvalidDataException(L.Get("CanvasPreset.InvalidLibrary"));
        var preset = new CanvasPreset { Id = "user-" + Guid.NewGuid().ToString("N"), Name = name.Trim(), Parameters = parameters };
        StoreTexture(parameters);
        Persist(presets.Append(preset).ToList(), L.Format("PresetHistory.Create", preset.Name)); return preset.Clone();
    }
    internal void Rename(string id, string name)
    {
        var preset = FindUser(id).Clone(); Validate(name, preset.Parameters); preset.Name = name.Trim(); Replace(preset, L.Format("PresetHistory.Rename", preset.Name));
    }
    internal void Update(string id, CanvasSettings settings)
    {
        var preset = FindUser(id).Clone(); var parameters = CanvasPresetParameters.From(settings);
        Validate(preset.Name, parameters); preset.Parameters = parameters; StoreTexture(parameters);
        Replace(preset, L.Format("PresetHistory.Update", preset.Name));
    }
    internal bool Delete(string id)
    {
        var preset = presets.FirstOrDefault(p => p.Id == id); if (preset is null) return false;
        Persist(presets.Where(p => p.Id != id).ToList(), L.Format("PresetHistory.Delete", preset.Name)); return true;
    }
    internal void Move(string id, string targetId, bool after = false)
    {
        var moving = FindUser(id); var target = FindUser(targetId);
        if (moving == target) return;
        var next = presets.ToList(); next.Remove(moving); next.Insert(next.IndexOf(target) + (after ? 1 : 0), moving);
        Persist(next, L.Format("PresetHistory.Move", moving.Name), id);
    }

    internal CanvasSettings Apply(string id, CanvasSettings current, RectD referenceViewport, RectD viewport)
    {
        var preset = All.FirstOrDefault(p => p.Id == id) ?? throw new KeyNotFoundException(id);
        RestoreTextureImage(preset);
        return Apply(preset.Parameters, current, referenceViewport, viewport);
    }
    internal string? ImagePath(CanvasPresetParameters parameters) => parameters.Texture is { IsValid: true, AssetId: { } id }
        ? Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + ".assets", id + ".png") : null;
    private void StoreTexture(CanvasPresetParameters parameters)
    {
        if (!CanEdit) throw new InvalidOperationException(L.Get("CanvasPreset.ReadOnly"));
        if (ImagePath(parameters) is not { } destination) return;
        var assets = HistorySession?.Invoke().Assets;
        if (assets is null || !assets.TryGet(parameters.Texture!.AssetId!, out var image)) throw new InvalidDataException(L.Get("Canvas.TextureMissing"));
        if (File.Exists(destination))
        {
            using var input = File.OpenRead(destination);
            if (input.Length == image.Data.Length && Convert.ToHexString(SHA256.HashData(input)).Equals(image.Id, StringComparison.OrdinalIgnoreCase)) return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = File.Create(temporary)) file.Write(image.Data.Span);
            File.Move(temporary, destination, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    internal void RestoreTextureImage(CanvasPreset preset)
    {
        if (preset.Parameters.Texture?.AssetId is not { } id) return;
        var assets = HistorySession?.Invoke().Assets ?? throw new InvalidDataException(L.Get("Canvas.TextureMissing"));
        if (assets.TryGet(id, out _)) return;
        var path = ImagePath(preset.Parameters);
        if (path is null || !File.Exists(path)) throw new InvalidDataException(L.Get("Canvas.TextureMissing"));
        using var file = File.OpenRead(path);
        var bytes = ImageImportBudget.Read(file);
        if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(id, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(L.Get("Canvas.TextureMissing"));
        FloatCanvas.Rendering.ImageDecodeBudget.ReadPixelCount(bytes);
        assets.Add(bytes);
    }
    internal static CanvasSettings Apply(CanvasPresetParameters parameters, CanvasSettings current, RectD referenceViewport, RectD viewport)
    {
        Validate("preset", parameters);
        CanvasProjectionSettings projection;
        if (parameters.ResetProjection)
        {
            projection = CanvasCalibration.CreateInitial(referenceViewport, parameters.Columns, parameters.Rows);
            if (parameters.ProjectionEnabled)
            {
                // Place the reference on the current screen, including offset monitors and independent canvases.
                PointD At(double x, double y) => new(referenceViewport.Left + x * referenceViewport.Width,
                    referenceViewport.Top + y * referenceViewport.Height);
                PointD[] ground = [At(.28,.42), At(.72,.42), At(.84,.84), At(.16,.84)];
                if (!CanvasCalibration.TryCalibrate(projection, ground, viewport, out projection, out var error))
                    throw new InvalidDataException(L.Get(error ?? "Canvas.UnstableProjection"));
            }
        }
        else if (parameters.Calibration is { } snapshot) projection = snapshot.Clone();
        else if (parameters.FlatCellSize is { } flatSize)
            projection = CanvasGridGeometry.CreateFlatReference(referenceViewport, parameters.Columns, parameters.Rows, flatSize);
        else projection = CanvasCalibration.CreateInitial(referenceViewport, parameters.Columns, parameters.Rows);
        if (parameters.ProjectionEnabled && !CanvasCalibration.IsValidProjection(projection.Matrix))
            throw new InvalidDataException(L.Get("Canvas.UnstableProjection"));
        // Applying a recipe establishes a fresh calibration reference, like Reset.
        CanvasCalibration.AdoptReference(projection);
        projection.LockedGridCellSize = null;
        projection.Enabled = parameters.ProjectionEnabled;
        var result = new CanvasSettings
        {
            BackgroundColor = parameters.BackgroundColor, Texture = parameters.Texture, DepthPriorityOcclusion = parameters.DepthPriorityOcclusion, Projection = projection,
            Grid = new() { Visible = parameters.GridVisible, Color = parameters.GridColor, Width = parameters.GridWidth, Pattern = parameters.GridPattern,
                FlatCellSize = projection.PlaneBounds is not null ? parameters.FlatCellSize ?? parameters.PlaneCellSize ?? projection.GridCellSize :
                    projection.Enabled ? projection.GridCellSize : parameters.FlatCellSize ?? projection.GridCellSize,
                FlatOrigin = (parameters.Texture is null ? current.Grid.FlatOrigin : parameters.TextureGridOrigin) ?? referenceViewport.Center, FlatTranslation = parameters.FlatTranslation,
                PlaneCellSize = parameters.PlaneCellSize, PlaneOrigin = parameters.PlaneOrigin }
        };
        CanvasProjectionGeometry.InitializePlane(result);
        SceneValidation.Validate(new SceneDocument { Canvas = result, Viewport = viewport });
        return result;
    }

    private static CanvasPreset OfficialPreset(string id, CanvasPresetParameters parameters) => new()
    {
        Id = "official.canvas-" + id, Name = L.Get("CanvasPreset." + id),
        Parameters = OfficialParameters(parameters), IsOfficial = true
    };
    private static CanvasPresetParameters OfficialParameters(CanvasPresetParameters parameters)
    { parameters.ResetProjection = true; return parameters; }
    private CanvasPreset FindUser(string id) => presets.FirstOrDefault(p => p.Id == id) ?? throw new KeyNotFoundException(id);
    private void Replace(CanvasPreset preset, string label) => Persist(presets.Select(p => p.Id == preset.Id ? preset : p).ToList(), label);
    private void Persist(List<CanvasPreset> next, string label, string? movedId = null)
    {
        if (!CanEdit) throw new InvalidOperationException(L.Get("CanvasPreset.ReadOnly"));
        history.Execute(label, presets, next, HistorySession, () => presets, values =>
        {
            if (values.Count > 1000) throw new InvalidDataException(L.Get("CanvasPreset.InvalidLibrary"));
            compatibility.Save(new State { Presets = values }, JsonOptions); presets = values;
        }, movedId);
    }
    private static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 80;
    private static JsonSerializerOptions CreateJsonOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(type =>
        {
            if (type.Type != typeof(CanvasProjectionSettings) && type.Type != typeof(Projective2D) && type.Type != typeof(PointD)) return;
            foreach (var property in type.Properties.Where(p => p.Set is not null))
            {
                if (type.Type == typeof(CanvasProjectionSettings) && property.Name == nameof(CanvasProjectionSettings.LockedGridCellSize))
                {
                    // The adjustment lock belongs to the canvas session/project, not a preset.
                    // Keep existing version-two preset files readable by older applications.
                    property.IsRequired = false; property.ShouldSerialize = (_, _) => false;
                }
                else property.IsRequired = property.Name is not (nameof(CanvasProjectionSettings.PinLocation) or nameof(CanvasProjectionSettings.PinPlanePoint) or nameof(CanvasProjectionSettings.ReferenceBounds) or nameof(CanvasProjectionSettings.PlaneBounds));
            }
        });
        return new() { WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, TypeInfoResolver = resolver };
    }
    private static void Validate(string name, CanvasPresetParameters parameters)
    {
        if (!ValidName(name)) throw new ArgumentException(L.Get("Preset.InvalidName"), nameof(name));
        ArgumentNullException.ThrowIfNull(parameters);
        if (!parameters.IsValid) throw new ArgumentException(L.Get("CanvasPreset.InvalidLibrary"), nameof(parameters));
    }
}
