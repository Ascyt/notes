namespace Notes.Features.Helpers;

/// <summary>Copying and deleting files and directories on disk.</summary>
public static class DiskEntries
{
    /// <summary>
    /// Everything in a directory and below it, without following links: the files behind one are none of its own, and may be anywhere. (The links
    /// themselves are left out too.)
    /// </summary>
    public static readonly EnumerationOptions AllWithoutLinks = new()
    {
        RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false
    };

    /// <summary>
    /// Deletes the file, or the directory with everything in it; nothing if it isn't there. Read-only files too (git writes its objects that
    /// way), which Windows refuses to delete as they are. Links are deleted, not what they lead to.
    /// </summary>
    /// <param name="work">Told each file that is deleted, if that is a step of it.</param>
    public static void Delete(string path, WorkProgress? work = null)
    {
        if (Directory.Exists(path))
        {
            foreach (string file in Directory.EnumerateFiles(path, "*", AllWithoutLinks))
                DeleteFile(file, work);
            Directory.Delete(path, recursive: true);
        }
        else if (File.Exists(path))
            DeleteFile(path, work);
    }

    /// <summary>Deletes the directory if there is nothing in it but directories (also in those); otherwise it stays, without the empty ones.</summary>
    public static void DeleteIfOnlyDirectories(string directory)
    {
        if (!Directory.Exists(directory))
            return;
        // The innermost first. Each is only deleted if it is empty, so nothing can be lost.
        foreach (string inner in Directory.EnumerateDirectories(directory, "*", AllWithoutLinks).OrderByDescending(inner => inner.Length).Append(directory))
            if (!Directory.EnumerateFileSystemEntries(inner).Any())
                Directory.Delete(inner, recursive: false);
    }

    private static void DeleteFile(string path, WorkProgress? work)
    {
        if (OperatingSystem.IsWindows())
            File.SetAttributes(path, FileAttributes.Normal);
        File.Delete(path);
        work?.Add(files: 1);
    }

    /// <summary>How many files are in the directory and below it; 0 if it isn't there.</summary>
    public static int CountFiles(string directory)
        => Directory.Exists(directory) ? Directory.EnumerateFiles(directory, "*", AllWithoutLinks).Count() : 0;

    /// <summary>
    /// Copies the file to a path that isn't taken, with the time it was last changed and its attributes (or Unix permissions), as
    /// <see cref="File.Copy(string, string)"/> does, which can't be stopped in the middle of a big file.
    /// </summary>
    /// <param name="work">Told the bytes and the file; stops it if it is cancelled (what was written is left there).</param>
    public static void CopyFile(string source, string destination, WorkProgress work)
    {
        work.ThrowIfCancelled();
        // (Not buffered by the streams: it is read and written in large pieces)
        FileStreamOptions target = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, BufferSize = 0 };
        if (!OperatingSystem.IsWindows())
            // (From the beginning: one that only some may read is never there for others)
            target.UnixCreateMode = File.GetUnixFileMode(source);
        using (FileStream from = new(source, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0, FileOptions.SequentialScan))
        using (FileStream to = new(destination, target))
            work.Copy(from, to);

        File.SetLastWriteTimeUtc(destination, File.GetLastWriteTimeUtc(source));
        // (Last, as it may become read-only. On Unix again, as the system takes some away from a file that is created.)
        if (OperatingSystem.IsWindows())
            File.SetAttributes(destination, File.GetAttributes(source));
        else
            File.SetUnixFileMode(destination, File.GetUnixFileMode(source));
        work.Add(files: 1);
    }
}
