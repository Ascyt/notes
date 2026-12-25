using Microsoft.Extensions.DependencyInjection.Extensions;
using Notes.Features.Components.Assets;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.Lists.Table;
using Notes.Features.OwnFiles;
using Notes.Pages.ListDefinitionEditor;

namespace Notes.Features.Lists;

public static class ListServices
{
    /// <summary>
    /// Lists (docs/usage/lists.md): their definitions, the page that edits them, and whether the items follow them. The texts are the site's
    /// to replace (<see cref="ListTexts"/>, <see cref="ListDefinitionViewTexts"/>).
    /// </summary>
    public static IServiceCollection AddLists(this IServiceCollection services)
    {
        services.TryAddSingleton<ListTexts>();
        services.TryAddSingleton<ListDefinitionViewTexts>();
        return services
            .AddOwnFileFormat<ListDefinitionMigrator>(OwnFile.ListDefinition)
            .AddSingleton<ListDefinitionReader>()
            .AddSingleton<ListDefinitionStore>()
            .AddSingleton<ListDefinitionSchema>()
            .AddSingleton<ItemChecker>()
            .AddSingleton<ItemsInText>()
            .AddSingleton<ItemTables>()
            .AddComponentStyles(_ItemProblems.Styles, ItemTable.Styles)
            .AddFragment<DeleteDefinitionDialog>()
            .AddFragment<ItemProblemsFragment>()
            .AddEntryAction<ListDefinitionHandler>()
            .AddEntryAction<ItemProblemsHandler>();
    }
}
