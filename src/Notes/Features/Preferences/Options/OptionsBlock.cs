using System.Text.Json.Nodes;

namespace Notes.Features.Preferences.Options;

/// <summary>A short name's target (docs/preferences/redirects.md), as checked by <see cref="RedirectTargets"/>.</summary>
/// <param name="Listed">Whether it is listed in the listing of its directory, under "Redirects".</param>
/// <param name="Title">What the listing shows in place of the short name, or null for the short name. May be set where it isn't listed too.</param>
/// <param name="Pinned">Whether it is listed under "Pinned" instead, where it is listed at all.</param>
public sealed record Redirect(string To, bool Listed = false, string? Title = null, bool Pinned = false);

/// <summary>
/// The options one place sets for one path: a block of <c>options</c> or <c>forcedOptions</c> in a configuration, the options of an entry of
/// a user's preferences, of local preferences, or of the address. What isn't in it is not set; what is set to null is set to automatic
/// (docs/preferences/layers.md, Not set, and set to automatic).
/// </summary>
/// <param name="Inherit">Whether the blocks above (of the same place) count too; true where it isn't written.</param>
/// <param name="Settings">The settings it sets, by name (<see cref="OptionSettings"/>), each a JSON value it may have, or null for automatic.</param>
/// <param name="Redirects">The short names it sets, ignoring case, each a target or null (which takes away the short name of a block below).</param>
public sealed record OptionsBlock(bool Inherit, IReadOnlyDictionary<string, JsonNode?> Settings, IReadOnlyDictionary<string, Redirect?> Redirects)
{
    /// <summary><c>{}</c>: inherits, and sets nothing.</summary>
    public static OptionsBlock Empty { get; } = new(true, new Dictionary<string, JsonNode?>(),
        new Dictionary<string, Redirect?>(StringComparer.OrdinalIgnoreCase));

    /// <summary>Whether it says nothing at all, as <c>{}</c>.</summary>
    public bool IsEmpty => Inherit && Settings.Count == 0 && Redirects.Count == 0;

    /// <summary>Whether the block sets the setting (to a value or to automatic), and to what.</summary>
    public bool TryGet(string setting, out JsonNode? value) => Settings.TryGetValue(setting, out value);
}
