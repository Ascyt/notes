using Microsoft.AspNetCore.Mvc;
using Notes.Features.Editor.Live;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.Markdown.Titles;
using Notes.Features.Media;

namespace Notes.Features.Markdown.Cards;

/// <summary>
/// Answers <c>?card</c> (or <c>?card=section</c>): what the card of a reference to the entry shows (reference-cards.ts, docs/usage/references.md),
/// for who asks. Asked for by pointing at something, so it never starts anything: a zipped directory stays zipped
/// (<see cref="ZippedFolders.ArchiveGate"/>), and the script doesn't ask for a password, though what one locks is answered as for any request.
/// </summary>
public sealed class ReferenceCardHandler(MarkdownPreviews previews, LiveDocuments documents, FragmentAnswers answers) : IEntryGetAction
{
    public const string CardParameter = "card";

    public string Parameter => CardParameter;
    public AccessNeeded Needs => AccessNeeded.Readable;

    /// <summary>Whether a reference to the file has a card.</summary>
    public static bool HasCard(string path) => MarkdownTitles.IsMarkdown(path) || MediaTypes.KindOf(path) is MediaKind.Image or MediaKind.Video;

    public async Task<IActionResult> GetAsync(EntryRequest request)
    {
        if (!File.Exists(request.PhysicalPath) || !HasCard(request.PhysicalPath))
            return new NotFoundResult();

        _ReferenceCard card = new() { Media = MediaTypes.KindOf(request.PhysicalPath), Name = Path.GetFileName(request.PhysicalPath) };
        if (MarkdownTitles.IsMarkdown(request.PhysicalPath))
        {
            if (await documents.CurrentTextOfAsync(request.PhysicalPath) is not { } text)
                return new NotFoundResult();
            RenderedMarkdown rendered = await previews.RenderAsync(text, new MarkdownPage(request.PhysicalPath, request.User, request.Request.Host.Host));
            card = new _ReferenceCard { Blocks = CardBlocks.Of(rendered.Blocks, request.Value) };
        }
        return answers.Of(request.Context, new FragmentView("/Features/Markdown/Cards/_ReferenceCard.cshtml", card));
    }
}
