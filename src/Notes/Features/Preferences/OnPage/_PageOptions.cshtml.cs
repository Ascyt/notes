using System.Text.Json.Nodes;

namespace Notes.Features.Preferences.OnPage;

/// <summary>An option that the page applies itself, as the server decided it, with what the page needs to check the local preference.</summary>
/// <param name="Name">Its name, dotted for a property of an option that is an object (<c>downloadArchive.filetype</c>).</param>
/// <param name="Value">The value the server decided (the default where it is automatic).</param>
/// <param name="Automatic">Whether it is left to the app: what the page can infer (a phone, the system's theme) takes the value's place.</param>
/// <param name="DisabledReason">
/// Why the page can't set it otherwise (a forced option or the address sets it), for the controls that would; null where the local preference
/// preferences come first.
/// </param>
/// <param name="LocalCounts">
/// Whether a local preference for it counts: not while the user has disabled their preferences, except for the theme. What is chosen on the
/// page then holds for that page only.
/// </param>
/// <param name="Type">How its value is checked: boolean, choice or number.</param>
public sealed record PageSetting(string Name, JsonNode? Value, bool Automatic, string? DisabledReason, bool LocalCounts, JsonNode? Default,
    string Type, IReadOnlyList<string> Choices, int Min, int Max, int Step);

/// <summary>
/// The options the page applies itself (the theme, the editor, the zoom, auto-save, the download dialog), handed to its scripts in the head of
/// every layout, before the theme is set (docs/preferences/layers.md, Where options are applied). Made by <see cref="PageOptionsReader"/>.
/// </summary>
public sealed class _PageOptions
{
    /// <summary>The local preferences, which the page options are decided with.</summary>
    public const string LocalPreferencesScript = "Features/Preferences/OnPage/local-preferences.js";

    /// <summary>What applies on the page.</summary>
    public const string Script = "Features/Preferences/OnPage/page-options.js";

    /// <summary>The color of the button that leads to the preferences of the entry, for the pages that have it.</summary>
    public const string ButtonScript = "Features/Preferences/OnPage/preferences-button.js";

    /// <summary>The paths the options are looked for at, the most specific first, with a leading <c>/</c> (for the local preferences).</summary>
    public required IReadOnlyList<string> Paths { get; init; }

    public required IReadOnlyList<PageSetting> Settings { get; init; }
}
