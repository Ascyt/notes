using System.Text.Json;
using System.Text.Json.Nodes;
using Notes.Features.OwnFiles;
using Semver;

namespace Notes.Features.Configuration.Migrations;

/// <summary>
/// One step in changing what a <c>.config.json</c> looks like, e.g. a new required property or a property that moves into an object. It brings
/// a configuration written for the version before it up to <see cref="Version"/>. Steps are listed in <see cref="ConfigMigrations.All"/> and
/// described in docs/administration/configuration.md (Versions and migrations): read it before adding one.
/// </summary>
/// <remarks>
/// A migration is applied to every configuration that is older than <see cref="Version"/>, and to nothing else, so it may assume the structure
/// the previous version had (never that it was already changed). It must not set <c>version</c>: that is done after it.
/// </remarks>
public interface IConfigMigration
{
    /// <summary>The version of the configuration after this migration. Unique, and not newer than <see cref="ConfigVersions.Current"/>.</summary>
    SemVersion Version { get; }

    /// <summary>What the migration does, in a sentence. Logged when it is applied.</summary>
    string Description { get; }

    /// <summary>
    /// Changes the configuration, which is the root object of the file, in place. Comments are not part of what is changed here: a file that goes
    /// through a migration is written again without them (the layout is the standard one).
    /// </summary>
    /// <exception cref="InvalidOperationException">If the configuration is not what the migration can work with. Nothing is saved then.</exception>
    void Apply(JsonObject root);
}

/// <summary>
/// A migration that can also change the text of the file directly, so that its comments and layout stay (for something added, say). The
/// migrator uses <see cref="ApplyToText"/> as long as no migration before it in the same run had to read the file into an object; after one did,
/// the comments are gone anyway and <see cref="IConfigMigration.Apply"/> is used, which must make the same change.
/// </summary>
public interface ITextConfigMigration : IConfigMigration
{
    /// <summary>The text with the change made. Everything else stays as it is.</summary>
    /// <exception cref="InvalidOperationException">If the text is not what the migration can work with. Nothing is saved then.</exception>
    string ApplyToText(string text);
}

/// <summary>
/// A migration that moves something out of the <c>.config.json</c> into another file next to it. What it splits off counts in place of that
/// file wherever the old configuration is read, until both files are written (<see cref="FolderConfigStore"/>).
/// </summary>
public interface ISplittingConfigMigration : ITextConfigMigration
{
    /// <summary>The kind of file it goes into.</summary>
    OwnFile Into { get; }

    /// <summary>
    /// The text of that file, in the version of its format at the time of the migration, from the text as it is before the migration. Null if
    /// there is nothing to move. Something in it that isn't valid must stay so, and never be guessed at.
    /// </summary>
    /// <exception cref="InvalidOperationException">If the text is not what the migration can work with. Nothing is saved then.</exception>
    string? SplitOff(string text);

    /// <summary>The change made to an object, for where a comment is in the way of taking something out of the text: the comments go.</summary>
    protected static string ApplyWithoutComments(ISplittingConfigMigration migration, string text)
    {
        if (JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip }) is not JsonObject root)
            throw new InvalidOperationException("The text can't be read as a configuration.");
        migration.Apply(root);
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }
}

/// <summary>
/// All migrations there are, oldest first. A new one is a class that implements <see cref="IConfigMigration"/> and goes into this list.
/// </summary>
public static class ConfigMigrations
{
    public static IReadOnlyList<IConfigMigration> All { get; } = [new AddGitignore(), new AddNoPassword(), new AddDisabledArchive(),
        new AddDefaultListed(), new AddNoOptions(), new RenameDisplayNameToTitle(), new MovePermsToOwnFile(),
        new RenameNewFolderName(), new AddNoKeywords(), new MoveKeywordsToOwnFile()];
}
