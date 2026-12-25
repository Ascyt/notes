using Notes.Features.Configuration.Migrations;

namespace Notes.Features.OwnFiles;

public static class OwnFileServices
{
    /// <summary>The files the app keeps in the directories (docs/development/own-files.md): what every kind of them shares.</summary>
    public static IServiceCollection AddOwnFiles(this IServiceCollection services)
        => services.AddSingleton<OwnFileStore>().AddSingleton<OwnFileChanges>();

    /// <summary>The format of a kind of file, with the service that brings its text up to date.</summary>
    public static IServiceCollection AddOwnFileFormat<TMigrator>(this IServiceCollection services, OwnFile file) where TMigrator : ConfigMigrator
        => services.AddSingleton<TMigrator>()
            .AddSingleton(provider => new OwnFileFormat(file, provider.GetRequiredService<TMigrator>()));
}
