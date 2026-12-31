using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.Helpers;
using Notes.Features.Markdown;
using Notes.Features.Markdown.References;
using Notes.Features.Markdown.Rendering;
using Notes.Features.Markdown.Titles;

namespace Notes.Features.Keywords.Editing;

/// <summary>A keyword in the list of those that can be used.</summary>
/// <param name="Written">As it is written in a file, in angle brackets where it only counts in them.</param>
/// <param name="ShownAs">What it is shown as where the file doesn't say.</param>
/// <param name="ShownText">The text it is shown as there, or null for the keyword itself (or for what is in the entry).</param>
/// <param name="EntryName">The title of its entry, or its name.</param>
public sealed record ListedKeyword(string Written, bool OnlyCountsInBrackets, ReferenceType ShownAs, string? ShownText, string EntryName, string Address);

/// <summary>The keywords that the files of a directory can use, or that a file can (docs/administration/keywords.md, The keywords button).</summary>
public sealed record _UsableKeywords
{
    public required bool IsFile { get; init; }
    public required IReadOnlyList<ListedKeyword> Keywords { get; init; }

    /// <summary>Whether there may be more of them.</summary>
    public required bool IsIncomplete { get; init; }
}

/// <summary><c>?fragment=usable-keywords</c>, once the list in the dialog is opened, for who gets the dialog.</summary>
public sealed class UsableKeywordsFragment(UsableKeywords keywords, ReferenceResolver resolver, EntryLocations locations, AccessTree tree) : IEntryFragment
{
    public const string FragmentName = "usable-keywords";

    public string Name => FragmentName;

    public async Task<FragmentView?> ViewForAsync(EntryRequest request)
    {
        bool isFile = !Directory.Exists(request.PhysicalPath);
        if (tree.GetKeywordsAccess(request.User, request.PhysicalPath) < KeywordsAccess.Read || (isFile && !MarkdownTitles.IsMarkdown(request.PhysicalPath)))
            return null;

        string virtualPath = locations.ToVirtualPath(request.PhysicalPath);
        SourceFile file = isFile ? resolver.PageFileOf(request.PhysicalPath) : new SourceFile(virtualPath, Address: null);
        (IReadOnlyList<UsableKeyword> found, bool isIncomplete) = await keywords.FindAsync(file,
            new MarkdownPage(request.PhysicalPath, request.User, request.Request.Host.Host));
        return new FragmentView("/Features/Keywords/Editing/_UsableKeywords.cshtml", new _UsableKeywords
        {
            IsFile = isFile,
            Keywords = [.. found.Take(UsableKeywords.Most).Select(ListedOf)],
            IsIncomplete = isIncomplete
        });
    }

    private ListedKeyword ListedOf(UsableKeyword usable)
    {
        string entryPath = locations.ToVirtualPath(usable.Entry.FullName);
        return new ListedKeyword(usable.OnlyCountsInBrackets ? $"<{usable.Name}>" : usable.Name, usable.OnlyCountsInBrackets, usable.ShownAs,
            usable.ShownAs == ReferenceType.Inplace ? null : usable.Keyword.Title, usable.Title ?? "/" + entryPath, VirtualPaths.ToAddress(entryPath));
    }
}
