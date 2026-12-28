using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Lists;
using Notes.Pages.ConfigEditor;

namespace Notes.Pages.ListDefinitionEditor;

/// <summary>
/// The page of the definition of a list (<c>?listdef</c>), which is edited like a configuration, or offered to a directory that has none.
/// </summary>
public class ListDefinitionView : PageModel
{
    /// <summary>The script of the page, by its path in the library (see <see cref="Features.Components.Assets.ComponentAssets"/>).</summary>
    public const string Script = "Pages/ListDefinitionEditor/ListDefinitionView.js";

    /// <summary>Keeps the names that fields had (field-names.ts).</summary>
    public const string FieldNamesScript = "Pages/ListDefinitionEditor/field-names.js";

    public required string VirtualPath { get; init; }

    /// <summary>Whether the user may only see it: nothing can be typed, saved or deleted.</summary>
    public required bool IsReadOnly { get; init; }

    /// <summary>Whether one is saved, which can be deleted.</summary>
    public required bool HasDefinition { get; init; }

    /// <summary>What the editor starts with: the definition as it is saved, or an empty one.</summary>
    public required string Contents { get; init; }

    /// <summary>What the editor is reset to.</summary>
    public required string DefaultContents { get; init; }

    /// <summary>The JSON schema the editor completes and checks against.</summary>
    public required string Schema { get; init; }

    /// <summary>The list (virtual path) that it takes its fields from, or null if it has its own, or the user may not open that one.</summary>
    public required string? FieldsFrom { get; init; }

    /// <summary>The other lists with the same fields (virtual paths) that the user may open.</summary>
    public required IReadOnlyList<string> UsedBy { get; init; }

    /// <summary>What is wrong with the saved definition, or null if nothing.</summary>
    public required string? Warning { get; init; }

    public ConfigEditorOptions EditorOptions(string monacoPath, string readOnlyMessage)
        => new(monacoPath, Contents, DefaultContents, Schema, "?" + ListDefinitionHandler.DefinitionParameter, IsReadOnly ? readOnlyMessage : null);
}
