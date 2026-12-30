using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Semver;

namespace Notes.Features.Keywords;

/// <summary>The version of the format of <c>.keywords.json</c>, counted apart from that of <c>.config.json</c> (<see cref="ConfigVersions"/>).</summary>
public static class KeywordsVersions
{
    /// <summary>
    /// The version this app writes. Raised with every change of the format, as <see cref="ConfigVersions.Current"/> is. 1.1.0 added
    /// <c>color</c>, 1.2.0 <c>inplaceColor</c>.
    /// </summary>
    public static SemVersion Current { get; } = new(1, 2, 0);
}

/// <summary>
/// Brings the text of a <c>.keywords.json</c> up to its current version, as <see cref="ConfigMigrator"/> does for a <c>.config.json</c>. There
/// is no migration yet: so far, a new version only added what can be left out.
/// </summary>
public sealed class KeywordsMigrator(ILogger<ConfigMigrator> logger, ConfigTexts? texts = null)
    : ConfigMigrator(KeywordsVersions.Current, [], logger, texts);
