using Notes.Pages.Browse;

namespace Notes.Features.Runner;

/// <summary>The groups of a listing, in the order the listing shows them: matches of a rule are tried in this order.</summary>
public enum RunnerEntryGroup
{
    Directory,
    List,
    File,
    Media,
}

/// <summary>An entry of a directory the runner may go to.</summary>
/// <param name="Name">Its name (the last part of its address).</param>
/// <param name="Title">The name it is shown with in place of its own (a markdown file's title), or null.</param>
/// <param name="Group">Which group of the listing it is in.</param>
/// <param name="VirtualPath">Its virtual path.</param>
/// <param name="CanGoInto">Whether the runner can go on below it: a directory that can be opened, with what is in it on disk.</param>
/// <param name="PasswordLocked">Whether a password locks it for the user (going there asks for it).</param>
public sealed record RunnerCandidate(string Name, string? Title, RunnerEntryGroup Group, string VirtualPath, bool CanGoInto,
    bool PasswordLocked = false)
{
    public bool IsDirectory => Group is RunnerEntryGroup.Directory or RunnerEntryGroup.List;

    /// <summary>The icon of the listing (Font Awesome classes).</summary>
    public string Icon => IsDirectory ? EntryIcons.OfDirectory(Group == RunnerEntryGroup.List) : EntryIcons.OfFile(Name);

    /// <summary>The name the listing shows: the title, or the name itself where there is none (a directory, say).</summary>
    public string ShownName => Title ?? Name;
}

/// <summary>
/// Which entries of a directory one part of a runner query (between two <c>/</c>) means, best first. The rules are tried from the top, and the
/// first that matches anything decides; within a rule directories come before lists, lists before files and files before media, each in the order of the
/// listing. Case doesn't matter.
/// </summary>
public static class RunnerMatching
{
    /// <summary>The rules, in the order they are tried.</summary>
    private static readonly Func<RunnerCandidate, string, bool>[] Rules =
    [
        // 1. The name itself
        (entry, part) => string.Equals(entry.Name, part, StringComparison.OrdinalIgnoreCase),
        // 2. The start of the name it is shown with
        (entry, part) => entry.ShownName.StartsWith(part, StringComparison.OrdinalIgnoreCase),
        // 3. The start of the name
        (entry, part) => entry.Name.StartsWith(part, StringComparison.OrdinalIgnoreCase),
        // 4. Somewhere in the name it is shown with
        (entry, part) => entry.ShownName.Contains(part, StringComparison.OrdinalIgnoreCase),
        // 5. Somewhere in the name
        (entry, part) => entry.Name.Contains(part, StringComparison.OrdinalIgnoreCase),
    ];

    /// <summary>
    /// The entries the part matches, best first: those of the first rule that matches anything, then those of the rules after it, each entry
    /// once (where it matches first).
    /// </summary>
    /// <param name="candidates">The entries of the directory, in the order of the listing within each group.</param>
    public static List<RunnerCandidate> Match(string part, IReadOnlyList<RunnerCandidate> candidates)
    {
        List<RunnerCandidate> matches = [];
        HashSet<RunnerCandidate> taken = new(ReferenceEqualityComparer.Instance);
        foreach (Func<RunnerCandidate, string, bool> rule in Rules)
            // (OrderBy is stable: within a group, the listing's order stays)
            foreach (RunnerCandidate candidate in candidates.Where(candidate => rule(candidate, part)).OrderBy(candidate => candidate.Group))
                if (taken.Add(candidate))
                    matches.Add(candidate);
        return matches;
    }
}
