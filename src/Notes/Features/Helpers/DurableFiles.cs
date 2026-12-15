using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Notes.Features.Helpers;

/// <summary>
/// Makes sure what was written is on the disk, not only in the system's cache, before a step relies on it: a power cut otherwise loses what
/// the cache held, also where a later step (deleting what was copied or zipped) already made it to the disk.
/// </summary>
/// <remarks>
/// On Linux, a new or renamed entry is only on the disk once its directory is flushed too, which .NET has no call for: it is done with
/// <c>open</c> and <c>fsync</c> of the C library. Windows has no such step (NTFS keeps its directories in its journal), so it is skipped there.
/// </remarks>
internal static class DurableFiles
{
    /// <summary>Writes the file's contents to the disk. Also those of a read-only file (one that was copied stays read-only).</summary>
    public static void FlushFile(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            Flush(path, FileAccess.Read);
            return;
        }

        // Windows only flushes what may be written to
        FileAttributes attributes = File.GetAttributes(path);
        bool isReadOnly = attributes.HasFlag(FileAttributes.ReadOnly);
        if (isReadOnly)
            File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
        try
        {
            Flush(path, FileAccess.ReadWrite);
        }
        finally
        {
            if (isReadOnly)
                File.SetAttributes(path, attributes);
        }
    }

    private static void Flush(string path, FileAccess access)
    {
        using SafeFileHandle file = File.OpenHandle(path, FileMode.Open, access, FileShare.ReadWrite | FileShare.Delete);
        RandomAccess.FlushToDisk(file);
    }

    /// <summary>Writes the directory's list of entries (what was created, renamed or deleted in it) to the disk.</summary>
    public static void FlushDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
            return;

        int handle = Open(path, ReadOnly);
        if (handle < 0)
            throw new IOException($"Could not open {path} to flush it (error {Marshal.GetLastPInvokeError()}).");
        try
        {
            // (A file system that can't flush a directory says so: there is nothing more to be done then)
            if (Fsync(handle) != 0 && Marshal.GetLastPInvokeError() != InvalidArgument)
                throw new IOException($"Could not flush {path} (error {Marshal.GetLastPInvokeError()}).");
        }
        finally
        {
            _ = Close(handle);
        }
    }

    /// <summary>Flushes every file in the directory, then every directory in it from the deepest up, the directory itself last.</summary>
    /// <param name="work">Told each file; stops it between two files if it is cancelled.</param>
    public static void FlushTree(string directory, WorkProgress work)
    {
        foreach (string file in Directory.EnumerateFiles(directory, "*", DiskEntries.AllWithoutLinks))
        {
            work.ThrowIfCancelled();
            FlushFile(file);
            work.Add(files: 1);
        }
        FlushDirectories(directory);
    }

    /// <summary>Flushes every directory in the directory from the deepest up, the directory itself last. Not the files, which are already.</summary>
    public static void FlushDirectories(string directory)
    {
        if (OperatingSystem.IsWindows())
            return;

        foreach (string inner in Directory.EnumerateDirectories(directory, "*", DiskEntries.AllWithoutLinks).OrderByDescending(path => path.Length))
            FlushDirectory(inner);
        FlushDirectory(directory);
    }

    private const int ReadOnly = 0;
    private const int InvalidArgument = 22;

    // (DllImport rather than LibraryImport, which would need unsafe code allowed in the project; strings go as UTF-8 outside Windows)
    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int Open(string path, int flags);

    [DllImport("libc", EntryPoint = "fsync", SetLastError = true)]
    private static extern int Fsync(int handle);

    [DllImport("libc", EntryPoint = "close", SetLastError = true)]
    private static extern int Close(int handle);
}
