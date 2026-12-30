using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Auth;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.Markdown.Titles;

namespace Notes.Features.Editor.EditorHelp;

/// <summary>What the editor that is open can do.</summary>
public class _EditorHelpModal : PageModel
{
    public bool IsSimple { get; init; }
    public bool IsMarkdown { get; init; }
    public bool CanWrite { get; init; }

    /// <summary>The sections that have something for this editor and file, with only that.</summary>
    public IEnumerable<EditorHelpSection> SectionsOf(EditorHelpTexts texts)
        => texts.Sections.Select(section => section with { Entries = [.. section.Entries.Where(entry => IsFor(entry.For))] })
            .Where(section => section.Entries.Count > 0);

    /// <summary>What can be written into the file besides ordinary Markdown.</summary>
    public IReadOnlyList<SyntaxSection> SyntaxOf(EditorHelpTexts texts) => IsMarkdown ? texts.Syntax : [];

    private bool IsFor(HelpFor target)
        => target.HasFlag(IsSimple ? HelpFor.SimpleEditor : HelpFor.CodeEditor)
            && (CanWrite || !target.HasFlag(HelpFor.Writing))
            && (IsMarkdown || !target.HasFlag(HelpFor.Markdown));
}

/// <summary><c>?fragment=editor-help&amp;editor=simple</c> (or <c>code</c>), of a file the user may read.</summary>
public sealed class EditorHelpDialog(AccessTree tree) : IEntryFragment
{
    public string Name => "editor-help";

    public FragmentView? ViewFor(EntryRequest request)
    {
        if (!File.Exists(request.PhysicalPath))
            return null;
        EntryAccessInfo access = tree.GetAccess(request.User, request.PhysicalPath);
        return access.CanRead
            ? new FragmentView("/Features/Editor/EditorHelp/_EditorHelpModal.cshtml", new _EditorHelpModal
            {
                IsSimple = string.Equals(request.Request.Query["editor"], "simple", StringComparison.OrdinalIgnoreCase),
                IsMarkdown = MarkdownTitles.IsMarkdown(request.PhysicalPath),
                CanWrite = access.CanWrite
            })
            : null;
    }
}
