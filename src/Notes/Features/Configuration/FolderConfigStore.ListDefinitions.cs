using Notes.Features.Helpers;

namespace Notes.Features.Configuration;

/// <summary>
/// The definitions of lists (<see cref="PathService.ListDefinitionFileName"/>), which are where the settings are and are kept track of with
/// them. What they say is for <see cref="Lists.ListDefinitionStore"/>. Whoever writes or deletes one holds its lock, as for the settings.
/// </summary>
public sealed partial class FolderConfigStore
{
    /// <summary>The definition of the directory, whether it is there or not (for the unzipped copy of an archived folder, next to its archive).</summary>
    public string ListDefinitionPathOf(string physicalDirectory)
        => Path.Combine(locations.ConfigDirectoryOf(physicalDirectory), PathService.ListDefinitionFileName);

    /// <summary>Whether the directory may have a definition: false where that is known without a look at the disk, as for most directories.</summary>
    public bool MayHaveListDefinition(string physicalDirectory)
        => !KnowsListDefinition(physicalDirectory) || _index.HasListDefinition(IndexedDirectoryOf(physicalDirectory));

    /// <summary>Whether the app is told of what becomes of the definition of the directory: it could look through its location.</summary>
    public bool KnowsListDefinition(string physicalDirectory) => _index.Knows(IndexedDirectoryOf(physicalDirectory));

    private string IndexedDirectoryOf(string physicalDirectory)
        => Path.TrimEndingDirectorySeparator(locations.ConfigDirectoryOf(physicalDirectory));

    /// <summary>The text of a file next to the settings, which may be replaced while it is read.</summary>
    internal static string ReadOwnFile(string path) => ReadFile(path);

    /// <summary>Replaces the definition in one step, as <see cref="WriteText"/> does the configuration. The text is not checked here.</summary>
    public void WriteListDefinition(string physicalDirectory, string text)
    {
        string path = ListDefinitionPathOf(physicalDirectory);
        ReplaceFile(path, text);
        _index.AddListDefinition(Path.GetDirectoryName(path)!);
        SettingsChanged();
    }

    public void DeleteListDefinition(string physicalDirectory)
    {
        string path = ListDefinitionPathOf(physicalDirectory);
        File.Delete(path);
        _index.RemoveListDefinition(Path.GetDirectoryName(path)!);
        SettingsChanged();
    }
}
