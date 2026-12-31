using Microsoft.AspNetCore.Mvc;
using Notes.Features.Editor.Live;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.Helpers;
using Notes.Features.Markdown.Titles;
using Notes.Features.Media;
using Notes.Features.Runner;

namespace Notes.Features.Markdown.Cards;

/// <summary>
/// Answers <c>?card</c> (or <c>?card=section</c>): what the card of the entry shows (reference-cards.ts, docs/usage/references.md),
/// for who asks. Asked for by pointing at something, so it never starts anything: a zipped directory stays zipped
/// (<see cref="ZippedFolders.ArchiveGate"/>), and the script doesn't ask for a password, though what one locks is answered as for any request.
/// </summary>
public sealed class ReferenceCardHandler(EntryCards cards, MarkdownPreviews previews, LiveDocuments documents, RunnerResolver entries, IPathService paths,
    FragmentAnswers answers) : IEntryGetAction
{
    public const string CardParameter = "card";

    public string Parameter => CardParameter;
    public AccessNeeded Needs => AccessNeeded.Readable;

    /// <summary>At most this many entries of a directory are in its card, which is more than fit.</summary>
    private const int MostEntries = 30;

    public async Task<IActionResult> GetAsync(EntryRequest request)
    {
        bool isDirectory = Directory.Exists(request.PhysicalPath);
        if ((!isDirectory && !File.Exists(request.PhysicalPath)) || !cards.HasCard(request.User, request.PhysicalPath, isDirectory))
            return new NotFoundResult();
        if (isDirectory)
            return AnswerOf(request, new _ReferenceCard { Entries = await EntriesInAsync(request) });

        _ReferenceCard card = new() { Media = MediaTypes.KindOf(request.PhysicalPath), Name = Path.GetFileName(request.PhysicalPath) };
        if (MarkdownTitles.IsMarkdown(request.PhysicalPath))
        {
            if (await documents.CurrentTextOfAsync(request.PhysicalPath) is not { } text)
                return new NotFoundResult();
            RenderedMarkdown rendered = await previews.RenderAsync(text, new MarkdownPage(request.PhysicalPath, request.User, request.Request.Host.Host));
            card = new _ReferenceCard { Blocks = CardBlocks.Of(rendered, request.Value) };
        }
        return AnswerOf(request, card);
    }

    /// <summary>What the runner would take there: only what the user may open and what is listed for them.</summary>
    private async Task<IReadOnlyList<CardEntry>> EntriesInAsync(EntryRequest request)
        => [.. (await entries.OpenableInAsync(request.User, paths.ToVirtualPath(request.PhysicalPath) is var virtualPath and not "." ? virtualPath : ""))
            .Take(MostEntries).Select(entry => new CardEntry(entry.ShownName, entry.Icon))];

    private IActionResult AnswerOf(EntryRequest request, _ReferenceCard card)
        => answers.Of(request.Context, new FragmentView("/Features/Markdown/Cards/_ReferenceCard.cshtml", card));
}
