namespace Notes.Features.Preferences.Options;

/// <summary>
/// The texts of options: what is wrong with a block of them (<see cref="OptionsParser"/>), and what each one means (the comments of the
/// preferences page and the schema of the editors). Also what is wrong with JSON in general, which every file that holds options shares:
/// <see cref="Configuration.ConfigTexts"/> derives from this class, so a site that replaces it words the options of a configuration too. A site
/// with texts of its own derives from this class and registers it in place of this one. An error starts with where it is
/// (<c>options.lock</c>), which is passed in as it is, as are the names of the options.
/// </summary>
public class OptionTexts
{
    /// <summary>The texts of the app itself, for what has none of the site's at hand.</summary>
    public static OptionTexts Default { get; } = new();

    // What is wrong with JSON

    public virtual string NotABoolean(string where) => $"{where}: must be true or false.";
    public virtual string NotAnArray(string where) => $"{where}: must be an array.";
    /// <summary>Where is "" for the whole text.</summary>
    public virtual string NotAnObject(string where) => where == "" ? "The text must be an object." : $"{where}: must be an object.";
    public virtual string NotAString(string where) => $"{where}: must be a string.";
    public virtual string Empty => "The text is empty.";
    public virtual string TooLong => "The text is too long.";
    public virtual string NotJson(int line, long column, string why) => $"Not valid JSON (line {line}, column {column}): {why}";
    public virtual string NotJsonAnywhere(string why) => $"Not valid JSON: {why}";

    public virtual string UnknownProperty(string where, IEnumerable<string> allowed)
        => $"{where}: unknown property. Allowed here: {string.Join(", ", allowed)}.";

    public virtual string Repeated(string where) => $"{where}: is there more than once.";
    public virtual string Required(string where) => $"{where}: is required.";

    // What is wrong with an option

    public virtual string NotOneOf(string where, IEnumerable<string> values)
        => $"{where}: must be one of {string.Join(", ", values.Select(value => $"\"{value}\""))}, or null.";

    /// <summary>For a setting that may also be a field of the items of a list.</summary>
    public virtual string NotOneOfOrField(string where, IEnumerable<string> values)
        => $"{where}: must be one of {string.Join(", ", values.Select(value => $"\"{value}\""))}, \"field:\" and the name of a field, or null.";

    public virtual string NotABooleanOrNull(string where) => $"{where}: must be true, false or null.";

    public virtual string NotANumberInSteps(string where, int min, int max, int step)
        => step == 1 ? $"{where}: must be a whole number from {min} to {max}, or null."
            : $"{where}: must be a number from {min} to {max} in steps of {step}, or null.";

    public virtual string NotATitle(string where, int maxLength)
        => $"{where}: must be a text of at most {maxLength} characters, not only spaces, without control or invisible characters; or null.";

    public virtual string NotANameFormat(string where)
        => $"{where}: must be the name of a new entry, with {{yyyy}} {{yy}} {{MM}} {{dd}} {{HH}} {{mm}} {{ss}} for the time it is made ({{{{ and }}}} "
           + "for a brace); or null.";

    /// <summary>An option that the place can't have: one that isn't set locally, in the address, or a file's <c>redirects</c>.</summary>
    public virtual string NotHere(string where) => $"{where}: can't be set here.";

    public virtual string NotARedirectShortName(string where) => $"{where}: is not a name an entry can have, so it can't be a short name.";
    public virtual string RedirectShortNameTwice(string where) => $"{where}: is a short name of this block already (case is ignored).";
    public virtual string TooManyRedirects(string where, int max) => $"{where}: has more than {max} redirects.";

    public virtual string NotARedirect(string where)
        => $"{where}: must be the target, {{ \"to\": target, \"title\": text, \"listed\": true or false, \"pinned\": true or false }}, or null.";

    public virtual string NotARedirectTarget(string where, int maxLength)
        => $"{where}: must be a path from the root (\"/a/b\") or from this directory (\"b\", \"../c\"), also with a query (\"/a/b?edit\"), or an http, https or mailto address "
           + $"of at most {maxLength} characters without spaces.";

    public virtual string TargetPathTooLong(string where) => $"{where}: the path is too long.";

    // What is wrong with a redirect where it is saved (Features/Redirects/RedirectChecks.cs)

    public virtual string ShortNameNamesEntry(string where)
        => $"{where}: is the name of an entry in this directory, which its address would no longer lead to.";
    public virtual string TargetAboveRoot(string where) => $"{where}: the path goes above the root.";
    public virtual string TargetIsAppAddress(string where) => $"{where}: leads to a page of the app itself, not to an entry.";

    // What is wrong with an option in the address

    public virtual string NotAnOptionInAddress(string parameter) => $"{parameter}: can't be set in the address.";

    public virtual string ForcedInAddress(string parameter)
        => $"{parameter}: this option is set for everyone in the configuration, so it can't be set otherwise in the address.";

    // Why a control of the page can't set its option (the theme button, the editor's switch, …), as its tooltip says

    public virtual string SetByConfiguration => "Set for everyone in the configuration.";
    public virtual string SetByAddress => "Set in the address of this page.";

    /// <summary>Why no preference can be saved where it would have no effect. Also the server's answer.</summary>
    public virtual string PreferencesDisabled => "Preferences are disabled. They can be enabled on the account page.";

    // What each option means (the comment above it, and the values next to it)

    /// <summary>What the option (<c>lock</c>, <c>ordering.by</c>, …, also <c>inherit</c>, <c>ordering</c> and <c>redirects</c>) does.</summary>
    public virtual string Description(string option) => option switch
    {
        "inherit" => "Whether the options of the directories above count for this entry.",
        "title" => "Shown in place of the name: in the listing, the runner and the title of the tab. This entry only.",
        "pinned" => "Listed under \"Pinned\", at the top of the listing of its directory. This entry only.",
        "lock" => "Freezes, closes or hides the entry and everything in it, admins included. Its configuration stays editable.",
        "newFileName" => "Name of a new file created in the directory.",
        "newDirectoryName" => "Name of a new directory created in the directory.",
        "ordering" => "Order of the listing. Directories, files and media are always listed apart, in that order.",
        "ordering.by" => "What the listing is ordered by.",
        "ordering.direction" => "Ascending or descending.",
        "recentlyOpened" => "How many entries are listed under \"Recently opened\", at the bottom of the listing.",
        "downloadArchive" => "What the download dialog starts with.",
        "downloadArchive.filetype" => "The format of the archive.",
        "downloadArchive.compressionLevel" => "How much it is compressed.",
        "autoSave" => "Saves a file while it is typed in.",
        "openMarkdownIn" => "What a Markdown file opens in from the listing.",
        "showInCard" => "Shows what is in the entry in a card, when its name is pointed at.",
        "editor" => "The editor of text files.",
        "zoom" => "Size of the text in the editors, in percent.",
        "theme" => "Light, dark, or midnight (dark on black).",
        "redirects" => "Short names in this directory that lead elsewhere. What is in the directory only.",
        _ => ""
    };

    /// <summary>Before what an option does, where nothing applies it yet.</summary>
    public virtual string NotImplementedYet => "(Not implemented yet)";

    // What the properties of a redirect mean (in the schema of the editors)

    public virtual string RedirectTo
        => "Where it leads: a path from the root (/pictures) or from this directory (./pictures, ../other), or the address of another site (https://...).";
    public virtual string RedirectTitle => "Shown in the listing in place of the short name, if it is listed. null: the short name.";
    public virtual string RedirectListed => "Whether the listing of the directory shows it, under \"Redirects\".";
    public virtual string RedirectPinned => "Whether it is shown under \"Pinned\", at the top of the listing, if it is listed.";

    /// <summary>The values the option takes, as written next to it.</summary>
    public virtual string Values(string option) => option switch
    {
        "inherit" => "true | false",
        "title" => "text | null: the Markdown title, else the name",
        "pinned" => "true | false",
        "lock" => "null: not locked | \"readonly\" | \"locked\" | \"hidden\"",
        "newFileName" or "newDirectoryName" => "text, with {yyyy} {yy} {MM} {dd} {HH} {mm} {ss}",
        "ordering.by" => "\"name\" | \"title\" | \"modified\" | \"created\" | \"size\" | \"type\" | \"field:name\": a field of the items of a list",
        "ordering.direction" => "\"asc\" | \"desc\"",
        "recentlyOpened" => "0 to 50, 0: none",
        "downloadArchive.filetype" => "\"7z\" | \"zip\"",
        "downloadArchive.compressionLevel" => "0: none (zip) or least (7z) | 1 | 2 | 3: most",
        "autoSave" => "true | false",
        "openMarkdownIn" => "\"preview\" | \"editor\"",
        "showInCard" => "true | false",
        "editor" => "null: simple on phones, else code | \"code\" | \"simple\"",
        "zoom" => "50 to 200, in steps of 10",
        "theme" => "null: as the system | \"light\" | \"dark\" | \"midnight\"",
        "redirects" => "{ \"shortName\": \"target\" } | { \"shortName\": { \"to\": \"target\", \"title\": \"text\", \"listed\": true, \"pinned\": true } }",
        _ => ""
    };
}
