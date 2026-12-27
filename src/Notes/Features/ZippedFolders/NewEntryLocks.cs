using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Helpers;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// What is locked (<see cref="EntryLocks"/>) while a new entry is put into a directory: its settings, which stand for the names in it, not all that
/// is in it, so that a big copy into the directory doesn't hold up everything else there (docs/development/storage-operations.md, What is
/// locked meanwhile). Whoever holds them may use a name that <see cref="IsFree"/>.
/// </summary>
/// <param name="resolver">Which directories are archived (the app always has it; the tests of uploads alone go without).</param>
public sealed class NewEntryLocks(EntryLocks entryLocks, EntryLocations locations, FolderConfigStore configs,
    ArchiveSettingsResolver? resolver = null)
{
    /// <summary>
    /// The paths to lock for a new entry in the directory (physical). Below an <c>onLowestLevel</c> folder that is all of the directory, which
    /// may become an archived one with its first file.
    /// </summary>
    public string PathFor(string physicalDirectory)
        => resolver?.IsBelowLowestLevel(physicalDirectory) == true ? physicalDirectory : configs.ConfigPathOf(physicalDirectory);

    /// <summary>Whether nothing is at the path (physical), and nothing is on its way there.</summary>
    public bool IsFree(string physicalPath) => locations.IsFree(physicalPath) && !entryLocks.IsHeldElsewhere(physicalPath);
}
