using Notes.Features.Bridges;

namespace Notes.Features.Information;

public static class EntryTimes
{
    /// <summary>
    /// When the entry was made (UTC), or null where the disk doesn't know. Saving puts a new file in place of the old one, which only on Windows
    /// keeps the time of that; and what is in an unzipped archive was made there when it was unzipped.
    /// </summary>
    public static DateTime? MadeAt(this EntryLocations locations, FileSystemInfo entry)
        => (OperatingSystem.IsWindows() || entry is DirectoryInfo) && locations.LocationOf(entry.FullName)?.IsArchive != true
            ? entry.CreationTimeUtc : null;
}
