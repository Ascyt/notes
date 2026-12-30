using System.Security.Claims;
using System.Text.Json;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Components.DocumentedProperties;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.History;

namespace Notes.Features.Keywords.Editing;

/// <summary>What came of saving parts of the keywords of an entry.</summary>
/// <param name="Problems">What is wrong, by the part it is in. Nothing was saved then.</param>
/// <param name="Conflict">Why nothing could be saved, if it isn't about one of the parts.</param>
public sealed record KeywordsSaving(IReadOnlyDictionary<string, string> Problems, string? Conflict = null)
{
    public static KeywordsSaving Done { get; } = new(new Dictionary<string, string>());
    public static KeywordsSaving Impossible(string why) => new(new Dictionary<string, string>(), why);
}

/// <summary>
/// The keywords of an entry as its dialog has them (docs/administration/keywords.md, The keywords button): part by part, each as it is written
/// in the <c>.keywords.json</c>. Who may see or change them is asked before.
/// </summary>
public sealed class KeywordsEditing(FolderConfigStore store, KeywordIndex index, KeywordsPartChecks checks, KeywordSources sources,
    EntryLocations locations, HistoryService history, AccessTree tree, ConfigTexts configTexts, KeywordsDialogTexts texts)
{
    private static readonly string[] PartsOfFile = [KeywordsParser.KeywordsKey];
    private static readonly string[] PartsOfDirectory = [KeywordsParser.KeywordsKey, KeywordsParser.DefaultKey, KeywordsParser.IncludeFromKey];

    /// <summary>The parts that can be changed, in the order they are shown.</summary>
    public static IReadOnlyList<string> PartsOf(bool isFile) => isFile ? PartsOfFile : PartsOfDirectory;

    /// <summary>Whether the dialog of the entry (physical) has anything to show.</summary>
    public bool HasSome(string physicalPath)
    {
        (string directory, string? file) = Split(physicalPath);
        return store.Get(directory).HasKeywords(file);
    }

    public _KeywordsModal ViewFor(ClaimsPrincipal user, string physicalPath)
    {
        (string directory, string? file) = Split(physicalPath);
        string? saved = store.ReadKeywordsText(directory);
        bool canBeEdited = saved is null || ConfigText.HasKeywordsParts(saved, KeywordsVersions.Current);
        KeywordDefault applies = index.DefaultFor(locations.ToVirtualPath(physicalPath));
        List<KeywordsPart> parts = [.. PartsOf(file is not null).Select(key => PartOf(key, saved is null || !canBeEdited ? ""
            : ConfigText.GetKeywordsPart(saved, file, key)))];
        if (file is not null)
            parts.Add(new KeywordsPart(KeywordsParser.DefaultKey, AppliedDefaultText.Of(applies), Schema: null, Problem: null, Skeleton: null));
        return new _KeywordsModal
        {
            Address = VirtualPaths.ToAddress(locations.ToVirtualPath(physicalPath)),
            IsFile = file is not null,
            IsReadOnly = !canBeEdited || tree.GetKeywordsAccess(user, physicalPath) != KeywordsAccess.ReadAndWrite,
            Warning = WarningOf(user, directory, canBeEdited),
            Parts = parts,
            NamePrefix = applies.NamePrefix,
            NeedsBrackets = applies.Style.RequireExplicitTag ?? false
        };
    }

    private KeywordsPart PartOf(string key, string text)
    {
        ParseResult<DirectoryKeywords> read = checks.Read(key, text);
        Dictionary<string, object> schema = key switch
        {
            KeywordsParser.KeywordsKey => KeywordsSchema.Keywords(configTexts),
            KeywordsParser.DefaultKey => KeywordsSchema.Default(configTexts),
            _ => KeywordsSchema.IncludeFrom(configTexts)
        };
        string json = JsonSerializer.Serialize(schema);
        return new KeywordsPart(key, text, json, read.IsValid ? null : string.Join('\n', read.Errors), JsonSkeleton.Of(DocumentedProperty.Of(json)));
    }

    /// <summary>
    /// What is to be said of the directory's file if it isn't valid, or null. What exactly is wrong is for admins, as it may name files: what is
    /// wrong in a part that is shown is said there to everyone.
    /// </summary>
    public string? WarningOf(ClaimsPrincipal user, string physicalPath)
    {
        (string directory, _) = Split(physicalPath);
        return WarningOf(user, directory, canBeEdited: true);
    }

    /// <summary>The same for a directory.</summary>
    /// <param name="canBeEdited">Whether its file is one whose parts can be read and changed (<see cref="ConfigText.HasKeywordsParts"/>).</param>
    public string? WarningOf(ClaimsPrincipal user, string directory, bool canBeEdited)
    {
        IReadOnlyList<string> errors = store.Get(directory).KeywordsErrors;
        if (errors.Count == 0 && canBeEdited)
            return null;
        string warning = canBeEdited ? texts.SavedIsInvalid : texts.CantBeEdited;
        return tree.CanManageConfiguration(user) && errors.Count > 0 ? warning + "\n" + string.Join('\n', errors) : warning;
    }

    /// <summary>
    /// Saves the parts that were sent, if each is right, and leaves everything else in the file as it is. For whoever holds the lock of the
    /// entry (<see cref="SettingsSaving.SaveAsync"/>).
    /// </summary>
    /// <param name="sent">The texts by their parts, which are some of <see cref="PartsOf"/>.</param>
    public KeywordsSaving Save(ClaimsPrincipal user, string physicalPath, IReadOnlyDictionary<string, string> sent)
    {
        (string directory, string? file) = Split(physicalPath);
        string? saved = store.ReadKeywordsText(directory);
        if (saved is not null && !ConfigText.HasKeywordsParts(saved, KeywordsVersions.Current))
            return KeywordsSaving.Impossible(texts.CantBeEdited);

        string text = saved ?? ConfigText.DefaultKeywords(KeywordsVersions.Current);
        string before = text;
        Dictionary<string, string> problems = [];
        foreach ((string key, string written) in sent)
        {
            // (The editor's lines end the way the browser's platform does)
            string value = written.ReplaceLineEndings("\n").Trim();
            ParseResult<DirectoryKeywords> read = checks.Read(key, value);
            IReadOnlyList<string> wrong = !read.IsValid ? read.Errors
                : key != KeywordsParser.IncludeFromKey ? []
                : sources.ProblemsOf(user, locations.ToVirtualPath(directory), read.Value!, checks.Read(key, ConfigText.GetKeywordsPart(before, file, key)).Value);
            if (wrong.Count > 0)
                problems[key] = string.Join('\n', wrong);
            else if (ConfigText.SetKeywordsPart(text, file, key, value) is { } changed)
                text = changed;
            else
                return KeywordsSaving.Impossible(texts.CantBeEdited);
        }
        if (problems.Count > 0)
            return new KeywordsSaving(problems);
        if (text == before)
            return KeywordsSaving.Done;

        // Parts that are right alone may be too much together, which would turn off all that was right before. (What is wrong may be about files)
        if (store.Get(directory).KeywordsErrors.Count == 0 && KeywordsParser.Parse(text, configTexts) is { IsValid: false } whole)
            return KeywordsSaving.Impossible(tree.CanManageConfiguration(user) ? whole.ErrorText : texts.NotTogether);

        string path = store.KeywordsPathOf(directory);
        history.BeforeChange(user, [path], text);
        store.WriteKeywordsText(directory, text);
        history.AfterChange(user, [path], HistoryChangeKind.Save);
        return KeywordsSaving.Done;
    }

    /// <summary>The directory whose <c>.keywords.json</c> the entry is in, and the name of a file in it.</summary>
    private static (string Directory, string? File) Split(string physicalPath)
        => Directory.Exists(physicalPath) ? (physicalPath, null) : (Path.GetDirectoryName(physicalPath)!, Path.GetFileName(physicalPath));
}
