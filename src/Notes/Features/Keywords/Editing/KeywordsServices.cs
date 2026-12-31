using Microsoft.Extensions.DependencyInjection.Extensions;
using Notes.Features.Components.Assets;
using Notes.Features.Components.DocumentedProperties;
using Notes.Features.Configuration;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;

namespace Notes.Features.Keywords.Editing;

public static class KeywordsServices
{
    /// <summary>The dialog of the keywords of an entry (<c>?fragment=keywords</c>) and saving them (<c>?keyword-parts</c>), and the page with the file as text (<c>?keywords</c>), with its texts (the site's to replace).</summary>
    public static IServiceCollection AddKeywordsEditing(this IServiceCollection services)
    {
        services.TryAddSingleton<KeywordsDialogTexts>();
        foreach (string part in KeywordsEditing.PartsOf(isFile: false))
            _ = services.AddDescribedJson(KeywordsSchema.DescriptionOfPart(part), provider => KeywordsSchema.OfPart(part, provider.GetRequiredService<ConfigTexts>()));
        _ = services
            .AddDescribedJson(KeywordsFileSchema.DescriptionOf(isFile: false), provider => provider.GetRequiredService<KeywordsFileSchema>().Directory)
            .AddDescribedJson(KeywordsFileSchema.DescriptionOf(isFile: true), provider => provider.GetRequiredService<KeywordsFileSchema>().FileBody);
        return services.AddSingleton<KeywordsPartChecks>()
            .AddSingleton<KeywordsEditing>()
            .AddComponentStyles(_KeywordsModal.Styles)
            .AddFragment<KeywordsDialog>()
            .AddFragment<UsableKeywordsFragment>()
            .AddSingleton<KeywordsForUsers>()
            .AddSingleton<KeywordsFileSchema>()
            .AddEntryAction<KeywordPartsHandler>()
            .AddEntryAction<KeywordsHandler>();
    }
}
