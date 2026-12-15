using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Notes.Features.Helpers;

namespace Notes.Features.ZippedFolders;

/// <summary>What tells an archive from another one that takes its place: its name, its size and when it was last changed.</summary>
public sealed record ArchiveStamp(string Name, long Size, DateTime ModifiedUtc)
{
    public static ArchiveStamp Of(string archivePath)
    {
        FileInfo file = new(archivePath);
        return new ArchiveStamp(file.Name, file.Length, file.LastWriteTimeUtc);
    }
}

/// <summary>
/// Which archives of a folder its unzipped copy stands for: the one it was unzipped from, or those that were there when it was first used.
/// Kept in the copy (its <c>_/temp</c>, which never goes into an archive), so that it isn't forgotten when the app restarts. An archive in the
/// folder that isn't one of them was put there on the server meanwhile, and is never replaced or deleted without asking
/// (docs/development/storage-operations.md, Directories that need attention).
/// </summary>
/// <remarks>
/// Right before zipping replaces an archive, the record is deleted: what is there after a crash in the middle of that is the app's own, and is
/// recorded again when the copy is mounted.
/// </remarks>
internal static class KnownArchives
{
    private static string RecordIn(string copy) => Path.Combine(copy, PathService.ReservedName, "temp", "archive.json");

    /// <summary>Whether the copy has a record (one unzipped by an earlier version hasn't).</summary>
    public static bool AreRecordedIn(string copy) => Read(copy) is not null;

    /// <summary>Records the archives, instead of what was recorded before.</summary>
    public static void Record(string copy, IReadOnlyList<ArchiveStamp> archives)
    {
        string record = RecordIn(copy);
        string directory = Path.GetDirectoryName(record)!;
        _ = Directory.CreateDirectory(directory);
        string written = record + ".new";
        File.WriteAllText(written, JsonSerializer.Serialize(archives));
        DurableFiles.FlushFile(written);
        File.Move(written, record, overwrite: true);
        DurableFiles.FlushDirectory(directory);
    }

    /// <summary>Right before an archive is replaced: see the remarks.</summary>
    public static void Forget(string copy)
    {
        string record = RecordIn(copy);
        if (!File.Exists(record))
            return;
        File.Delete(record);
        DurableFiles.FlushDirectory(Path.GetDirectoryName(record)!);
    }

    /// <summary>The archives that are in the folder now.</summary>
    public static List<ArchiveStamp> In(string folderPath)
        => [.. ArchivedFolder.ArchivePathsIn(folderPath).Where(File.Exists).Select(ArchiveStamp.Of)];

    /// <summary>The archives in the folder that its copy doesn't stand for; none where the copy has no record.</summary>
    public static List<ArchiveStamp> UnknownIn(string folderPath, string copy)
        => Read(copy) is { } known ? [.. In(folderPath).Except(known)] : [];

    /// <summary>The same as long as none of the archives in the folder changes, for what is decided by someone who saw them.</summary>
    public static string FingerprintOf(string folderPath)
        => Fingerprint(In(folderPath).Select(archive => $"{archive.Name}|{archive.Size}|{archive.ModifiedUtc.Ticks}"));

    public static string Fingerprint(IEnumerable<string> lines)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))));

    private static List<ArchiveStamp>? Read(string copy)
    {
        try
        {
            return JsonSerializer.Deserialize<List<ArchiveStamp>>(File.ReadAllText(RecordIn(copy)));
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// An archive is to be replaced that isn't the one that was unzipped (<see cref="KnownArchives"/>): nothing was changed.
/// </summary>
public sealed class ArchiveChangedException(string folderPath)
    : IOException($"The archive in {folderPath} was changed while it was unzipped: it isn't replaced.");
