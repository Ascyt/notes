namespace Notes.Features.Permissions;

/// <summary>The valid content of the <c>.perms.json</c> of one folder (docs/administration/permissions.md).</summary>
/// <param name="perms">The permissions of the folder, and of what is in it unless it says otherwise.</param>
/// <param name="files">Those of its files that have an entry, by their name (which is there by the name only, so also before the file is).</param>
public sealed class FolderPerms(PermsBlock perms, IReadOnlyDictionary<string, PermsBlock> files)
{
    private readonly Dictionary<string, PermsBlock> _files = new(files, StringComparer.OrdinalIgnoreCase);

    public PermsBlock Perms { get; } = perms;

    /// <summary>The permissions in the file's own entry, or null if it has none (those of the folder apply then).</summary>
    public PermsBlock? FindFile(string name)
        => _files.GetValueOrDefault(name);
}
