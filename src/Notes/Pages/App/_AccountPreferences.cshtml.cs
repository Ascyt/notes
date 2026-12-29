using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Pages.App;

/// <summary>What the editor's script (ConfigEditorView.ts, which this page shares) is told about the user's preferences.</summary>
public sealed record AccountEditorOptions(string MonacoPath, string Contents, string DefaultContents, string Schema, string SaveUrl);

/// <summary>
/// The page below the account page (<c>/_/Account?preferences</c>, docs/preferences/editing.md, All preferences) with the user's whole
/// <c>preferences.json</c> in an editor.
/// </summary>
public class _AccountPreferences : PageModel
{
    /// <summary>What the editor starts with: the preferences as they are saved, or empty ones.</summary>
    public required string Contents { get; init; }

    /// <summary>What Reset puts into the editor: preferences that set nothing.</summary>
    public required string DefaultContents { get; init; }

    public required string Schema { get; init; }

    /// <summary>What is wrong with the saved preferences (which count for nothing until they are fixed), or null.</summary>
    public string? Warning { get; init; }

    /// <summary>Whether the user has disabled their preferences, so that what is saved here has no effect for now.</summary>
    public bool AreDisabled { get; init; }

    public AccountEditorOptions EditorOptions(string monacoPath, string saveUrl) => new(monacoPath, Contents, DefaultContents, Schema, saveUrl);
}
