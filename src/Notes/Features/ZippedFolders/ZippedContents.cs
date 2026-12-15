using Notes.Features.Bridges;
using Notes.Features.Configuration;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// What is in the zipped folders that an operation takes, as it was read from their archives (<see cref="ZippedContentsReader"/>): their names
/// and configurations, so that it can be checked without unzipping them. Until it is disposed, none of them is unzipped (their gates are held), so
/// what was checked is what is in them.
/// </summary>
public sealed class ZippedContents(EntryLocations locations) : IDisposable
{
    private readonly List<FolderState> _gates = [];
    private readonly Dictionary<string, FolderConfigState> _configurations = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _passwordFolders = new(StringComparer.OrdinalIgnoreCase);
    private IDisposable? _usesOfCopies;

    internal ShownArchives Archives { get; } = new();

    /// <summary>The folders whose passwords opened the archives.</summary>
    internal IReadOnlyCollection<string> PasswordFolders => _passwordFolders;

    internal bool Holds(FolderState state) => _gates.Contains(state);

    internal void Hold(FolderState state) => _gates.Add(state);

    internal void OpenedWithPasswordOf(string passwordFolder) => _passwordFolders.Add(passwordFolder);

    /// <summary>The uses of the folders that are unzipped: these are checked in their copies.</summary>
    internal void Use(IDisposable usesOfCopies) => _usesOfCopies = usesOfCopies;

    /// <summary>What is unzipped was checked: from now on it may be zipped.</summary>
    public void StopUsingCopies()
    {
        _usesOfCopies?.Dispose();
        _usesOfCopies = null;
    }

    /// <summary>What the configuration of the directory says (by the path it would have unzipped), also where it has none.</summary>
    internal void SetConfiguration(string directory, FolderConfigState state)
    {
        _configurations[directory] = state;
        ConfigReadScope.Remember(directory, state);
    }

    /// <summary>
    /// Until the result is disposed, the folders count as unzipped for what is checked on this flow. Only for a check that doesn't wait, and
    /// that only asks: nothing of it is on the disk.
    /// </summary>
    public IDisposable Show()
    {
        IDisposable scope = ConfigReadScope.Begin();
        foreach ((string directory, FolderConfigState state) in _configurations)
            ConfigReadScope.Remember(directory, state);
        return new Showing(scope, locations.Show(Archives));
    }

    private sealed class Showing(IDisposable scope, IDisposable archives) : IDisposable
    {
        public void Dispose()
        {
            archives.Dispose();
            scope.Dispose();
        }
    }

    public void Dispose()
    {
        StopUsingCopies();
        foreach (FolderState state in _gates)
            FolderStates.LeaveGate(state);
        _gates.Clear();
    }
}
