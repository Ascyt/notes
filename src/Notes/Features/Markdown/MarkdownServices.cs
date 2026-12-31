using Microsoft.Extensions.DependencyInjection.Extensions;
using Notes.Features.Components.Assets;
using Notes.Features.EntryActions;
using Notes.Features.Markdown.CommonMark;
using Notes.Features.Markdown.Preview;

namespace Notes.Features.Markdown;

public static class MarkdownServices
{
    /// <summary>
    /// Rendered Markdown on the page of a file: its texts (the site's to replace, see <see cref="MarkdownTexts"/>), rendering within limits (<see cref="MarkdownPreviews"/>), and keeping open previews
    /// up to date (<see cref="Preview.Live.LivePreviews"/>). Its styles are on every page, as the cards of entries are.
    /// </summary>
    public static IServiceCollection AddMarkdown(this IServiceCollection services)
    {
        services.TryAddSingleton<MarkdownTexts>();
        _ = services.AddComponentStyles(MarkdownAssets.Styles);
        _ = services.AddSingleton<Cards.EntryCards>();
        _ = services.AddSingleton<References.ReferenceValues>();
        _ = services.AddSingleton<References.ReferenceResolver>();
        _ = services.AddSingleton<References.InplaceFiles>();
        _ = services.AddSingleton<References.UsableKeywords>();
        _ = services.AddSingleton<MarkdownPreviews>();
        _ = services.AddSingleton<UnsavedMarkdown>();
        _ = services.AddSingleton<References.InEditor.EditorReferences>();
        _ = services.AddSingleton<References.InEditor.ReferenceSuggestions>();
        // The titles of the markdown files and the fields of items, read once and kept up to date (walked when the app starts, see NotesHosting)
        _ = services.AddSingleton<Titles.MarkdownFileIndex>().AddSingleton<Titles.ShownTitles>();
        _ = services.AddScoped<Titles.RescanMarkdownTitlesJob>();
        _ = services.AddSingleton<Preview.Live.LivePreviews>();
        _ = services.AddHostedService(provider => provider.GetRequiredService<Preview.Live.LivePreviews>());
        return services.AddEntryAction<RenderUnsavedHandler>().AddEntryAction<TranslateUnsavedHandler>().AddEntryAction<Cards.ReferenceCardHandler>()
            .AddEntryAction<References.InEditor.EditorReferencesHandler>().AddEntryAction<References.InEditor.ReferenceSuggestionsHandler>();
    }
}
