using Notes.Features.Auth;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;

namespace Notes.Features.Keywords.Editing;

/// <summary>One of the texts in the dialog.</summary>
/// <param name="Key">What it is called in the <c>.keywords.json</c>.</param>
/// <param name="Text">As it is written there; "" where nothing is set.</param>
/// <param name="Schema">The JSON schema the editor completes and checks against, or null for what applies to a file, which is only shown.</param>
/// <param name="Problem">What is wrong with it as it is saved, or null.</param>
/// <param name="Skeleton">What its editor starts with where nothing is set, to be filled in, or null for what applies to a file.</param>
public sealed record KeywordsPart(string Key, string Text, string? Schema, string? Problem, string? Skeleton)
{
    public bool IsApplied => Schema is null;
}

/// <summary>What the script of the dialog knows (_KeywordsModal.ts).</summary>
/// <param name="NamePrefix">What the directories above put before the names.</param>
/// <param name="NeedsBrackets">Whether they say that keywords only count in angle brackets.</param>
/// <param name="MonacoPath">Where Monaco is served from.</param>
/// <param name="EditorScript">The script that makes the editors, loaded where the page doesn't have it; null if the site left it out.</param>
public sealed record KeywordsDialogOptions(IReadOnlyList<KeywordsPart> Parts, bool IsReadOnly, string NamePrefix, bool NeedsBrackets,
    string MonacoPath, string? EditorScript);

/// <summary>What the cards of the entries in the list of usable keywords need, by the addresses it is loaded from (_KeywordsModal.ts).</summary>
/// <param name="Scripts">In the order they are to run.</param>
public sealed record KeywordCardAssets(IReadOnlyList<string> Styles, IReadOnlyList<string> Scripts);

/// <summary>The dialog with everything that is set about the keywords of an entry (docs/administration/keywords.md, The keywords button).</summary>
public sealed record _KeywordsModal
{
    /// <summary>The styles, and the script that opens it, by their paths in the library (see <see cref="Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Features/Keywords/Editing/_KeywordsModal.css";
    public const string Script = "Features/Keywords/Editing/_KeywordsModal.js";

    /// <summary>The address of the entry.</summary>
    public required string Address { get; init; }

    public required bool IsFile { get; init; }

    /// <summary>Whether it can use keywords, so that those it can are listed: any directory, for its files, and a Markdown file.</summary>
    public required bool CanUseKeywords { get; init; }

    /// <summary>Whether nothing can be typed and saved.</summary>
    public required bool IsReadOnly { get; init; }

    /// <summary>What is wrong with the file they are in, or null.</summary>
    public required string? Warning { get; init; }

    public required IReadOnlyList<KeywordsPart> Parts { get; init; }
    public required string NamePrefix { get; init; }
    public required bool NeedsBrackets { get; init; }

    public bool CanChange(KeywordsPart part) => !IsReadOnly && !part.IsApplied;

    public KeywordsDialogOptions Options(string monacoPath, string? editorScript)
        => new(Parts, IsReadOnly, NamePrefix, NeedsBrackets, monacoPath, editorScript);
}

/// <summary><c>?fragment=keywords</c>, for whoever may see the keywords of the entry.</summary>
public sealed class KeywordsDialog(KeywordsEditing editing, AccessTree tree) : IEntryFragment
{
    public string Name => "keywords";

    public FragmentView? ViewFor(EntryRequest request)
        => tree.GetKeywordsAccess(request.User, request.PhysicalPath) >= KeywordsAccess.Read
            ? new FragmentView("/Features/Keywords/Editing/_KeywordsModal.cshtml", editing.ViewFor(request.User, request.PhysicalPath))
            : null;
}
