using L = FloatCanvas.Localization.AppText;

namespace FloatCanvas.Core;

public sealed partial class EditorSession
{
    public const int MaximumLayerNameLength = 1024;

    private static string? NormalizeInsertionName(string? name)
    {
        name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        if (name?.Length > MaximumLayerNameLength) throw new ArgumentException(L.Get("Layers.NameTooLong"), nameof(name));
        return name;
    }

    private string NextGroupName()
    {
        var names = Document.Groups.Select(group => group.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int index = 1; index <= names.Count + 1; index++)
        {
            string name = L.Format("Layers.NumberedGroup", index);
            if (!names.Contains(name)) return name;
        }
        throw new InvalidOperationException("Cannot allocate a group name.");
    }

    /// <summary>Renames one layer, including a locked layer, without changing its content or selection.</summary>
    public void RenameElement(Guid id, string? name)
        => RenameLayer(id, name);

    public void RenameLayer(Guid id, string? name)
    {
        name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        if (name?.Length > MaximumLayerNameLength) throw new ArgumentException(L.Get("Layers.NameTooLong"), nameof(name));
        var group = Document.Groups.Find(item => item.Id == id);
        var instance = group is null ? Document.Instances.Find(item => item.Id == id) : null;
        var element = group is null && instance is null ? Document.Elements.Find(item => item.Id == id) ??
            throw new InvalidOperationException(L.Get("Inspector.LayerMissing")) : null;
        string? previous = group?.Name ?? instance?.Name ?? element?.Name;
        if (element is null) name ??= "";
        if (previous == name) return;
        EnsureWritableParent(EditScopeId);
        if (IsTransactionActive) throw new InvalidOperationException(L.Get("History.TransactionAlreadyActive"));
        void Apply(string? value)
        {
            if (element is not null) element.Name = value;
            else if (group is not null) group.Name = value!;
            else instance!.Name = value!;
        }

        var selectedBefore = Selection.ToHashSet();
        Apply(name);
        try { SceneLimits.ValidateCapacity(Document); }
        catch { Apply(previous); throw; }
        long before = ContentVersion;
        TransactionId++;
        PruneSelection();
        ContentVersion = ++nextContentVersion;
        redo.Clear();
        long bytes = 128L + ((name?.Length ?? 0) + (previous?.Length ?? 0)) * 2L + 32L * (selectedBefore.Count + Selection.Count);
        undo.Add(new(L.Get("Layers.Rename"), null, null, selectedBefore, [.. Selection], bytes, ++sequence, [],
            before, ContentVersion, Rename: new(id, previous, name)));
        TrimHistory();
        OnChanged(contentChanged: true, preserveContentVersion: true, definitionsUnchanged: true, topologyValidated: true);
        RaiseContentCommitted(Document, EditScopeVersion);
    }

    private sealed record NameEdit(Guid Id, string? Original, string? Replacement);

    private void SetLayerName(Guid id, string? name)
    {
        if (Document.Groups.Find(item => item.Id == id) is { } group) group.Name = name ?? "";
        else if (Document.Instances.Find(item => item.Id == id) is { } instance) instance.Name = name ?? "";
        else if (Document.Elements.Find(item => item.Id == id) is { } element) element.Name = name;
        else throw new InvalidOperationException(L.Get("Inspector.LayerMissing"));
    }
}
