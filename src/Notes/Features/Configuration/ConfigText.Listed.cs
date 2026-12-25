using Notes.Features.Permissions;

namespace Notes.Features.Configuration;

// Whether an entry is shown in the listing of its directory (listedAllow, listedDeny), as the text of its permissions says it.
public static partial class ConfigText
{
    /// <summary>
    /// What every new <c>perms</c> block says about being listed: shown to whoever is logged in. It is in each block (the folder's and every
    /// file's), so that hiding one entry from the listing doesn't hide what is in it or next to it.
    /// </summary>
    public const string DefaultListed = "\"" + PermsParser.ListedAllowKey + "\": [\"l\"]";

    /// <summary>
    /// The text with <see cref="DefaultListed"/> added to every <c>perms</c> block (the folder's and each file's) that has neither of the
    /// listed lists, laid out as the block's other properties are. Nothing else changes, comments included. Null if the text isn't valid JSON
    /// or its root isn't an object.
    /// </summary>
    public static string? AddDefaultListed(string text)
        => AddToPermsBlocks(text, lists => lists.ContainsKey(PermsParser.ListedAllowKey) || lists.ContainsKey(PermsParser.ListedDenyKey)
            ? [] : [DefaultListed]);
}
