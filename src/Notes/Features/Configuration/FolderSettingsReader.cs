using Notes.Features.Configuration.Migrations;
using Notes.Features.Permissions;

namespace Notes.Features.Configuration;

/// <summary>
/// Reads what the two files with the settings of a folder say (<c>.config.json</c> and <c>.perms.json</c>), wherever their texts come from: the
/// disk (<see cref="FolderConfigStore"/>), an archive, or an earlier state of the history. Both are brought up to the current version of their
/// format first, in memory.
/// </summary>
/// <param name="texts">How what is wrong is worded (the site's); the app's own without.</param>
public sealed class FolderSettingsReader(ConfigMigrator configMigrator, PermsMigrator permsMigrator, ConfigTexts? texts = null)
{
    public ConfigMigrator ConfigMigrator { get; } = configMigrator;

    public PermsMigrator PermsMigrator { get; } = permsMigrator;

    /// <param name="configText">The text of the <c>.config.json</c>, or null if there is none.</param>
    /// <param name="permsText">
    /// The text of the <c>.perms.json</c>, or null if there is none. A configuration from before there was one has the permissions in it, which
    /// then count instead of these.
    /// </param>
    public FolderConfigState Read(string? configText, string? permsText)
    {
        ParseResult<FolderConfig>? config = null;
        if (configText is not null)
        {
            MigrationResult migrated = ConfigMigrator.Migrate(configText);
            config = migrated.Error is not null
                ? ParseResult<FolderConfig>.Failed([migrated.Error])
                : ConfigParser.ParseFolder(migrated.Text, existingFiles: null, texts);
            permsText = migrated.Perms ?? permsText;
        }

        ParseResult<FolderPerms>? perms = null;
        if (permsText is not null)
        {
            MigrationResult migrated = PermsMigrator.Migrate(permsText);
            perms = migrated.Error is not null
                ? ParseResult<FolderPerms>.Failed([migrated.Error])
                : PermsParser.ParseFolder(migrated.Text, existingFiles: null, texts);
        }

        return new FolderConfigState(config?.Value, config?.Errors ?? []) { Perms = perms?.Value, PermsErrors = perms?.Errors ?? [] };
    }
}
