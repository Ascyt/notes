using System.Text.Json;
using Notes.Features.Configuration;

namespace Notes.Features.Permissions;

/// <summary>
/// Reads and validates the text of a <c>.perms.json</c>, the permissions of a folder (docs/administration/permissions.md), as strictly as
/// <see cref="ConfigParser"/> reads a configuration: a principal that is spelled wrong is an error too, and so is one that is in two of the lists
/// that exclude each other. A problem is never guessed away, as that could grant what nobody meant to.
/// </summary>
public static class PermsParser
{
    public const string PermsKey = "perms";
    public const string InheritKey = "inherit";

    /// <summary>The list that every new <c>perms</c> block has, with <c>l</c> in it (see <see cref="PermsBlock.DecideListed"/>).</summary>
    public const string ListedAllowKey = "listedAllow";
    public const string ListedDenyKey = "listedDeny";

    private static readonly string[] RwKeys = ["rwAllow", "rwReadOnly", "rwDeny"];
    private static readonly string[] CdKeys = ["cdAllow", "cdCreateOnly", "cdDeny"];
    private static readonly string[] HistoryKeys = ["historyAllow", "historyExistingOnly", "historyDeny"];
    private static readonly string[] ListedKeys = [ListedAllowKey, ListedDenyKey];
    /// <summary>In the same order as <see cref="KeywordsKeys"/>.</summary>
    internal static readonly string[] ConfigKeys = ["configAllow", "configReadonly", "configDeny"];
    internal static readonly string[] KeywordsKeys = ["keywordsAllow", "keywordsReadonly", "keywordsDeny"];

    /// <summary>The lists there are, in the order they are written in.</summary>
    public static readonly string[] ListKeys = [.. RwKeys, .. CdKeys, .. HistoryKeys, .. ListedKeys, .. ConfigKeys, .. KeywordsKeys];

    /// <summary>
    /// The lists that give the right to change something (write, create, delete, edit the configuration or the keywords), which "everyone" (including those not
    /// logged in) can't be in.
    /// </summary>
    public static readonly string[] NoAnonymousKeys = ["rwAllow", "cdAllow", "cdCreateOnly", "configAllow", "keywordsAllow"];

    /// <summary>
    /// Reads the permissions of a folder: <c>{ "version": "...", "perms": {...}, "files": [ { "name": "...", "perms": {...} } ] }</c>.
    /// </summary>
    /// <param name="existingFiles">See <see cref="ConfigParser.ParseFolder"/>.</param>
    /// <param name="texts">How the errors are worded: the site's, where they are shown; the app's own without.</param>
    public static ParseResult<FolderPerms> ParseFolder(string text, IReadOnlySet<string>? existingFiles, ConfigTexts? texts = null)
    {
        ConfigProblems errors = new(texts);
        using JsonDocument? document = errors.Open(text);
        if (document is null || errors.ReadObject(document.RootElement, "", [ConfigParser.VersionKey, PermsKey, ConfigParser.FilesKey],
                required: [PermsKey, ConfigParser.FilesKey]) is not { } root)
            return ParseResult<FolderPerms>.Failed(errors);

        errors.CheckVersion(root);
        PermsBlock? perms = ParsePerms(root[PermsKey], PermsKey, errors);
        Dictionary<string, PermsBlock> files = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string path, string? name, Dictionary<string, JsonElement> entry) in errors.ReadFiles(root[ConfigParser.FilesKey],
                     [ConfigParser.NameKey, PermsKey], required: [ConfigParser.NameKey, PermsKey], existingFiles))
            if (ParsePerms(entry[PermsKey], path + "." + PermsKey, errors) is { } filePerms && name is not null)
                files[name] = filePerms;

        return errors.Count > 0 || perms is null
            ? ParseResult<FolderPerms>.Failed(errors)
            : ParseResult<FolderPerms>.Ok(new FolderPerms(perms, files));
    }

    /// <summary>
    /// Reads what the editor shows for a single file: <c>{ "perms": {...} }</c>, the entry of the file without its name (which is the file's own).
    /// </summary>
    /// <param name="texts">How the errors are worded (see <see cref="ParseFolder"/>).</param>
    public static ParseResult<PermsBlock> ParseFileBody(string text, ConfigTexts? texts = null)
    {
        ConfigProblems errors = new(texts);
        using JsonDocument? document = errors.Open(text);
        PermsBlock? perms = document is not null && errors.ReadObject(document.RootElement, "", [PermsKey], required: [PermsKey]) is { } root
            ? ParsePerms(root[PermsKey], PermsKey, errors)
            : null;
        return errors.Count > 0 || perms is null
            ? ParseResult<PermsBlock>.Failed(errors)
            : ParseResult<PermsBlock>.Ok(perms);
    }

    /// <summary>Reads a <c>perms</c> block. Everything but <c>inherit</c> is optional, and a list that is missing is an empty one.</summary>
    private static PermsBlock? ParsePerms(JsonElement element, string path, ConfigProblems errors)
    {
        Dictionary<string, JsonElement>? properties = errors.ReadObject(element, path, [InheritKey, .. ListKeys], required: [InheritKey]);
        if (properties is null)
            return null;

        bool valid = true;
        bool inherit = false;
        if (properties[InheritKey].ValueKind is JsonValueKind.True or JsonValueKind.False)
            inherit = properties[InheritKey].GetBoolean();
        else
        {
            errors.Add(errors.Texts.NotABoolean($"{path}.{InheritKey}"));
            valid = false;
        }

        // A principal can be in one list of each kind, not in several: what is allowed and denied can't both be meant.
        // (It may be in an rw, a cd, a history, a listed, a config and a keywords list: they are about different things.)
        Dictionary<string, HashSet<string>> lists = [];
        foreach (string key in ListKeys)
        {
            HashSet<string>? list = ParseList(properties.GetValueOrDefault(key), $"{path}.{key}", errors);
            valid &= list is not null;
            lists[key] = list ?? [];
        }

        foreach (string[] exclusive in new[] { RwKeys, CdKeys, HistoryKeys, ListedKeys, ConfigKeys, KeywordsKeys })
            valid &= CheckExclusive(lists, exclusive, path, errors);

        // Someone who is not logged in must never be able to change anything: they may be allowed to see, or denied, and that is all
        foreach (string key in NoAnonymousKeys.Where(key => lists[key].Contains(Principal.Everyone)))
        {
            errors.Add(errors.Texts.EveryoneMayNotChange($"{path}.{key}"));
            valid = false;
        }

        return valid
            ? new PermsBlock(inherit, lists["rwAllow"], lists["rwReadOnly"], lists["rwDeny"], lists["cdAllow"], lists["cdCreateOnly"],
                lists["cdDeny"], lists["historyAllow"], lists["historyExistingOnly"], lists["historyDeny"],
                lists[ListedAllowKey], lists[ListedDenyKey], lists["configAllow"], lists["configReadonly"], lists["configDeny"],
                lists["keywordsAllow"], lists["keywordsReadonly"], lists["keywordsDeny"])
            : null;
    }

    private static HashSet<string>? ParseList(JsonElement element, string path, ConfigProblems errors)
    {
        HashSet<string> list = new(StringComparer.Ordinal);
        if (element.ValueKind == JsonValueKind.Undefined)
            return list;

        if (element.ValueKind != JsonValueKind.Array)
        {
            errors.Add(errors.Texts.NotPrincipals(path));
            return null;
        }

        bool valid = true;
        int index = 0;
        foreach (JsonElement item in element.EnumerateArray())
        {
            string itemPath = $"{path}[{index++}]";
            if (item.ValueKind != JsonValueKind.String)
            {
                errors.Add(errors.Texts.NotAString(itemPath));
                valid = false;
            }
            else if (Principal.Normalize(item.GetString()!, out string? error, errors.Texts) is not { } principal)
            {
                errors.Add($"{itemPath}: {error}");
                valid = false;
            }
            else if (!list.Add(principal))
            {
                errors.Add(errors.Texts.PrincipalTwice(itemPath, item.GetString()!));
                valid = false;
            }
        }

        return valid ? list : null;
    }

    private static bool CheckExclusive(Dictionary<string, HashSet<string>> lists, string[] keys, string path, ConfigProblems errors)
    {
        bool valid = true;
        for (int i = 0; i < keys.Length; i++)
        {
            for (int j = i + 1; j < keys.Length; j++)
            {
                foreach (string principal in lists[keys[i]].Intersect(lists[keys[j]], StringComparer.Ordinal))
                {
                    errors.Add(errors.Texts.InExclusiveLists(path, principal, keys[i], keys[j]));
                    valid = false;
                }
            }
        }

        return valid;
    }
}
