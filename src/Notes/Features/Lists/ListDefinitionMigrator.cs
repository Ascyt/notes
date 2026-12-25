using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Semver;

namespace Notes.Features.Lists;

/// <summary>The version of the format of <c>.listdef.json</c>, counted apart from that of <c>.config.json</c> (<see cref="ConfigVersions"/>).</summary>
public static class ListDefinitionVersions
{
    /// <summary>The version this app writes. Raised with every change of the format, as <see cref="ConfigVersions.Current"/> is.</summary>
    public static SemVersion Current { get; } = new(1, 0, 0);
}

/// <summary>
/// Brings the text of a <c>.listdef.json</c> up to its current version, as <see cref="ConfigMigrator"/> does for a <c>.config.json</c>. There
/// is no migration yet. (The first one also has to be written to the files, see <see cref="FolderConfigStore.MigrateAll"/>.)
/// </summary>
public sealed class ListDefinitionMigrator(ILogger<ConfigMigrator> logger, ConfigTexts? texts = null)
    : ConfigMigrator(ListDefinitionVersions.Current, [], logger, texts);
