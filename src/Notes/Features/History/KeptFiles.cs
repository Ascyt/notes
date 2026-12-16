using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.ZippedFolders;

namespace Notes.Features.History;

/// <summary>
/// What the history keeps: every file, unless the configuration of its folder (or of the nearest folder above that has one) says
/// <c>gitignore</c>, or it is larger than <see cref="HistoryConfig.MaxFileMegabytes"/>. The files with the settings are always
/// kept (<see cref="PathService.IsSettingsFile"/>), and the app's own data (<c>_</c>) never is, nor is what lies in an archived folder besides its settings. The folders above are those of the entries:
/// above a bridge, whose history is a repository of its own, comes the directory it is mounted in.
/// </summary>
public sealed class KeptFiles(FolderConfigStore configs, HistoryPaths paths, EntryLocations locations, HistoryConfig settings)
{
    private readonly ArchiveSettingsResolver _archives = new(configs, locations);

    /// <summary>What was found out about the folders (physical paths), for as long as many files are looked at.</summary>
    private sealed class Known
    {
        public Dictionary<string, bool> LeftOut { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, bool> InArchivedFolder { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Whether the file (git path) is kept.</summary>
    public bool IsKept(string path)
        => IsKept(path, new Known());

    /// <summary>
    /// Whether the history keeps the entry (physical path): a file as <see cref="IsKept(string)"/> says, a directory unless its configuration
    /// (or the nearest one above) leaves it out. A subdirectory of one that is left out may still be kept, if its own configuration says so.
    /// </summary>
    public bool IsEntryKept(string physicalPath, bool isDirectory)
        => isDirectory
            ? !IsLeftOut(Path.TrimEndingDirectorySeparator(Path.GetFullPath(physicalPath)), new Known())
            : IsKept(paths.ToGitPath(physicalPath));

    /// <summary>The same as <see cref="IsKept(string)"/>, for many files at once: each folder is looked at only once.</summary>
    public Func<string, bool> ForManyFiles()
    {
        Known known = new();
        return path => IsKept(path, known);
    }

    /// <summary>
    /// Whether saving the configuration file (git path) with the new contents makes the history leave out its folder, or keep it again.
    /// </summary>
    public bool ChangesWhatIsKept(string path, string newContents)
    {
        if (!string.Equals(Path.GetFileName(path), PathService.ConfigFileName, StringComparison.OrdinalIgnoreCase))
            return false;

        string folder = Path.GetDirectoryName(paths.ToPhysicalPath(path))!;
        string? parent = locations.ParentOf(folder);
        Known known = new();

        bool leftOutNow = IsLeftOut(folder, known);
        // (Without a valid configuration the folder above decides, as for the one on disk)
        bool leftOutThen = ConfigParser.ParseFolder(newContents, existingFiles: null).Value is { } config
            ? config.Gitignore
            : parent is not null && IsLeftOut(parent, known);
        return leftOutNow != leftOutThen;
    }

    /// <summary>
    /// Patterns for git's exclude file that leave out what this leaves out, so that git doesn't look through it at all (they are only a
    /// shortcut: what is staged is still decided by <see cref="IsKept(string)"/>). A folder with nothing kept in it or below is left out whole;
    /// in one that is left out but holds something kept (its settings, or a subfolder kept again), only what is directly in it is left
    /// out, and git looks into what is kept. Git can't take back a pattern for something inside a folder it left out, so each folder git has to
    /// look into is taken back on its own.
    /// </summary>
    /// <remarks>Goes through all folders (not their files).</remarks>
    public List<string> ExcludePatterns()
        => PatternsInside(paths.Root, "/", new Known()) ?? ["/*"];

    /// <summary>The patterns for what is in the folder, or null if nothing in it or below is kept (then it is left out whole).</summary>
    /// <param name="pattern">The folder as a pattern (<c>/media/</c>, <c>/</c> for the root).</param>
    private List<string>? PatternsInside(string folder, string pattern, Known known)
    {
        bool leftOut = IsLeftOut(folder, known);
        string[] settingsFiles = [.. SettingsFileNames.Where(name => File.Exists(Path.Combine(folder, name)))];
        bool holdsKept = !leftOut || settingsFiles.Length > 0;
        List<string> patterns = [];
        if (leftOut)
            patterns.AddRange([pattern + "*", .. settingsFiles.Select(name => TakenBack(pattern, name))]);

        foreach (string subfolder in SubfoldersOf(folder))
        {
            string name = Path.GetFileName(subfolder);
            // The app's own data is left out by a pattern of its own
            if (paths.IsRoot(folder) && name == PathService.ReservedName)
                continue;

            string subfolderPattern = pattern + EscapeForPattern(name) + "/";
            // What a bridge hides is no part of the entries, so nothing in it is kept. Of an archived folder, only its own settings are
            // (what is in the folder has the history of its unzipped copy).
            List<string>? inside = IsArchivedFolder(subfolder)
                ? [subfolderPattern + "*", .. SettingsFileNames.Select(name => TakenBack(subfolderPattern, name))]
                : locations.IsHiddenByBridge(subfolder) ? null : PatternsInside(subfolder, subfolderPattern, known);
            if (inside is null)
            {
                // (In a folder that is left out, it already is by the folder's pattern)
                if (!leftOut)
                    patterns.Add(subfolderPattern);
                continue;
            }

            holdsKept = true;
            // Taken back from the folder's pattern, so that git looks into it
            if (leftOut)
                patterns.Add("!" + subfolderPattern);
            patterns.AddRange(inside);
        }

        return holdsKept ? patterns : null;
    }

    private static readonly string[] SettingsFileNames = [PathService.ConfigFileName, PathService.PermsFileName];

    /// <summary>The pattern that takes the file in the folder (as a pattern) back from one that leaves out everything in it.</summary>
    private static string TakenBack(string folderPattern, string name)
        => "!" + folderPattern + EscapeForPattern(name);

    /// <summary>
    /// The subfolders as git sees them: hidden ones too, links to folders not (git doesn't follow them). In order, so that the exclude file
    /// only changes when what is left out does.
    /// </summary>
    private static IEnumerable<string> SubfoldersOf(string folder)
        => Directory.EnumerateDirectories(folder, "*", new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = true })
            .Order(StringComparer.Ordinal);

    /// <summary>A name as it is, not as a pattern: what would be a wildcard (or the escape itself) is escaped.</summary>
    private static string EscapeForPattern(string name)
        => string.Concat(name.Select(character => character is '\\' or '*' or '?' or '[' ? "\\" + character : character.ToString()));

    private bool IsKept(string path, Known known)
    {
        if (path.Split('/')[0] == PathService.ReservedName)
            return false;

        // What a bridge hides is no part of the entries, though it is in the work tree; but for the settings of an archived folder, which
        // stay next to its archive while the folder is unzipped
        string physicalPath = paths.ToPhysicalPath(path);
        string folder = Path.GetDirectoryName(physicalPath)!;
        bool isSettingsFile = PathService.IsSettingsFile(Path.GetFileName(path));
        if (locations.IsHiddenByBridge(physicalPath) && !(isSettingsFile && IsUnzippedArchiveFolder(folder)))
            return false;

        // Neither is what lies next to the archive of an archived folder: while it is unzipped that is hidden too, and next to an encrypted one
        // it may be what that was to protect
        if (isSettingsFile ? locations.ParentOf(folder) is { } above && IsInArchivedFolder(above, known) : IsInArchivedFolder(folder, known))
            return false;

        // The archive of an archived folder never is: what is in it has a history of its own (in it), and it changes as a whole every time.
        // (Its name is reserved: no user's file has it.)
        if (ArchivedFolder.IsArchiveFileName(Path.GetFileName(physicalPath)))
            return false;

        // A file that grew too big leaves the history like one its gitignore left out: its earlier versions stay in it
        return isSettingsFile || (!IsLeftOut(folder, known) && !settings.IsTooBig(physicalPath));
    }

    /// <summary>Whether the (physical) folder is an archived folder whose unzipped copy is mounted there now.</summary>
    private bool IsUnzippedArchiveFolder(string folder)
        => locations.UnzippedArchives.Any(archive => string.Equals(archive.MountPath, Path.TrimEndingDirectorySeparator(folder),
            StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Whether the (physical) folder is an archived folder as it is on disk: unzipped, or with its archive in it (also where that can't be told
    /// for certain, as a configuration isn't valid).
    /// </summary>
    private bool IsArchivedFolder(string folder)
        => IsUnzippedArchiveFolder(folder)
           || (!_archives.IsLocationRoot(folder) && _archives.Resolve(folder) is { IsCertain: false } or { Settings: not null }
               && ArchivedFolders.ArchiveFileOf(folder) is not null);

    /// <summary>Whether the (physical) folder, or one above it in its location, is an archived folder whose own directory this is.</summary>
    private bool IsInArchivedFolder(string folder, Known known)
    {
        if (_archives.IsLocationRoot(folder) || locations.BridgeOf(folder) is not null)
            return false;
        if (known.InArchivedFolder.TryGetValue(folder, out bool isIn))
            return isIn;
        isIn = IsArchivedFolder(folder) || (Path.GetDirectoryName(folder) is { } above && IsInArchivedFolder(above, known));
        known.InArchivedFolder[folder] = isIn;
        return isIn;
    }

    /// <summary>
    /// What the nearest folder with a valid configuration says (an invalid one says nothing here: leaving something out of the history is never
    /// guessed). Nothing is left out without any.
    /// </summary>
    private bool IsLeftOut(string folder, Known known)
    {
        if (known.LeftOut.TryGetValue(folder, out bool leftOut))
            return leftOut;

        string? parent = locations.ParentOf(folder);
        leftOut = configs.Get(folder).Config is { } config ? config.Gitignore
            : parent is not null && IsLeftOut(parent, known);
        known.LeftOut[folder] = leftOut;
        return leftOut;
    }
}
