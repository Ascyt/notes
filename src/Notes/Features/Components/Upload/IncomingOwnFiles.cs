using System.Security.Claims;
using System.Text;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Components.OwnFileChoices;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Helpers;
using Notes.Features.Keywords;
using Notes.Features.Keywords.Editing;
using Notes.Features.Lists;
using Notes.Features.OwnFiles;
using Notes.Features.Passwords;
using Notes.Features.Permissions;
using Notes.Features.Preferences.Options;
using Notes.Features.Redirects;

namespace Notes.Features.Components.Upload;

/// <summary>
/// The app's own files that come in with an archive that is unzipped (docs/development/security-specification.md, Settings in archives): who
/// may bring in which, and checking what was unzipped, before it is put in place, as if each of them were saved.
/// </summary>
public sealed class IncomingOwnFiles(AccessTree tree, KeywordsForUsers keywordsForUsers, FolderSettingsReader settings,
    ListDefinitionReader definitionReader, ListDefinitionStore definitions, RedirectChecks redirects, IPathService paths, Config config,
    ConfigTexts configTexts, OwnFileTexts texts)
{
    // (Fields, as the class inside reads them)
    private readonly AccessTree _tree = tree;
    private readonly FolderSettingsReader _settings = settings;
    private readonly ListDefinitionReader _definitionReader = definitionReader;
    private readonly ListDefinitionStore _definitions = definitions;
    private readonly RedirectChecks _redirects = redirects;
    private readonly IPathService _paths = paths;
    private readonly Config _config = config;
    private readonly ConfigTexts _configTexts = configTexts;
    private readonly OwnFileTexts _texts = texts;

    /// <summary>What comes in where nothing was chosen: what needs no permission.</summary>
    public static IReadOnlyList<OwnFile> Unasked { get; } = [.. OwnFile.All.Where(file => !file.IsSettings)];

    /// <summary>Why the user can't bring such files into the folder (physical, there or about to be made), or null if they can.</summary>
    public string? WhyNot(ClaimsPrincipal user, string folder, OwnFile file)
        => !file.IsSettings ? null
            : file == OwnFile.Keywords ? keywordsForUsers.MayChange(user, folder) ? null : _texts.MayNotChangeKeywords
            : file == OwnFile.Configuration ? _tree.GetConfigAccess(user, folder) == ConfigAccess.ReadAndWrite ? null : _texts.MayNotChangeConfiguration
            : _tree.CanManageConfiguration(user) ? null : _texts.PermissionsAreForAdmins;

    /// <summary>
    /// Checks all of them in what was unzipped, and rewrites each as it is to be: in the current version, with entries for exactly the files
    /// that are there. Returns why any was left out.
    /// </summary>
    /// <param name="user">Who uploaded it (nobody, if that isn't known any more).</param>
    /// <param name="contents">What becomes the folder, not in place yet.</param>
    /// <param name="virtualFolder">Where it goes, if that name is free then.</param>
    /// <exception cref="UploadRefusedException">For a configuration or permissions that aren't valid: a directory must not be there without.</exception>
    public IReadOnlyList<string> Prepare(ClaimsPrincipal user, string contents, string virtualFolder, IReadOnlyCollection<OwnFile> chosen)
    {
        List<string> leftOut = [];
        foreach (IGrouping<string, FileInfo> directory in OwnFileIndex.Walk(contents, isLocationRoot: false).GroupBy(file => file.DirectoryName!))
            new DirectoryOfThem(this, user, contents, directory.Key, virtualFolder, chosen, leftOut)
                .Prepare(directory.ToDictionary(file => OwnFile.Of(file.Name)!));
        return leftOut;
    }

    /// <summary>One directory of what was unzipped, with its files.</summary>
    private sealed class DirectoryOfThem(IncomingOwnFiles all, ClaimsPrincipal user, string contents, string directory, string virtualFolder,
        IReadOnlyCollection<OwnFile> chosen, List<string> leftOut)
    {
        private readonly string[] _relative = [.. Path.GetRelativePath(contents, directory).Split(Path.DirectorySeparatorChar).Where(name => name != ".")];
        private readonly IReadOnlySet<string> _files = FolderConfigStore.FileNamesOf(directory);

        public void Prepare(Dictionary<OwnFile, FileInfo> files)
        {
            Dictionary<OwnFile, string> read = [];
            foreach ((OwnFile kind, FileInfo file) in files)
                if (TextOf(file, out string problem) is { } text)
                    read[kind] = text;
                else
                    Refuse(kind, problem);

            // (First: an old one may have others in it, which count instead of those in the files next to it)
            if (read.TryGetValue(OwnFile.Configuration, out string? configuration))
                Write(OwnFile.Configuration, ConfigurationOf(configuration, read));
            if (read.TryGetValue(OwnFile.Permissions, out string? permissions))
                Write(OwnFile.Permissions, PermissionsOf(permissions));
            if (read.TryGetValue(OwnFile.Keywords, out string? keywords))
                Write(OwnFile.Keywords, KeywordsOf(keywords));
            if (read.TryGetValue(OwnFile.ListDefinition, out string? definition))
                CheckDefinition(definition);
        }

        /// <summary>The path in what was unzipped, as messages have it.</summary>
        private string PathOf(OwnFile kind) => string.Join('/', [.. _relative, kind.Name]);

        private string? TextOf(FileInfo file, out string problem)
        {
            problem = file.Length > ConfigParser.MaxLength ? all._texts.TooLong(ByteSizes.Format(ConfigParser.MaxLength)) : all._texts.NotText;
            if (file.Length > ConfigParser.MaxLength)
                return null;
            try
            {
                using StreamReader reader = new(file.FullName, new UTF8Encoding(false, throwOnInvalidBytes: true));
                return reader.ReadToEnd();
            }
            catch (DecoderFallbackException)
            {
                return null;
            }
        }

        /// <summary>One that decides who may do what stops all of it. Any other closes nothing: it is only left out.</summary>
        private void Refuse(OwnFile kind, string errors)
        {
            if (kind == OwnFile.Configuration || kind == OwnFile.Permissions)
                throw new UploadRefusedException(StatusCodes.Status400BadRequest, all._texts.NotValid(PathOf(kind), errors));
            LeaveOut(kind, all._texts.LeftOutNotValid(PathOf(kind), errors));
        }

        private void LeaveOut(OwnFile kind, string why)
        {
            File.Delete(Path.Combine(directory, kind.Name));
            leftOut.Add(why);
        }

        private void Write(OwnFile kind, string? text)
        {
            if (text is not null)
                File.WriteAllText(Path.Combine(directory, kind.Name), text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        /// <summary>
        /// The text in the current version, or null if it was refused. One without a version is, as when it is saved: guessing it would apply
        /// migrations to what may be up to date already.
        /// </summary>
        private MigrationResult? Migrated(OwnFile kind, string text)
        {
            ConfigMigrator migrator = all._settings.MigratorOf(kind)!;
            MigrationResult migrated = migrator.Migrate(text);
            string? error = migrated.Error
                ?? (migrated.From == ConfigVersions.Zero ? all._configTexts.VersionRequired(ConfigParser.VersionKey, migrator.Current.ToString()) : null);
            if (error is null)
                return migrated;
            Refuse(kind, error);
            return null;
        }

        private string? ConfigurationOf(string text, Dictionary<OwnFile, string> read)
        {
            if (Migrated(OwnFile.Configuration, text) is not { } migrated)
                return null;
            foreach ((OwnFile kind, string moved) in migrated.SplitOff)
                if (chosen.Contains(kind))
                    read[kind] = moved;
                else
                    leftOut.Add(all._texts.LeftOutOfOldConfiguration(PathOf(OwnFile.Configuration), all._texts.NameOf(kind)));

            text = migrated.Text;
            ParseResult<FolderConfig> parsed = ConfigParser.ParseFolder(text, existingFiles: null, all._configTexts, allowsPlainPasswords: true,
                maxPathBytes: all._config.Limits.MaxPathBytes);
            if (!parsed.IsValid)
                Refuse(OwnFile.Configuration, parsed.ErrorText);
            List<string> wrongRedirects = [.. WrongRedirectsOf(parsed.Value!.Options, ConfigParser.OptionsKey),
                .. WrongRedirectsOf(parsed.Value!.ForcedOptions, ConfigParser.ForcedOptionsKey)];
            if (wrongRedirects.Count > 0)
                Refuse(OwnFile.Configuration, string.Join('\n', wrongRedirects));

            // (Neither archives a directory, nor has anything unzipped: that would begin work that nobody asked for)
            text = Edited(ConfigText.SetArchiveToInherit(text));
            foreach (string file in _files)
                text = Edited(ConfigText.RemoveFileProperties(text, file, ConfigParser.UnzipKeys));
            text = Edited(ConfigText.HashPasswords(text, password => PasswordHashing.Hash(password, all._config.Passwords.WorkFactor)));
            text = WithEntriesOfFiles(text, ConfigText.AddFile);
            return Whole(OwnFile.Configuration, text, ConfigParser.ParseFolder(text, _files, all._configTexts));
        }

        private string? PermissionsOf(string text)
        {
            if (Migrated(OwnFile.Permissions, text) is not { } migrated)
                return null;
            text = migrated.Text;
            if (PermsParser.ParseFolder(text, existingFiles: null, all._configTexts) is { IsValid: false } invalid)
                Refuse(OwnFile.Permissions, invalid.ErrorText);
            text = WithEntriesOfFiles(text, ConfigText.AddFilePerms);
            return Whole(OwnFile.Permissions, text, PermsParser.ParseFolder(text, _files, all._configTexts));
        }

        private string? KeywordsOf(string text)
        {
            if (Migrated(OwnFile.Keywords, text) is not { } migrated)
                return null;
            text = migrated.Text;
            if (KeywordsParser.Parse(text, all._configTexts, all._config.Limits.MaxPathBytes) is { IsValid: false } invalid)
            {
                Refuse(OwnFile.Keywords, invalid.ErrorText);
                return null;
            }
            // (The files needn't have entries)
            return ConfigText.WithoutFiles(text, name => !_files.Contains(name));
        }

        /// <summary>
        /// Where a definition takes its fields from has to be a list the user may open, as when it is saved: whoever may open this one is
        /// shown them. What leads to a directory that comes in with it is fine: its own definition is checked as well.
        /// </summary>
        private void CheckDefinition(string text)
        {
            // (One that isn't valid shows nothing, and closes nothing: the directory is an ordinary one)
            if (all._definitionReader.Read(text).Value?.FieldsFrom is not { } from || LeadsInside(from))
                return;
            string virtualDirectory = string.Join('/', [virtualFolder, .. _relative]);
            if (KeywordSources.PathOf(from, virtualDirectory) is { } path && all._paths.ToPhysicalPath(path) is { } source
                && Directory.Exists(source) && all._tree.CanOpen(user, source) && all._definitions.Get(source).Definition is not null)
                return;
            LeaveOut(OwnFile.ListDefinition, all._texts.LeftOutWithoutList(PathOf(OwnFile.ListDefinition), from));
        }

        /// <summary>
        /// Whether a path in a definition stays in what comes in, without ever leaving it. (By its own names, not by where the folder goes: it
        /// may get another name than expected, and another directory have that one.)
        /// </summary>
        private bool LeadsInside(string path)
        {
            if (path.StartsWith('/'))
                return false;
            int depth = _relative.Length;
            foreach (string name in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
                if (name == ".." && --depth < 0)
                    return false;
                else if (name is not ("." or ".."))
                    depth++;
            return true;
        }

        /// <summary>What is wrong with the redirects of the block (see <see cref="RedirectChecks.ProblemsOf"/>), as they are for where it goes.</summary>
        private IEnumerable<string> WrongRedirectsOf(OptionsBlock block, string where)
        {
            string virtualDirectory = string.Join('/', [virtualFolder, .. _relative]);
            foreach ((string shortName, Redirect? redirect) in block.Redirects)
            {
                if (redirect is null)
                    continue;
                string at = $"{where}.redirects.{shortName}";
                if (all._redirects.ProblemOfTarget(redirect.To, virtualDirectory, at) is { } wrongTarget)
                    yield return wrongTarget;
                // (The entries it could take the name of aren't in place yet)
                if (Path.Exists(Path.Combine(directory, shortName)))
                    yield return all._redirects.ShortNameNamesEntry(at);
            }
        }

        /// <summary>With an entry for every file that is there, and for no other.</summary>
        private string WithEntriesOfFiles(string text, Func<string, string, string?> add)
        {
            text = ConfigText.WithoutFiles(text, name => !_files.Contains(name));
            foreach (string file in _files.Order(StringComparer.OrdinalIgnoreCase))
                text = add(text, file) ?? text;
            return text;
        }

        /// <summary>What the edits above made must hold up: it would close the directory otherwise.</summary>
        private string Whole<T>(OwnFile kind, string text, ParseResult<T> parsed) where T : class
        {
            if (!parsed.IsValid)
                Refuse(kind, parsed.ErrorText);
            return text;
        }

        private static string Edited(string? text)
            => text ?? throw new InvalidOperationException("A configuration that was parsed can't be edited.");
    }
}
