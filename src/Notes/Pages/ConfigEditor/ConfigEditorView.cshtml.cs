using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Configuration;
using Notes.Features.Keywords;
using Notes.Features.Keywords.Editing;
using Notes.Features.Permissions;

namespace Notes.Pages.ConfigEditor;

/// <summary>What the editor's script (ConfigEditorView.ts) is told about the configuration.</summary>
/// <param name="MonacoPath">Where Monaco is served from.</param>
/// <param name="Schema">The JSON schema, as text.</param>
/// <param name="SaveUrl">Where Save sends the text.</param>
/// <param name="ReadOnlyMessage">What is said to who types into an editor that is read-only; null if it isn't.</param>
public sealed record ConfigEditorOptions(string MonacoPath, string Contents, string DefaultContents, string Schema, string SaveUrl,
    string? ReadOnlyMessage);

/// <summary>What of an entry the page shows.</summary>
public enum SettingsKind
{
    Configuration,
    Permissions,
    Keywords
}

/// <summary>
/// The page that shows the configuration of a folder or a file (<c>?config</c>) or its keywords (<c>?keywords</c>) to those who may open them,
/// and edits them for those who may change them; and the one that edits its permissions (<c>?perms</c>) for admins.
/// </summary>
public class ConfigEditorView : PageModel
{
    /// <summary>The styles and the script of the configuration page, by their paths in the library (see <see cref="Notes.Features.Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Pages/ConfigEditor/ConfigEditorView.css";
    public const string Script = "Pages/ConfigEditor/ConfigEditorView.js";

    public SettingsKind Kind { get; init; }

    public string VirtualPath { get; init; } = "";

    /// <summary>Where the entry is on disk (also in a bridge). Null for who isn't an admin: they aren't told how the site is run.</summary>
    public string? PhysicalPath { get; init; }

    /// <summary>Whether the user may only see it: nothing can be typed or saved.</summary>
    public bool IsReadOnly { get; init; }

    /// <summary>Whether entries of files may be left out of it, which is said then (whether there are any isn't).</summary>
    public bool MayLeaveOutEntries { get; init; }

    /// <summary>Whether it is the configuration of a file (otherwise of a folder).</summary>
    public bool IsFile { get; init; }

    /// <summary>What the editor starts with: the configuration as it is saved, or the default if there is none.</summary>
    public string Contents { get; init; } = "";

    /// <summary>What the editor is reset to.</summary>
    public string DefaultContents { get; init; } = "";

    /// <summary>The JSON schema the editor completes and checks against.</summary>
    public string Schema { get; init; } = "";

    /// <summary>
    /// What is wrong with the saved configuration (which until it is fixed leaves everyone but admins without access), or null if nothing.
    /// </summary>
    public string? Warning { get; init; }

    /// <summary>What the list of what can be written in it is called (<see cref="Features.Components.DocumentedProperties.DescribedJson.Name"/>).</summary>
    public string Description => Kind switch
    {
        SettingsKind.Permissions => PermsSchema.DescriptionOf(IsFile),
        SettingsKind.Keywords => KeywordsFileSchema.DescriptionOf(IsFile),
        _ => ConfigSchema.DescriptionOf(IsFile)
    };

    public ConfigEditorOptions EditorOptions(string monacoPath, string readOnlyMessage)
        => new(monacoPath, Contents, DefaultContents, Schema,
            "?" + Kind switch
            {
                SettingsKind.Permissions => PermsHandler.PermsParameter,
                SettingsKind.Keywords => KeywordsHandler.KeywordsParameter,
                _ => ConfigHandler.ConfigParameter
            }, IsReadOnly ? readOnlyMessage : null);
}
