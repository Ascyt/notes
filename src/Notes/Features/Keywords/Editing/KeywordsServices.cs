using Microsoft.Extensions.DependencyInjection.Extensions;
using Notes.Features.Components.Assets;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;

namespace Notes.Features.Keywords.Editing;

public static class KeywordsServices
{
    /// <summary>The dialog of the keywords of an entry (<c>?fragment=keywords</c>) and saving them (<c>?keyword-parts</c>), and the page with the file as text (<c>?keywords</c>), with its texts (the site's to replace).</summary>
    public static IServiceCollection AddKeywordsEditing(this IServiceCollection services)
    {
        services.TryAddSingleton<KeywordsDialogTexts>();
        return services.AddSingleton<KeywordsPartChecks>()
            .AddSingleton<KeywordsEditing>()
            .AddComponentStyles(_KeywordsModal.Styles)
            .AddFragment<KeywordsDialog>()
            .AddSingleton<KeywordsForUsers>()
            .AddSingleton<KeywordsFileSchema>()
            .AddEntryAction<KeywordPartsHandler>()
            .AddEntryAction<KeywordsHandler>();
    }
}
