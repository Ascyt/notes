using Notes.Features.Bridges;
using Notes.Features.Configuration.Migrations;
using Notes.Features.OwnFiles;

namespace Notes.Features.Configuration;

// What concerns many directories at once: bringing all files up to date when the app starts, finding what was changed by hand, and hearing of
// the directories that operations move, copy, delete, mount or unmount
public sealed partial class FolderConfigStore
{
    /// <summary>
    /// Brings every one of the app's own files of every location up to date on disk, which reading does only in memory, and finds them for the
    /// index (from then on, finding out whether a folder has one needs no look at the disk). Done when the app starts, before anything else uses the
    /// entries, and by the soft restart. A file that can't be brought up to date is left as it is, and logged (<see cref="Get"/> treats it as
    /// invalid). A location that can't be walked completely is logged, and looked at on disk as before.
    /// </summary>
    /// <returns>How many files were rewritten.</returns>
    public int MigrateAll()
    {
        int migrated = locations.All.Sum(location => MigrateAllIn(location));
        ReadAhead();
        files.Changed();
        return migrated;
    }

    /// <summary><see cref="MigrateAll"/> for one location (the root, a bridge, an unzipped archived folder).</summary>
    private int MigrateAllIn(EntryLocation location)
    {
        // (Walks every directory of the location, which takes a while with many)
        logger.LogInformation("Looking for configurations and permissions in {location}", location.PhysicalPath);
        if (files.WalkLocation(location) is not { } found)
            return 0;
        logger.LogInformation("Found {count} file(s) with configurations, permissions and the like in {location}", found.Count,
            location.PhysicalPath);

        // (A folder's configuration before the others: it may still have what counts in it)
        return found.OrderBy(file => !OwnFile.Configuration.Is(file.Name)).Count(MigrateFile);
    }

    /// <summary>Brings the file up to date on disk. Whether it had to be rewritten.</summary>
    private bool MigrateFile(FileInfo file)
    {
        OwnFile kind = OwnFile.Of(file.Name)!;
        ConfigMigrator? migrator = kind == OwnFile.Configuration ? reader.ConfigMigrator
            : kind == OwnFile.Permissions ? reader.PermsMigrator
            : kind == OwnFile.Keywords ? reader.KeywordsMigrator
            : otherFormats?.FirstOrDefault(format => format.File == kind)?.Migrator;
        if (migrator is null)
            return false;
        try
        {
            MigrationResult migrated = migrator.Migrate(OwnFileStore.Read(file.FullName));
            if (migrated.Error is not null)
                logger.LogError("{path} was not migrated: {error}", file.FullName, migrated.Error);
            // (Only these two can be from before there were versions. Any other file without one is wrong, and stays so until it is saved right)
            if (!migrated.Changed || (kind != OwnFile.Configuration && kind != OwnFile.Permissions && migrated.From == ConfigVersions.Zero))
                return false;

            string directory = file.DirectoryName!;
            if (kind == OwnFile.Configuration)
                WriteText(directory, migrated.Text);
            else if (kind == OwnFile.Permissions)
                WritePermsText(directory, migrated.Text);
            else if (kind == OwnFile.Keywords)
                WriteKeywordsText(directory, migrated.Text);
            else
                files.Write(directory, kind, migrated.Text);
            logger.LogInformation("Migrated {path} from {from} to {to}", file.FullName, migrated.From, migrator.Current);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not migrate {path}", file.FullName);
            return false;
        }
    }

    // ---- Keeping the index in step with what the operations change on disk. Each is told while the operation still holds the lock
    // ---- (EntryLocks, or the archived folder's gate), right after the change.

    /// <summary>
    /// What is at and below the path changed (copied there, unzipped there, put back after a failure, or gone): it is looked through again.
    /// Costs a walk of it, as part of the operation that changed it.
    /// </summary>
    public void TreeChanged(string physicalPath)
    {
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(physicalPath));
        EntriesChanged?.Invoke(path);
        ForgetCachedBelow(path);
        files.TreeChanged(path);
    }

    /// <summary>The directory was renamed or moved (to a path in the same location, or another one), and nothing else changed.</summary>
    public void TreeMoved(string fromPhysicalPath, string toPhysicalPath)
    {
        string from = Path.TrimEndingDirectorySeparator(Path.GetFullPath(fromPhysicalPath));
        string to = Path.TrimEndingDirectorySeparator(Path.GetFullPath(toPhysicalPath));
        ForgetCachedBelow(from);
        ForgetCachedBelow(to);
        EntriesMoved?.Invoke(from, to);
        files.TreeMoved(from, to);
    }

    /// <summary>An archived folder's unzipped copy was mounted (as a location of its own): it is walked for the index.</summary>
    public void LocationMounted(EntryLocation location)
    {
        ForgetCachedBelow(location.PhysicalPath);
        EntriesChanged?.Invoke(location.PhysicalPath);
        _ = files.WalkLocation(location);
        files.Changed();
    }

    /// <summary>An archived folder's unzipped copy was unmounted: nothing is known of it any more.</summary>
    public void LocationUnmounted(EntryLocation location)
    {
        ForgetCachedBelow(location.PhysicalPath);
        EntriesChanged?.Invoke(location.PhysicalPath);
        files.LocationUnmounted(location);
    }

    private void ForgetCachedBelow(string path)
    {
        foreach (string directory in _cache.Keys)
            if (string.Equals(directory, path, StringComparison.OrdinalIgnoreCase)
                || directory.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                _ = _cache.TryRemove(directory, out _);
        files.Changed();
    }

    /// <summary>
    /// Brings the index in line with the disk (a background job): finds the files with settings added, changed or deleted on the server by hand.
    /// Waits for nothing. What the app changed while it walked was told to the index already, and is kept.
    /// </summary>
    public void Rescan()
    {
        foreach (EntryLocation location in locations.All)
        {
            string[] before = [.. files.Index.WithSettings.Where(directory => locations.LocationOf(directory) == location)];
            if (files.WalkLocation(location) is not { } all)
                continue;

            // Changed on disk since it was read: read again when it is asked for next
            FileInfo[] found = [.. all.Where(file => OwnFile.IsSettingsFile(file.Name))];
            Dictionary<string, FileInfo> foundByPath = found.ToDictionary(file => file.FullName, StringComparer.OrdinalIgnoreCase);
            foreach ((string directory, Cached cached) in _cache)
            {
                Stamp?[] now = [.. new[] { ConfigPathOf(directory), PermsPathOf(directory), KeywordsPathOf(directory) }
                    .Select(path => Stamp.Of(foundByPath.GetValueOrDefault(path)))];
                // (With none it is of another location, or all were deleted: below)
                if (now.Any(stamp => stamp is not null) && !now.SequenceEqual([cached.Config, cached.Perms, cached.Keywords]))
                    _ = _cache.TryRemove(directory, out _);
            }
            // Deleted: what was read of it is forgotten too
            foreach (string gone in before.Except(found.Select(file => file.DirectoryName!), StringComparer.OrdinalIgnoreCase))
                ForgetCachedBelow(gone);
        }
        ReadAhead();
        files.Changed();
    }

    /// <summary>
    /// Reads the settings of every folder that aren't in memory yet, so that no request has to: the keywords are made of all of them
    /// (<see cref="Keywords.KeywordIndex"/>). Part of what looks through every folder anyway.
    /// </summary>
    private void ReadAhead()
    {
        // (What the index isn't sure of is looked at on disk each time in any case)
        foreach (string directory in files.Index.WithSettings.Where(files.Index.Knows))
            _ = Read(directory);
    }
}
