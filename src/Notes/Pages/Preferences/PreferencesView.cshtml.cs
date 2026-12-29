using System.Text.Json.Nodes;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Pages.Preferences;

/// <summary>One option as it applies to the entry (the right editor of the page), with what the script needs to write and check it.</summary>
/// <param name="Name">Its name, dotted for a property of an option that is an object (<c>ordering.by</c>).</param>
/// <param name="ParentDescription">For a property of an object, what the object is about; otherwise null.</param>
/// <param name="Values">The values it takes, written next to it.</param>
/// <param name="Value">The value the server decided (the default where it is automatic).</param>
/// <param name="Inferred">
/// Where it is automatic, what the server can tell it is (the Markdown title of a file, as its title); otherwise null. What the browser
/// can tell (the system's theme, a phone) is up to the script.
/// </param>
/// <param name="Source">The layer that decided it, in lowercase (forced, address, user, options, default): the local preferences are up to the script.</param>
/// <param name="ConfigDirectory">For admins, the virtual path of the configuration that sets it; null otherwise.</param>
/// <param name="Locally">Whether the local preferences may set it.</param>
/// <param name="EntryOnly">Whether only the entry's own block counts (title, pinned).</param>
/// <param name="Implemented">Whether anything applies it yet: the page says of the others that they aren't implemented yet.</param>
/// <param name="Type">How its value is checked: boolean, choice, number, title or nameFormat.</param>
public sealed record AppliedSetting(string Name, string Description, string? ParentDescription, string Values, JsonNode? Value,
    JsonNode? Inferred, string Source, bool Automatic, string? ConfigDirectory, bool Locally, bool EntryOnly, bool Implemented, JsonNode? Default, string Type, IReadOnlyList<string> Choices,
    int Min, int Max, int Step);

/// <summary>A short name of a directory as it applies, and the layer it comes from.</summary>
public sealed record AppliedRedirect(string ShortName, string To, string? Title, bool Listed, bool Pinned, string Source);

/// <summary>Everything that applies to the entry, as the server decides it.</summary>
/// <param name="Redirects">The short names of a directory; null for a file, which has none.</param>
/// <param name="RedirectsImplemented">Whether anything applies the redirects yet.</param>
/// <param name="NotImplementedYet">Said before what an option does, where nothing applies it yet.</param>
public sealed record AppliedOptions(IReadOnlyList<AppliedSetting> Settings, IReadOnlyList<AppliedRedirect>? Redirects,
    string RedirectsDescription, string RedirectsValues, bool RedirectsImplemented, string NotImplementedYet);

/// <summary>What the page's script (PreferencesView.ts) is told.</summary>
/// <param name="MonacoPath">Where Monaco is served from.</param>
/// <param name="OwnContents">The user's own block for the path, as text (<c>{}</c> where they set nothing); empty without logging in.</param>
/// <param name="EntryPath">The path of the entry from the root, with a leading <c>/</c>, as the browser keeps its preferences.</param>
/// <param name="Paths">The paths the options are looked for at, the most specific first, the same way (for the local preferences).</param>
public sealed record PreferencesPageOptions(string MonacoPath, bool IsLoggedIn, bool CanSaveOwn, string OwnContents, object UserSchema,
    object LocalSchema, string EntryPath, IReadOnlyList<string> Paths, AppliedOptions Applies);

/// <summary>The preferences of an entry (<c>?preferences</c>): what the user set for its path, and what applies to it.</summary>
public class PreferencesView : PageModel
{
    /// <summary>The styles and the script of the page, by their paths in the library (see <see cref="Notes.Features.Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Pages/Preferences/PreferencesView.css";
    public const string Script = "Pages/Preferences/PreferencesView.js";

    public string VirtualPath { get; init; } = "";

    public bool IsFile { get; init; }

    public bool IsLoggedIn { get; init; }

    /// <summary>What is wrong with the user's saved preferences (which then count for nothing, and can't be changed here), or null.</summary>
    public string? Warning { get; init; }

    /// <summary>Whether the user has disabled their preferences, so that what is saved here has no effect for now.</summary>
    public bool AreDisabled { get; init; }

    public required PreferencesPageOptions Options { get; init; }

    /// <summary>The schemas of the two layers, as JSON, for the lists of what can be set.</summary>
    public string UserSchema => JsonSerializer.Serialize(Options.UserSchema);
    public string LocalSchema => JsonSerializer.Serialize(Options.LocalSchema);

    public PreferencesPageOptions PageOptions(string monacoPath) => Options with { MonacoPath = monacoPath };
}
