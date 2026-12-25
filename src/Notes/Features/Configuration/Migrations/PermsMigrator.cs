using Semver;

namespace Notes.Features.Configuration.Migrations;

/// <summary>The version of the format of <c>.perms.json</c>, counted apart from that of <c>.config.json</c> (<see cref="ConfigVersions"/>).</summary>
public static class PermsVersions
{
    /// <summary>The version this app writes. Raised with every change of the format, as <see cref="ConfigVersions.Current"/> is.</summary>
    public static SemVersion Current { get; } = new(1, 1, 0);
}

/// <summary>All migrations of <c>.perms.json</c> there are, oldest first, as <see cref="ConfigMigrations.All"/> for <c>.config.json</c>.</summary>
public static class PermsMigrations
{
    public static IReadOnlyList<IConfigMigration> All { get; } = [new AddKeywordsLists()];
}

/// <summary>Brings the text of a <c>.perms.json</c> up to its current version, as <see cref="ConfigMigrator"/> does for a <c>.config.json</c>.</summary>
public sealed class PermsMigrator(ILogger<ConfigMigrator> logger, ConfigTexts? texts = null)
    : ConfigMigrator(PermsVersions.Current, PermsMigrations.All, logger, texts);
