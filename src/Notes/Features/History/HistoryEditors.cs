namespace Notes.Features.History;

/// <summary>
/// Who changed what since the last commit, by git path (see <see cref="HistoryPaths"/>): every user who did, as several may edit one file at
/// once. A directory stands for everything in it.
/// </summary>
public sealed class HistoryEditors
{
    private readonly Dictionary<string, List<HistoryAuthor>> _editors = new(StringComparer.OrdinalIgnoreCase);

    public void Record(string path, HistoryAuthor author)
    {
        if (!_editors.TryGetValue(path, out List<HistoryAuthor>? authors))
            _editors[path] = authors = [];
        if (!authors.Contains(author))
            authors.Add(author);
    }

    /// <summary>
    /// Who changed the path: everyone who changed it or a directory it is in (in the order they first did), the app alone if nobody did (it
    /// was changed outside of the app).
    /// </summary>
    public IReadOnlyList<HistoryAuthor> AuthorsOf(string path)
    {
        List<HistoryAuthor> found = [];
        for (string? current = path; current is not null; current = HistoryPaths.FolderOf(current))
        {
            if (_editors.TryGetValue(current, out List<HistoryAuthor>? authors))
                found.AddRange(authors.Where(author => !found.Contains(author)));
        }

        return found.Count == 0 ? [HistoryAuthor.App] : found;
    }

    /// <summary>Whether nobody changed the path (or a directory it is in) in the app since the last commit.</summary>
    public bool IsUnrecorded(string path)
        => AuthorsOf(path) is [var only] && only == HistoryAuthor.App;

    /// <summary>Everything was committed.</summary>
    public void Clear()
        => _editors.Clear();
}
