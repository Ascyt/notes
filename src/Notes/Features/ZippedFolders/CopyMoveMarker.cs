using System.Text.Json;
using Notes.Features.Bridges;
using Notes.Features.Helpers;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// Says on the disk that the unzipped copies of an entry are being taken along (<see cref="UnzippedCopyMover"/>), from before the first of them
/// is moved until they are where they belong. In the work directory (<c>_/temp/zipping/moving</c>) of the entry's location.
/// </summary>
/// <param name="WorkDirectory">The work directory of zipping (<c>_/temp/zipping</c>).</param>
internal sealed record CopyMoveMarker(string WorkDirectory, string MarkerPath, EntryMove Move)
{
    private const string MovingKind = "moving";
    private const string Extension = ".json";

    /// <summary>As written: relative to the location, which may be mounted elsewhere at the next start.</summary>
    private sealed record Written(string From, string? To);

    /// <summary>Next to the marker: where the copies of an entry that is deleted are until it is gone.</summary>
    public string StagingPath => Path.ChangeExtension(MarkerPath, null);

    private static string WorkDirectoryOf(EntryLocation location) => Path.Combine(location.DataDirectory, "temp", ArchivedFolders.ZippingKind);

    public static CopyMoveMarker Write(EntryLocation location, EntryMove move)
    {
        string workDirectory = WorkDirectoryOf(location);
        string directory = Path.Combine(workDirectory, MovingKind);
        _ = Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, Guid.NewGuid().ToString("N") + Extension);
        string Relative(string physicalPath) => Path.GetRelativePath(location.PhysicalPath, physicalPath);
        File.WriteAllText(path, JsonSerializer.Serialize(new Written(Relative(move.From), move.To is null ? null : Relative(move.To))));
        DurableFiles.FlushFile(path);
        DurableFiles.FlushDirectory(directory);
        return new CopyMoveMarker(workDirectory, path, move);
    }

    /// <summary>The markers in the location. One that was only half written was before anything was moved, and goes.</summary>
    public static List<CopyMoveMarker> In(EntryLocation location, ILogger logger)
    {
        string workDirectory = WorkDirectoryOf(location);
        string directory = Path.Combine(workDirectory, MovingKind);
        List<CopyMoveMarker> found = [];
        if (!Directory.Exists(directory))
            return found;
        foreach (string path in Directory.GetFiles(directory, "*" + Extension))
        {
            try
            {
                Written written = JsonSerializer.Deserialize<Written>(File.ReadAllText(path)) ?? throw new JsonException("It is empty.");
                string Full(string relativePath) => PhysicalPaths.Normalize(Path.Combine(location.PhysicalPath, relativePath));
                found.Add(new CopyMoveMarker(workDirectory, path, new EntryMove(Full(written.From), written.To is null ? null : Full(written.To))));
            }
            catch (JsonException e)
            {
                logger.LogWarning(e, "{marker} was only half written when the app stopped: nothing had been moved", path);
                File.Delete(path);
            }
        }
        return found;
    }

    public void Delete()
    {
        File.Delete(MarkerPath);
        DurableFiles.FlushDirectory(Path.GetDirectoryName(MarkerPath)!);
    }

    /// <summary>
    /// Renames a directory of copies, through to the disk. Where it goes may be a directory that was only on the way to copies; anything else
    /// that is there is never replaced.
    /// </summary>
    /// <param name="tries">How often it is tried: on Windows, a virus scanner may have a file open for a moment.</param>
    public static void Rename(string from, string to, int tries = 1)
    {
        if (!PhysicalPaths.IsSame(from, to))
            DiskEntries.DeleteIfOnlyDirectories(to);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        for (int left = tries; ; left--)
        {
            try
            {
                Directory.Move(from, to);
                break;
            }
            catch (IOException) when (left > 1 && !Directory.Exists(to))
            {
                Thread.Sleep(100);
            }
        }
        DurableFiles.FlushDirectory(Path.GetDirectoryName(to)!);
        DurableFiles.FlushDirectory(Path.GetDirectoryName(from)!);
    }
}
