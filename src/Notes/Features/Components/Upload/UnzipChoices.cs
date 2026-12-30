using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Notes.Features.Bridges;
using Notes.Features.OwnFiles;
using Notes.Features.Passwords;

namespace Notes.Features.Components.Upload;

/// <summary>What was said about an uploaded archive that is to be unzipped.</summary>
/// <param name="OwnFiles">Which of the app's own files in it are to come in, or null if nothing was said about them.</param>
/// <param name="User">Who chose it, or null if that isn't known any more (the app was restarted).</param>
/// <param name="Unlocks">The passwords their browser had unlocked.</param>
public sealed record UnzipChoice(IReadOnlyList<OwnFile>? OwnFiles, ClaimsPrincipal? User, Func<Protection, bool>? Unlocks);

/// <summary>
/// What was chosen for the uploaded archives that aren't unzipped yet (<see cref="UploadedArchiveUnzipper"/>), kept in the app's data so that a
/// restart loses nothing. Never in the configuration, which says that an archive is to be unzipped: whoever may change that could bring in
/// what they may not.
/// </summary>
public sealed class UnzipChoices(EntryLocations locations, ILogger<UnzipChoices> logger)
{
    /// <summary>What is kept on disk. The size and time of the archive tell whether it is still the one that this was chosen for.</summary>
    private sealed record Kept(string Path, long Length, DateTime LastWriteUtc, string[]? OwnFiles);

    private readonly ConcurrentDictionary<string, (Kept Kept, UnzipChoice Choice)> _choices = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The archive (physical path) was uploaded with this choice, which takes the place of that for one that was there before. Called before its entry says that it is to be unzipped: the listing may have it started right then.
    /// </summary>
    public void Keep(string archive, UnzipChoice choice)
    {
        FileInfo file = new(archive);
        string path = locations.ToVirtualPath(archive);
        Kept kept = new(path, file.Length, file.LastWriteTimeUtc, choice.OwnFiles?.Select(ownFile => ownFile.Name).ToArray());
        _choices[path] = (kept, choice);
        try
        {
            string keptIn = FileOf(path);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(keptIn)!);
            File.WriteAllText(keptIn, JsonSerializer.Serialize(kept));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(e, "What is to come in with {archive} could not be kept: a restart would forget it", archive);
        }
    }

    /// <summary>What was chosen for the archive, or null if that isn't known.</summary>
    public UnzipChoice? Of(string archive)
    {
        string path = locations.ToVirtualPath(archive);
        FileInfo file = new(archive);
        bool IsOfIt(Kept kept) => file.Exists && kept.Length == file.Length && kept.LastWriteUtc == file.LastWriteTimeUtc
            && string.Equals(kept.Path, path, StringComparison.OrdinalIgnoreCase);
        if (_choices.TryGetValue(path, out (Kept Kept, UnzipChoice Choice) known))
            return IsOfIt(known.Kept) ? known.Choice : null;
        try
        {
            return File.Exists(FileOf(path)) && JsonSerializer.Deserialize<Kept>(File.ReadAllText(FileOf(path))) is { } kept && IsOfIt(kept)
                ? new UnzipChoice(kept.OwnFiles?.Select(OwnFile.Of).OfType<OwnFile>().ToArray(), User: null, Unlocks: null)
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(e, "What is to come in with {archive} could not be read", archive);
            return null;
        }
    }

    /// <summary>It was unzipped, or won't be.</summary>
    public void Forget(string archive)
    {
        string path = locations.ToVirtualPath(archive);
        _ = _choices.TryRemove(path, out _);
        try
        {
            if (File.Exists(FileOf(path)))
                File.Delete(FileOf(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(e, "What was chosen for {archive} could not be deleted", archive);
        }
    }

    // (In the data of the root, also for a bridge or an archived folder: it is found by the path of the archive, wherever that is now)
    private string FileOf(string virtualPath)
        => Path.Combine(locations.Root.DataDirectory, "temp", "unzip-choices",
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(virtualPath.ToLowerInvariant()))) + ".json");
}
