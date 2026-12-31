using System.Text.Json;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notes.Features.Components.Assets;
using Notes.Features.Components.DocumentedProperties;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.Preferences.Editing;
using Notes.Features.Preferences.OnPage;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;
using Notes.Features.Preferences.Users;
using Notes.Pages.Preferences;

namespace Notes.Features.Preferences;

public static class PreferencesServices
{
    /// <summary>
    /// The options of the entries (docs/preferences.md): every user's preferences, kept in memory, and what decides an option from all of its
    /// layers.
    /// </summary>
    public static IServiceCollection AddPreferences(this IServiceCollection services)
    {
        // What is wrong with options and preferences is told in their texts, the site's to replace
        services.TryAddSingleton<OptionTexts>();
        services.TryAddSingleton<PreferencesTexts>();
        _ = services.AddSingleton<UserPreferencesStore>();
        _ = services.AddSingleton<OptionResolver>();
        _ = services.AddSingleton<EntryOptions>();
        _ = services.AddSingleton<PageOptionsReader>();

        // The preferences of an entry (?preferences): its texts are the site's to replace (see PreferencesViewTexts)
        services.TryAddSingleton<PreferencesViewTexts>();
        _ = services.AddComponentStyles(PreferencesView.Styles);
        _ = services.AddDescribedJson(UserPreferencesSchema.Description, provider => UserPreferencesSchema.Of(provider.GetRequiredService<PreferencesTexts>()));
        foreach (OptionsPlace place in Enum.GetValues<OptionsPlace>())
            // (What the block itself is isn't in the list, only what is in it)
            _ = services.AddDescribedJson(OptionsSchema.DescriptionOf(place),
                provider => JsonSerializer.Serialize(OptionsSchema.Of(place, provider.GetRequiredService<PreferencesTexts>(), description: "")));
        return services.AddEntryAction<PreferencesHandler>().AddFragment<PreferencesLegendDialog>();
    }
}
