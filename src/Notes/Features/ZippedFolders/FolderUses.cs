using Notes.Features.Bridges;
using Notes.Features.Components.Archive;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Passwords;
using Notes.Features.ZippedFolders.Problems;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// What uses the unzipped folders: every request that goes into one holds a use of it until it is answered, and it isn't zipped meanwhile.
/// </summary>
public sealed class FolderUses(EntryLocations locations, IPathService paths, FolderStates states, ArchivedFolders archives,
    FolderProblemFinder problemFinder, TimeProvider time, RequestLookups? lookups = null)
{
    /// <summary>
    /// Holds a use of every unzipped folder along the virtual path (so none of them is zipped until the result is disposed), and finds the
    /// outermost archived folder along it that is zipped, which has to be unzipped first. With <paramref name="includingTarget"/> the entry
    /// at the path itself counts too (a directory that is listed, or that something is put into).
    /// </summary>
    /// <returns>The physical path of the zipped folder, or null if nothing along the path is; and the uses, which the caller disposes.</returns>
    public async Task<(string? Zipped, IDisposable Uses)> EnterAsync(string virtualPath, bool includingTarget)
    {
        string[] names = virtualPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        int count = includingTarget ? names.Length : names.Length - 1;
        for (;;)
        {
            Uses uses = new();
            bool changed = false;
            string above = locations.Root.PhysicalPath;
            for (int length = 1; length <= count && !changed; length++)
            {
                // (Only the last one may be a file, which is no archived folder: its folder's configuration was read already)
                string? found = paths.ToPhysicalPath(string.Join('/', names.Take(length)));
                // (An unzipped copy that was deleted on the server: its archive is what there is of it)
                if (found is null && archives.MountedAt(Path.Combine(above, names[length - 1])) is { MountPath: { } lost })
                {
                    _ = problemFinder.LookForProblems(lost);
                    changed = archives.MountedAt(lost) is null;
                    break;
                }
                if (found is not { } physical
                    || (length == names.Length && !(lookups?.IsDirectory(physical) ?? Directory.Exists(physical))))
                    break;
                above = physical;

                if (locations.BridgeOf(physical) is { IsArchive: true } mounted)
                {
                    // (It may have been deleted, and be there again without what was in it: see IsLost)
                    if (!KnownArchives.AreRecordedIn(mounted.PhysicalPath))
                    {
                        _ = problemFinder.LookForProblems(mounted.MountPath!);
                        changed = archives.MountedAt(mounted.MountPath!) is null;
                        if (changed)
                            continue;
                    }
                    uses.Add(await UseAsync(mounted.MountPath!));
                    // Zipped in the meantime: looked at again from the start
                    changed = archives.MountedAt(mounted.MountPath!) is null;
                    continue;
                }

                if (archives.IsZipped(physical))
                    return (physical, uses);
            }

            if (!changed)
                return (null, uses);
            uses.Dispose();
        }
    }

    /// <summary>A use of the unzipped folder: it isn't zipped until this is disposed (and then not before it wasn't used for a while).</summary>
    /// <param name="work">The operation that uses it, if it is one: cancelling that ends the wait for it.</param>
    public async Task<IDisposable> UseAsync(string folderPath, WorkProgress? work = null)
    {
        FolderState state = states.StateOf(folderPath);
        // Something needs what is in it now: a zipping that may be stopped is (the copy is still there), rather than waited for and undone
        Volatile.Read(ref state.Zipping)?.StopBecauseOpened();
        // (Waits while it is being zipped or unzipped)
        await FolderStates.EnterGateAsync(state, work);
        _ = Interlocked.Increment(ref state.Users);
        _ = state.Gate.Release();
        return new Use(() =>
        {
            Interlocked.Exchange(ref state.LastUsedTicks, time.GetUtcNow().UtcTicks);
            _ = Interlocked.Decrement(ref state.Users);
        });
    }

    /// <summary>
    /// A use of every unzipped folder that the entries (physical paths) are in, or that is inside them: for work that reads them after the
    /// request that asked for it was answered (an archive made to be downloaded).
    /// </summary>
    /// <param name="work">As for <see cref="UseAsync"/>.</param>
    public async Task<IDisposable> UseAllAroundAsync(IEnumerable<string> physicalPaths, WorkProgress? work = null)
    {
        string[] entries = [.. physicalPaths];
        return await UseThoseAsync(archive => entries.Any(entry =>
            locations.IsSameOrInside(entry, archive.PhysicalPath) || locations.IsSameOrInside(archive.PhysicalPath, entry)), work);
    }

    /// <summary>
    /// A use of every unzipped folder that the directories (physical paths) are in, or are themselves: for work that puts something into them, or
    /// takes it away, after the request that asked for it was answered.
    /// </summary>
    /// <param name="work">As for <see cref="UseAsync"/>.</param>
    public async Task<IDisposable> UseThoseWithAsync(IEnumerable<string> physicalDirectories, WorkProgress? work = null)
    {
        string[] directories = [.. physicalDirectories];
        return await UseThoseAsync(archive => directories.Any(directory => locations.IsSameOrInside(directory, archive.PhysicalPath)), work);
    }

    private async Task<IDisposable> UseThoseAsync(Func<EntryLocation, bool> isUsed, WorkProgress? work)
    {
        Uses uses = new();
        try
        {
            foreach (EntryLocation archive in locations.UnzippedArchives.Where(isUsed))
                uses.Add(await UseAsync(archive.MountPath!, work));
            return uses;
        }
        catch
        {
            uses.Dispose();
            throw;
        }
    }

    private sealed class Use(Action end) : IDisposable
    {
        private int _ended;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _ended, 1) == 0)
                end();
        }
    }

    /// <summary>Several uses, given back together.</summary>
    private sealed class Uses : IDisposable
    {
        private readonly List<IDisposable> _uses = [];

        public void Add(IDisposable use) => _uses.Add(use);

        public void Dispose()
        {
            foreach (IDisposable use in _uses)
                use.Dispose();
            _uses.Clear();
        }
    }
}
