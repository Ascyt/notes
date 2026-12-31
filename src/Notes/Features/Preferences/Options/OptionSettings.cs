using System.Text.Json;
using System.Text.Json.Nodes;
using Notes.Features.Markdown.Fields;

namespace Notes.Features.Preferences.Options;

// What each option means is specified in docs/preferences/options.md. Keep the two in step.

/// <summary>What an option set on an entry applies to (docs/preferences/layers.md, What an entry passes on).</summary>
public enum OptionKind
{
    /// <summary>The entry, and everything in it that doesn't set it otherwise.</summary>
    PassedOn,

    /// <summary>Only the entry it is set on: the walk along the path doesn't look for it above the entry's own block.</summary>
    EntryOnly,

    /// <summary>What is in the directory it is set on; a file's block can't have it.</summary>
    ContentsOnly
}

/// <summary>What the values of a setting are, which says how they are checked.</summary>
public enum OptionValueType
{
    Boolean,

    /// <summary>One of <see cref="OptionSetting.Choices"/>.</summary>
    Choice,

    /// <summary>A whole number from <see cref="OptionSetting.Min"/> to <see cref="OptionSetting.Max"/>, in steps of <see cref="OptionSetting.Step"/>.</summary>
    Number,

    /// <summary>A text shown in place of a name (<see cref="OptionValues.CheckTitle"/>).</summary>
    Title,

    /// <summary>The name of a new entry with the time put in (<see cref="NewNameFormat"/>).</summary>
    NameFormat
}

/// <summary>
/// One setting of the options: an option with a single value (<c>lock</c>), or one property of an option that is an object
/// (<c>ordering.by</c>), which is decided on its own. Its name is the one the address uses too. Every setting may be null (automatic).
/// </summary>
/// <param name="Default">The value where nothing sets it, and where it is set to null and nothing can be inferred; null if that is "nothing".</param>
/// <param name="InAddress">Whether a URL parameter may set it (docs/preferences/layers.md, URL parameters).</param>
/// <param name="Locally">Whether local preferences may set it: only what the page applies itself.</param>
public sealed record OptionSetting(string Name, OptionKind Kind, OptionValueType Type, JsonNode? Default, bool InAddress = false,
    bool Locally = false)
{
    public IReadOnlyList<string> Choices { get; init; } = [];

    /// <summary>Whether a field of the items of a list is a choice too: <c>field:</c> and its name (<see cref="FieldPrefix"/>).</summary>
    public bool TakesFields { get; init; }

    /// <summary>What a choice starts with that is a field: <c>field:born</c>.</summary>
    public const string FieldPrefix = "field:";

    public int Min { get; init; }
    public int Max { get; init; }
    public int Step { get; init; } = 1;

    /// <summary>
    /// Whether anything applies it yet. The preferences page says of the others that they aren't implemented yet; keep it in step with
    /// docs/development/not-implemented.md.
    /// </summary>
    public bool IsImplemented { get; init; }

    /// <summary>
    /// Whether the preferences that set it still count while the user has disabled their preferences (docs/preferences/editing.md, Disabling
    /// preferences).
    /// </summary>
    public bool CountsWhileDisabled { get; init; }

    /// <summary>Whether the text is one of the choices.</summary>
    public bool IsChoice(string text)
        => Choices.Contains(text) || (TakesFields && text.StartsWith(FieldPrefix, StringComparison.Ordinal) && WrittenFields.IsName(text[FieldPrefix.Length..]));

    /// <summary>The option it is a property of (<c>ordering</c> for <c>ordering.by</c>), or null if it is an option of its own.</summary>
    public string? Parent => Name.Contains('.') ? Name[..Name.IndexOf('.')] : null;

    /// <summary>Its type as the scripts are told it (<c>boolean</c>, <c>choice</c>, <c>number</c>, …).</summary>
    public string TypeName => JsonNamingPolicy.CamelCase.ConvertName(Type.ToString());

    /// <summary>Its name inside its option (<c>by</c> for <c>ordering.by</c>).</summary>
    public string Property => Name.Contains('.') ? Name[(Name.IndexOf('.') + 1)..] : Name;
}

/// <summary>Every setting there is, and the names of the options.</summary>
public static class OptionSettings
{
    public const string InheritKey = "inherit";
    public const string Title = "title";
    public const string Pinned = "pinned";
    public const string Lock = "lock";
    public const string NewFileName = "newFileName";
    public const string NewDirectoryName = "newDirectoryName";
    public const string Ordering = "ordering";
    public const string OrderingBy = "ordering.by";
    public const string OrderingDirection = "ordering.direction";
    public const string RecentlyOpened = "recentlyOpened";
    public const string DownloadArchive = "downloadArchive";
    public const string DownloadArchiveFiletype = "downloadArchive.filetype";
    public const string DownloadArchiveCompressionLevel = "downloadArchive.compressionLevel";
    public const string AutoSave = "autoSave";
    public const string OpenMarkdownIn = "openMarkdownIn";
    public const string ShowInCard = "showInCard";
    public const string Editor = "editor";
    public const string Zoom = "zoom";
    public const string Theme = "theme";

    /// <summary>The short names of the directory, which are decided one by one (<see cref="Redirect"/>), not as a setting.</summary>
    public const string Redirects = "redirects";

    /// <summary>Whether anything applies the redirects yet (see <see cref="OptionSetting.IsImplemented"/>).</summary>
    public const bool RedirectsImplemented = true;

    public const string DefaultNewFileName = "{yyyy}-{MM}-{dd}_{HH}-{mm}.md";
    public const string DefaultNewDirectoryName = "{yyyy}-{MM}-{dd}_{HH}-{mm}";

    /// <summary>The most entries a listing has under "Recently opened".</summary>
    public const int MaxRecentlyOpened = 50;

    /// <summary>All settings, in the order the preferences page shows them.</summary>
    public static IReadOnlyList<OptionSetting> All { get; } =
    [
        new(Title, OptionKind.EntryOnly, OptionValueType.Title, null) { IsImplemented = true },
        new(Pinned, OptionKind.EntryOnly, OptionValueType.Boolean, false) { IsImplemented = true },
        new(Lock, OptionKind.PassedOn, OptionValueType.Choice, null, InAddress: true) { Choices = ["readonly", "locked", "hidden"] },
        new(NewFileName, OptionKind.PassedOn, OptionValueType.NameFormat, DefaultNewFileName) { IsImplemented = true },
        new(NewDirectoryName, OptionKind.PassedOn, OptionValueType.NameFormat, DefaultNewDirectoryName) { IsImplemented = true },
        new(OrderingBy, OptionKind.PassedOn, OptionValueType.Choice, "name", InAddress: true)
            { Choices = ["name", "title", "modified", "created", "size", "type"], TakesFields = true, IsImplemented = true },
        new(OrderingDirection, OptionKind.PassedOn, OptionValueType.Choice, "desc", InAddress: true)
            { Choices = ["asc", "desc"], IsImplemented = true },
        new(RecentlyOpened, OptionKind.PassedOn, OptionValueType.Number, 5, InAddress: true)
            { Min = 0, Max = MaxRecentlyOpened, IsImplemented = true },
        new(DownloadArchiveFiletype, OptionKind.PassedOn, OptionValueType.Choice, "7z", InAddress: true, Locally: true)
            { Choices = ["7z", "zip"], IsImplemented = true },
        new(DownloadArchiveCompressionLevel, OptionKind.PassedOn, OptionValueType.Number, 2, InAddress: true, Locally: true)
            { Min = 0, Max = 3, IsImplemented = true },
        new(AutoSave, OptionKind.PassedOn, OptionValueType.Boolean, true, InAddress: true, Locally: true) { IsImplemented = true },
        new(OpenMarkdownIn, OptionKind.PassedOn, OptionValueType.Choice, "preview", InAddress: true)
            { Choices = ["preview", "editor"], IsImplemented = true },
        new(ShowInCard, OptionKind.PassedOn, OptionValueType.Boolean, true, InAddress: true) { IsImplemented = true },
        new(Editor, OptionKind.PassedOn, OptionValueType.Choice, null, InAddress: true, Locally: true)
            { Choices = ["code", "simple"], IsImplemented = true },
        new(Zoom, OptionKind.PassedOn, OptionValueType.Number, 100, InAddress: true, Locally: true)
            { Min = 50, Max = 200, Step = 10, IsImplemented = true },
        new(Theme, OptionKind.PassedOn, OptionValueType.Choice, null, InAddress: true, Locally: true)
            { Choices = ["light", "dark", "midnight"], IsImplemented = true, CountsWhileDisabled = true }
    ];

    private static readonly Dictionary<string, OptionSetting> ByName = All.ToDictionary(setting => setting.Name, StringComparer.Ordinal);

    private static readonly Dictionary<string, OptionSetting> ByNameIgnoringCase
        = All.ToDictionary(setting => setting.Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>The setting of the name as a block writes it (case counts there, as in all of the JSON), or null.</summary>
    public static OptionSetting? Find(string name) => ByName.GetValueOrDefault(name);

    /// <summary>The setting of the name as the address writes it (case is ignored: <c>?autosave=</c> is <c>autoSave</c>), or null.</summary>
    public static OptionSetting? FindIgnoringCase(string name) => ByNameIgnoringCase.GetValueOrDefault(name);

    /// <summary>The names a block may have at its top level, in order: <c>inherit</c>, the options (objects by their own name), and redirects.</summary>
    public static IReadOnlyList<string> TopLevelNames { get; } =
        [InheritKey, .. All.Select(setting => setting.Parent ?? setting.Name).Distinct(), Redirects];

    /// <summary>The settings of an option that is an object (<c>ordering</c>), in order; empty for any other name.</summary>
    public static IReadOnlyList<OptionSetting> PropertiesOf(string option) => [.. All.Where(setting => setting.Parent == option)];
}
