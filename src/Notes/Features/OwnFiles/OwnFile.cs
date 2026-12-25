namespace Notes.Features.OwnFiles;

/// <summary>
/// A kind of file that the app keeps in a directory to say something about it (docs/development/own-files.md). None is an entry: it is never
/// listed, and its name is no valid one, so no path, upload, create or rename can ever lead to it. Whatever has to do with all of them (the
/// index, the history, copies, archives, …) goes by <see cref="All"/>, so a new kind is one more line here.
/// </summary>
public sealed class OwnFile
{
    /// <summary>The permissions of the directory (docs/administration/permissions.md), which only admins ever see.</summary>
    public static OwnFile Permissions { get; } = new(".perms.json", isSettings: true);

    /// <summary>What makes the directory a list (docs/administration/lists.md).</summary>
    public static OwnFile ListDefinition { get; } = new(".listdef.json", isSettings: false);

    /// <summary>The keywords of the directory and of its files (docs/administration/keywords.md), which have permissions of their own.</summary>
    public static OwnFile Keywords { get; } = new(".keywords.json", isSettings: true);

    /// <summary>The configuration of the directory, such as its options (docs/administration/configuration.md).</summary>
    public static OwnFile Configuration { get; } = new(".config.json", isSettings: true);

    /// <summary>
    /// All there are. The permissions first, for whoever puts them somewhere one by one: the directory is then never there without them. The
    /// configuration last: with it there, all of them are.
    /// </summary>
    public static IReadOnlyList<OwnFile> All { get; } = [Permissions, ListDefinition, Keywords, Configuration];

    public static IReadOnlyList<string> Names { get; } = [.. All.Select(file => file.Name)];

    private OwnFile(string name, bool isSettings)
    {
        Name = name;
        IsSettings = isSettings;
    }

    public string Name { get; }

    /// <summary>
    /// Whether it decides who may do what, or says what not everyone who may open the directory may know. Then only an admin's copy or download
    /// takes it along, and an archive that is unzipped never brings one in. Any other goes along with its directory, whoever copies, moves,
    /// downloads or unzips it, so it must not hold anything that who may open the directory may not know, or that gives access to anything.
    /// </summary>
    public bool IsSettings { get; }

    /// <summary>Whether a file of this name is one of this kind (however it is spelled: not every file system tells the case apart).</summary>
    public bool Is(string? fileName) => string.Equals(fileName, Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>The kind that a file of this name is, or null if it is an ordinary file.</summary>
    public static OwnFile? Of(string? fileName) => All.FirstOrDefault(file => file.Is(fileName));

    public static bool IsOwnFile(string? fileName) => Of(fileName) is not null;

    /// <summary>Whether a file of this name is one with settings (<see cref="IsSettings"/>).</summary>
    public static bool IsSettingsFile(string? fileName) => Of(fileName) is { IsSettings: true };
}
