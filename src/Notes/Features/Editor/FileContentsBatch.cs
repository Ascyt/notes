namespace Notes.Features.Editor;

/// <summary>How a file was on disk when it was read, to tell whether it was changed since (on the server, past the locks of the app).</summary>
public readonly record struct FileStamp(DateTime LastWriteUtc, long Length)
{
    public static FileStamp Of(string physicalPath)
    {
        FileInfo file = new(physicalPath);
        return file.Exists ? new FileStamp(file.LastWriteTimeUtc, file.Length) : default;
    }
}

/// <summary>
/// New contents of several files, which all take their places or none does (<see cref="FileContentsWriter.BeginBatch"/>). They are written next
/// to each other first, on the same disk, so that putting them in place is a rename each.
/// </summary>
/// <remarks>Disposed, it deletes what it wrote; but not if the files couldn't be put back, as it has them as they were then.</remarks>
public sealed class FileContentsBatch(string directory, Action<string> written) : IDisposable
{
    private readonly List<(string Path, FileStamp Stamp)> _files = [];
    private bool _keepsOriginals;

    /// <summary>How many files get new contents.</summary>
    public int Count => _files.Count;

    /// <summary>The files (physical paths).</summary>
    public IEnumerable<string> Paths => _files.Select(file => file.Path);

    /// <param name="stamp">How the file was when what it gets was made from it.</param>
    public async Task AddAsync(string physicalPath, byte[] contents, FileStamp stamp)
    {
        _ = Directory.CreateDirectory(directory);
        await File.WriteAllBytesAsync(NewAt(_files.Count), contents);
        _files.Add((physicalPath, stamp));
    }

    /// <summary>
    /// Puts all in place, and does <paramref name="last"/>. If any of it fails (a file is held open, or isn't as it was), those that were are
    /// put back, and it throws what went wrong.
    /// </summary>
    /// <param name="placed">Told after each.</param>
    public void PutInPlace(Action last, Action placed)
    {
        int done = 0;
        try
        {
            foreach ((string path, FileStamp stamp) in _files)
            {
                if (FileStamp.Of(path) != stamp)
                    throw new IOException($"{path} was changed on the server meanwhile.");
                // (Only File.Replace replaces a file on Windows that is open for reading, see FileContentsWriter)
                File.Replace(NewAt(done), path, OriginalAt(done));
                done++;
                placed();
            }
            last();
        }
        catch
        {
            PutBack(done);
            throw;
        }
        foreach ((string path, _) in _files)
            written(path);
    }

    private void PutBack(int count)
    {
        // (Until each is back, the directory has the only copy of it)
        _keepsOriginals = true;
        for (int i = count - 1; i >= 0; i--)
            File.Replace(OriginalAt(i), _files[i].Path, destinationBackupFileName: null);
        _keepsOriginals = false;
    }

    private string NewAt(int index) => Path.Combine(directory, index + ".new");
    private string OriginalAt(int index) => Path.Combine(directory, index + ".original");

    public void Dispose()
    {
        if (!_keepsOriginals && Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }
}
