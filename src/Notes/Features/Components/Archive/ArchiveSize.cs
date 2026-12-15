using Notes.Features.Bridges;
using Notes.Features.Helpers;

namespace Notes.Features.Components.Archive;

/// <summary>How much goes into an archive, measured before it is written, to tell how far the writing got.</summary>
public static class ArchiveSize
{
    /// <summary>
    /// What the files of the entries (files, and everything below directories, bridges included) have together, by what is on disk now. Links
    /// and the app's own data aren't looked into, as the archive leaves them out. What can't be read is skipped: the writer reports it. It may
    /// be more than goes in (entries the user may not read are measured, but left out).
    /// </summary>
    public static (long Bytes, int Files) Measure(EntryLocations locations, IEnumerable<string> physicalPaths, CancellationToken cancellationToken)
    {
        long bytes = 0;
        int files = 0;
        EnumerationOptions options = new() { AttributesToSkip = 0, IgnoreInaccessible = true };
        Stack<DirectoryInfo> pending = new();
        foreach (string path in physicalPaths)
        {
            if (File.Exists(path))
            {
                bytes += new FileInfo(path).Length;
                files++;
            }
            else if (Directory.Exists(path))
                pending.Push(new DirectoryInfo(path));
        }

        while (pending.TryPop(out DirectoryInfo? directory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                foreach (ChildEntry child in locations.ListDirectory(directory, options))
                {
                    if (PathService.IsLink(child.Entry))
                        continue;
                    if (child.Entry is DirectoryInfo inner)
                    {
                        if (child.Name != PathService.ReservedName)
                            pending.Push(inner);
                        continue;
                    }
                    bytes += ((FileInfo)child.Entry).Length;
                    files++;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Only for telling how far it got: the writer itself says what it can't read
            }
        }

        return (bytes, files);
    }
}
