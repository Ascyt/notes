using LibGit2Sharp;

namespace Notes.Features.History;

/// <summary>
/// Compares what is staged with the last commit. This is done with every change in the app, so the contents of files, which can be large, are only
/// read where their ids don't say enough: a file that was only moved has the same id where it is now.
/// </summary>
public sealed class PendingChanges
{
    private static readonly CompareOptions SameContentsOnly = new()
    {
        Similarity = new SimilarityOptions { RenameDetectionMode = RenameDetectionMode.Exact }
    };

    /// <summary>
    /// The lines added and removed between two contents, which never change for the same ids. Only of what is pending, so that it doesn't grow.
    /// </summary>
    private Dictionary<(ObjectId Old, ObjectId New), (int Added, int Removed)> _lines = [];

    /// <summary>What is staged and differs from the last commit (git paths; of a file that was moved, where it is now).</summary>
    public static List<string> Paths(Repository repository)
        => [.. Compare(repository).Select(change => change.Path)];

    /// <summary>The lines of what is staged that differ from the last commit: none for a file that was only moved.</summary>
    public List<LineChanges> Lines(Repository repository)
    {
        Dictionary<(ObjectId Old, ObjectId New), (int Added, int Removed)> lines = [];
        List<LineChanges> changes = [];
        foreach (TreeEntryChanges change in Compare(repository))
        {
            // (A copy is a new file: all its lines were added)
            ObjectId old = change.Status == ChangeKind.Copied ? ObjectId.Zero : change.OldOid;
            if (!lines.TryGetValue((old, change.Oid), out (int Added, int Removed) counted))
            {
                if (!_lines.TryGetValue((old, change.Oid), out counted))
                    counted = Count(repository, old, change.Oid);
                lines[(old, change.Oid)] = counted;
            }
            changes.Add(new LineChanges(change.Path, counted.Added, counted.Removed));
        }

        _lines = lines;
        return changes;
    }

    private static List<TreeEntryChanges> Compare(Repository repository)
    {
        List<TreeEntryChanges> changes = Compare(repository, SameContentsOnly);
        // A file that is gone may be one of the new ones, moved and edited: only then git has to compare what is in them
        return changes.Any(change => change.Status == ChangeKind.Deleted)
               && changes.Any(change => change.Status is ChangeKind.Added or ChangeKind.Copied)
            ? Compare(repository, new CompareOptions())
            : changes;
    }

    private static List<TreeEntryChanges> Compare(Repository repository, CompareOptions options)
    {
        using TreeChanges changes = repository.Diff.Compare<TreeChanges>(repository.Head.Tip.Tree, DiffTargets.Index, null, null, options);
        return [.. changes];
    }

    private static (int Added, int Removed) Count(Repository repository, ObjectId old, ObjectId current)
    {
        if (old == current)
            return (0, 0);
        ContentChanges changes = repository.Diff.Compare(BlobOf(repository, old), BlobOf(repository, current));
        return (changes.LinesAdded, changes.LinesDeleted);
    }

    /// <summary>The contents with the id, or null for a file that isn't there (before it was added, or after it was deleted).</summary>
    private static Blob? BlobOf(Repository repository, ObjectId id)
        => id == ObjectId.Zero ? null : repository.Lookup<Blob>(id);
}
