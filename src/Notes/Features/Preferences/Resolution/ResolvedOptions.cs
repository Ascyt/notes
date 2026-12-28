using System.Text.Json.Nodes;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Preferences.Resolution;

/// <summary>The layers an option can be set in, in the order they come (docs/preferences/layers.md): the first that sets it decides.</summary>
public enum OptionSource
{
    Forced,
    Address,
    Local,
    User,
    Options,

    /// <summary>Nothing set it (or it was set to automatic, and nothing was inferred): the option's own default.</summary>
    Default
}

/// <summary>A lock of an entry (docs/preferences/locks.md). Each level includes the one before.</summary>
public enum EntryLock
{
    None,
    ReadOnly,
    Locked,
    Hidden
}

/// <summary>The value of one setting for an entry, and where it comes from.</summary>
/// <param name="Value">The value as JSON: what the deciding layer set, or the default where it is automatic.</param>
/// <param name="Source">The layer that decided it, or <see cref="OptionSource.Default"/> if none did.</param>
/// <param name="Automatic">
/// Whether the value is left to the app: nothing set it, or the deciding layer set it to null. What can be inferred (the Markdown title, a phone)
/// takes the place of <paramref name="Value"/> then, which is up to whoever applies it.
/// </param>
/// <param name="ConfigDirectory">
/// For a value of the configuration, the virtual path of the directory whose configuration sets it, or of the file whose entry does (for
/// admins only); null otherwise.
/// </param>
public sealed record ResolvedSetting(string Name, JsonNode? Value, OptionSource Source, bool Automatic, string? ConfigDirectory = null);

/// <summary>The options of an entry itself (<see cref="OptionResolver.ResolveEntryOnly"/>).</summary>
/// <param name="Title">The title that is set, or null where it is automatic (the Markdown title, else the name).</param>
public sealed record EntryOnlyOptions(string? Title, bool Pinned);

/// <summary>Whether an entry is pinned, and what decides it (<see cref="OptionResolver.PinOf"/>), for changing it.</summary>
/// <param name="IsPinned">For the user.</param>
/// <param name="IsForced">Whether the forced options decide it, which nobody can change but in the configuration.</param>
/// <param name="IsPinnedForEveryone">Whether the options of the configuration pin it, whatever the user set.</param>
/// <param name="IsPinnedByUser">What the user's own preferences set (automatic is not pinned), or null if they set nothing.</param>
public sealed record EntryPin(bool IsPinned, bool IsForced, bool IsPinnedForEveryone, bool? IsPinnedByUser);

/// <summary>A short name of a directory, and where it comes from.</summary>
public sealed record ResolvedRedirect(string ShortName, Redirect Redirect, OptionSource Source);

/// <summary>Every option of one entry, as the server decides them (all layers but the local preferences, see <see cref="OptionResolver"/>).</summary>
public sealed class ResolvedOptions(IReadOnlyDictionary<string, ResolvedSetting> settings)
{
    public IReadOnlyDictionary<string, ResolvedSetting> Settings { get; } = settings;

    public ResolvedSetting this[string setting] => Settings[setting];

    /// <summary>The lock of the entry.</summary>
    public EntryLock Lock => Text(OptionSettings.Lock) switch
    {
        "readonly" => EntryLock.ReadOnly,
        "locked" => EntryLock.Locked,
        "hidden" => EntryLock.Hidden,
        _ => EntryLock.None
    };

    /// <summary>The title that is set, or null where it is automatic (the Markdown title, else the name).</summary>
    public string? Title => Text(OptionSettings.Title);

    public bool Pinned => Settings[OptionSettings.Pinned].Value?.GetValue<bool>() == true;

    public string NewFileName => Text(OptionSettings.NewFileName) ?? OptionSettings.DefaultNewFileName;

    public string NewDirectoryName => Text(OptionSettings.NewDirectoryName) ?? OptionSettings.DefaultNewDirectoryName;

    public string OrderingBy => Text(OptionSettings.OrderingBy) ?? "name";

    public bool OrderingDescending => (Text(OptionSettings.OrderingDirection) ?? "desc") == "desc";

    /// <summary>How many entries a listing has under "Recently opened"; 0 for none.</summary>
    public int RecentlyOpened => Settings[OptionSettings.RecentlyOpened].Value?.GetValue<int>() ?? 0;

    public string OpenMarkdownIn =>Text(OptionSettings.OpenMarkdownIn) ?? "preview";

    private string? Text(string setting) => Settings[setting].Value?.GetValue<string>();
}
