using System.Collections.Concurrent;

namespace Notes.Features.OwnFiles;

/// <summary>
/// What the files of one kind say in each directory. A file is read once and kept until any of the app's own files change
/// (<see cref="OwnFileStore.Version"/>); that a directory has none is known without a look at the disk.
/// </summary>
/// <typeparam name="TState">What a file says, or why it can't be used.</typeparam>
public abstract class OwnFileStates<TState>(OwnFileStore files, OwnFile file, ILogger logger)
{
    /// <summary>What was read while the files had a version, by the path of the file.</summary>
    private sealed record Known(long Version, ConcurrentDictionary<string, TState> States);

    private volatile Known _known = new(-1, []);

    /// <summary>For a directory without the file.</summary>
    protected abstract TState Missing { get; }

    /// <summary>For a file that is there but can't be read from the disk.</summary>
    protected abstract TState Unreadable { get; }

    /// <param name="path">Where the text is from (for the log).</param>
    protected abstract TState Parse(string text, string path);

    public TState Get(string physicalDirectory)
    {
        if (!files.MayHave(physicalDirectory, file))
            return Missing;

        // (The version is looked at before the file: what is read while it is being replaced is only kept for the version before)
        long version = files.Version;
        string path = files.PathOf(physicalDirectory, file);
        // Where it isn't known whether there is one, it may have changed without the app being told
        if (!files.Knows(physicalDirectory))
            return Read(path);

        Known known = _known;
        if (known.Version != version)
            _known = known = new Known(version, new(StringComparer.OrdinalIgnoreCase));
        return known.States.GetOrAdd(path, Read);
    }

    private TState Read(string path)
    {
        string text;
        try
        {
            if (!File.Exists(path))
                return Missing;
            text = OwnFileStore.Read(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Could not read {path}", path);
            return Unreadable;
        }
        return Parse(text, path);
    }
}
