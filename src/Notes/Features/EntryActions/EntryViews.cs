using Notes.Features.Configuration;
using Notes.Features.Keywords.Editing;
using Notes.Features.Lists;
using Notes.Features.Markdown.CommonMark;
using Notes.Features.Permissions;
using Notes.Features.Preferences.Editing;

namespace Notes.Features.EntryActions;

/// <summary>
/// The parameters that ask for another view of an entry instead of the entry itself, such as its configuration. They are no actions, but a
/// request asks for no more than one of either.
/// </summary>
public static class EntryViews
{
    /// <summary>The views about the entry as it is now, which an earlier state doesn't have.</summary>
    private static readonly string[] OnlyOfNow = [ConfigHandler.ConfigParameter, PermsHandler.PermsParameter, KeywordsHandler.KeywordsParameter,
        PreferencesHandler.PreferencesParameter, ListDefinitionHandler.DefinitionParameter];

    private static readonly string[] All = [.. OnlyOfNow, MarkdownTranslation.Parameter];

    /// <summary>How many of the views the query asks for.</summary>
    public static int CountIn(IQueryCollection query) => All.Count(query.ContainsKey);

    public static bool AsksForOneOnlyOfNow(IQueryCollection query) => OnlyOfNow.Any(query.ContainsKey);
}
