using Microsoft.Extensions.DependencyInjection.Extensions;
using Notes.Features.Components.Assets;
using Notes.Features.Components.DocumentedProperties;
using Notes.Features.Configuration.Migrations;
using Notes.Features.EntryActions;
using Notes.Features.OwnFiles;
using Notes.Features.Permissions;
using Notes.Pages.ConfigEditor;

namespace Notes.Features.Configuration;

public static class ConfigurationServices
{
    /// <summary>
    /// The <c>.config.json</c>, <c>.perms.json</c> and <c>.keywords.json</c> of each folder, and the editors of the first two. Files from older versions of their formats
    /// (<see cref="ConfigVersions.Current"/>, <see cref="PermsVersions.Current"/>) are migrated when read. Migrations that don't fit the version
    /// don't let the app start.
    /// </summary>
    public static IServiceCollection AddConfiguration(this IServiceCollection services)
    {
        // What is wrong with a configuration is told in its texts, the site's to replace (see ConfigTexts)
        services.TryAddSingleton<ConfigTexts>();
        _ = services.AddSingleton<ConfigSchema>();
        _ = services.AddSingleton(provider => new ConfigMigrator(ConfigVersions.Current, ConfigMigrations.All,
            provider.GetRequiredService<ILogger<ConfigMigrator>>(), provider.GetRequiredService<ConfigTexts>()));
        _ = services.AddSingleton(provider => new PermsMigrator(
            provider.GetRequiredService<ILogger<ConfigMigrator>>(), provider.GetRequiredService<ConfigTexts>()));
        _ = services.AddSingleton(provider => new Keywords.KeywordsMigrator(
            provider.GetRequiredService<ILogger<ConfigMigrator>>(), provider.GetRequiredService<ConfigTexts>()));
        _ = services.AddSingleton<FolderSettingsReader>();
        _ = services.AddSingleton<ConfigForUsers>();
        _ = services.AddSingleton<Keywords.KeywordSources>();
        _ = services.AddSingleton<Keywords.KeywordIndex>()
            .AddSingleton<Keywords.TransferredKeywords>();
        _ = services.AddSingleton<SettingsSaving>();
        _ = services.AddSingleton<PermsSchema>();
        _ = services.AddOwnFiles();
        _ = services.AddSingleton<FolderConfigStore>();
        _ = services.AddSingleton<FolderConfigChanges>();
        _ = services.AddScoped<RescanConfigsJob>();
        // The configuration page: its texts are the site's to replace (see ConfigEditorTexts)
        services.TryAddSingleton<ConfigEditorTexts>();
        _ = services.AddComponentStyles(ConfigEditorView.Styles);
        _ = services
            .AddDescribedJson(ConfigSchema.DescriptionOf(isFile: false), provider => provider.GetRequiredService<ConfigSchema>().Folder)
            .AddDescribedJson(ConfigSchema.DescriptionOf(isFile: true), provider => provider.GetRequiredService<ConfigSchema>().FileBody)
            .AddDescribedJson(PermsSchema.DescriptionOf(isFile: false), provider => provider.GetRequiredService<PermsSchema>().Folder)
            .AddDescribedJson(PermsSchema.DescriptionOf(isFile: true), provider => provider.GetRequiredService<PermsSchema>().FileBody);
        return services.AddEntryAction<ConfigHandler>().AddEntryAction<PermsHandler>();
    }
}
