using System.Collections.Concurrent;

namespace Notes.Features.ZippedFolders.Problems;

/// <summary>
/// The problems of the folders, as they were found when each was last looked at (<see cref="FolderProblemFinder.LookForProblems"/>), in memory: what
/// shows them reads them from here, without looking at the disk. By the physical path of the folder (where its archive is).
/// </summary>
public sealed class FolderProblems
{
    private readonly ConcurrentDictionary<string, IReadOnlyList<FolderProblem>> _found = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A folder has others than before.</summary>
    public event Action? Changed;

    /// <summary>One that the folder didn't have the last time it was looked at.</summary>
    public event Action<FolderWithProblem>? Found;

    public bool IsEmpty => _found.IsEmpty;

    public IReadOnlyList<FolderProblem> Of(string folder)
        => _found.TryGetValue(folder, out IReadOnlyList<FolderProblem>? problems) ? problems : [];

    /// <summary>All of them, by the path of their folder.</summary>
    public IReadOnlyList<FolderWithProblem> All
        => [.. _found.OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
            .SelectMany(entry => entry.Value.Select(problem => new FolderWithProblem(entry.Key, problem)))];

    /// <summary>What the folder has now, instead of what it had.</summary>
    public void Set(string folder, IReadOnlyList<FolderProblem> problems)
    {
        IReadOnlyList<FolderProblem> before = Of(folder);
        if (before.SequenceEqual(problems))
            return;
        if (problems.Count == 0)
            _ = _found.TryRemove(folder, out _);
        else
            _found[folder] = problems;
        Changed?.Invoke();
        foreach (FolderProblem problem in problems.Where(problem => before.All(other => other.Kind != problem.Kind)))
            Found?.Invoke(new FolderWithProblem(folder, problem));
    }
}
