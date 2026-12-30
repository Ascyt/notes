using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Semver;

namespace Notes.Features.Lists;

/// <summary>The version of the format of <c>.listdef.json</c>, counted apart from that of <c>.config.json</c> (<see cref="ConfigVersions"/>).</summary>
public static class ListDefinitionVersions
{
    /// <summary>
    /// The version this app writes. Raised with every change of the format, as <see cref="ConfigVersions.Current"/> is. 1.1.0 added
    /// <c>fixedWidthPercent</c>, and <c>color</c> of a <c>referenceType</c>, 1.2.0 <c>renamedFrom</c>, 1.3.0
    /// <c>fieldsFrom</c>, 1.4.0 several types, 1.5.0 <c>overflow</c>, and <c>inplaceColor</c> of a <c>referenceType</c>.
    /// </summary>
    public static SemVersion Current { get; } = new(1, 5, 0);
}

/// <summary>
/// Brings the text of a <c>.listdef.json</c> up to its current version, as <see cref="ConfigMigrator"/> does for a <c>.config.json</c>. There
/// is no migration yet: so far, a new version only added what can be left out.
/// </summary>
public sealed class ListDefinitionMigrator(ILogger<ConfigMigrator> logger, ConfigTexts? texts = null)
    : ConfigMigrator(ListDefinitionVersions.Current, [], logger, texts);
