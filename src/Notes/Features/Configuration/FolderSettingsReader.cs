using Notes.Features.Configuration.Migrations;
using Notes.Features.Keywords;
using Notes.Features.OwnFiles;
using Notes.Features.Permissions;

namespace Notes.Features.Configuration;

/// <summary>
/// Reads what the files with the settings of a folder say (<c>.config.json</c>, <c>.perms.json</c> and <c>.keywords.json</c>), wherever their
/// texts come from: the disk (<see cref="FolderConfigStore"/>), an archive, or an earlier state of the history. Each is brought up to the current
/// version of its format first, in memory.
/// </summary>
/// <param name="texts">How what is wrong is worded (the site's); the app's own without.</param>
public sealed class FolderSettingsReader(ConfigMigrator configMigrator, PermsMigrator permsMigrator, KeywordsMigrator keywordsMigrator,
    ConfigTexts? texts = null)
{
    public ConfigMigrator ConfigMigrator { get; } = configMigrator;

    public PermsMigrator PermsMigrator { get; } = permsMigrator;

    public KeywordsMigrator KeywordsMigrator { get; } = keywordsMigrator;

    /// <summary>What brings that kind of file up to date; null for one without settings.</summary>
    public ConfigMigrator? MigratorOf(OwnFile file)
        => file == OwnFile.Configuration ? ConfigMigrator
            : file == OwnFile.Permissions ? PermsMigrator
            : file == OwnFile.Keywords ? KeywordsMigrator
            : null;

    /// <param name="configText">The text of the <c>.config.json</c>, or null if there is none.</param>
    /// <param name="permsText">
    /// The text of the <c>.perms.json</c>, or null if there is none. A configuration from before there was one has the permissions in it, which
    /// then count instead of these.
    /// </param>
    /// <param name="keywordsText">The same of the <c>.keywords.json</c>. Left out where keywords don't matter (in an archive, in the history).</param>
    public FolderConfigState Read(string? configText, string? permsText, string? keywordsText = null)
    {
        ParseResult<FolderConfig>? config = null;
        if (configText is not null)
        {
            MigrationResult migrated = ConfigMigrator.Migrate(configText);
            config = migrated.Error is not null
                ? ParseResult<FolderConfig>.Failed([migrated.Error])
                : ConfigParser.ParseFolder(migrated.Text, existingFiles: null, texts);
            permsText = migrated.SplitOff.GetValueOrDefault(OwnFile.Permissions) ?? permsText;
            keywordsText = migrated.SplitOff.GetValueOrDefault(OwnFile.Keywords) ?? keywordsText;
        }

        ParseResult<FolderPerms>? perms = null;
        if (permsText is not null)
        {
            MigrationResult migrated = PermsMigrator.Migrate(permsText);
            perms = migrated.Error is not null
                ? ParseResult<FolderPerms>.Failed([migrated.Error])
                : PermsParser.ParseFolder(migrated.Text, existingFiles: null, texts);
        }

        ParseResult<DirectoryKeywords>? keywords = null;
        if (keywordsText is not null)
        {
            MigrationResult migrated = KeywordsMigrator.Migrate(keywordsText);
            // (Without a version it can't be told which one it is written for: that is said, not filled in)
            keywords = migrated.Error is not null
                ? ParseResult<DirectoryKeywords>.Failed([migrated.Error])
                : KeywordsParser.Parse(migrated.From == ConfigVersions.Zero ? keywordsText : migrated.Text, texts);
        }

        return new FolderConfigState(config?.Value, config?.Errors ?? [])
        {
            Perms = perms?.Value, PermsErrors = perms?.Errors ?? [],
            Keywords = keywords?.Value ?? DirectoryKeywords.None, KeywordsErrors = keywords?.Errors ?? []
        };
    }
}
