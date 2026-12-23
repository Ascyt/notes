using System.Text.Json;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Keywords;
using Notes.Features.Preferences.Options;
using Semver;

namespace Notes.Features.Configuration;

/// <summary>
/// The schema of the configuration as JSON Schema, which the editor uses to complete, explain and check what an admin types. The server
/// doesn't depend on it: <see cref="ConfigParser"/> is what decides (and what it accepts is what this describes).
/// </summary>
/// <remarks>What each setting means is in its texts (<see cref="ConfigTexts"/>), the site's to replace.</remarks>
public sealed class ConfigSchema(ConfigTexts texts)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    private string? _folder;
    private string? _fileBody;

    /// <summary>The schema of a folder's configuration, as JSON.</summary>
    public string Folder => _folder ??= JsonSerializer.Serialize(Build(forFile: false), Options);

    /// <summary>The schema of what the editor of a single file shows (its entry without the name), as JSON.</summary>
    public string FileBody => _fileBody ??= JsonSerializer.Serialize(Build(forFile: true), Options);

    private Dictionary<string, object> Build(bool forFile)
    {
        Dictionary<string, object> properties = new()
        {
            ["password"] = Password(isFile: forFile),
            ["passwordHash"] = PasswordHash()
        };
        AddOptions(properties, forFile ? OptionsPlace.File : OptionsPlace.Directory);
        properties[KeywordsParser.KeywordsKey] = KeywordsSchema.Keywords(texts);
        if (forFile)
            AddUnzip(properties);

        if (!forFile)
        {
            properties["version"] = Version(texts, ConfigVersions.Current);
            properties["gitignore"] = new Dictionary<string, object>
            {
                ["type"] = "boolean",
                ["description"] = texts.SchemaGitignore
            };
            properties[ConfigParser.ArchiveKey] = new Dictionary<string, object>
            {
                // (null: left to an onLowestLevel folder above)
                ["type"] = new[] { "object", "null" },
                ["description"] = texts.SchemaArchive,
                ["additionalProperties"] = false,
                ["required"] = new[] { ConfigParser.ArchiveEnabledKey },
                ["properties"] = new Dictionary<string, object>
                {
                    [ConfigParser.ArchiveEnabledKey] = new Dictionary<string, object>
                        { ["type"] = "boolean", ["description"] = texts.SchemaArchiveEnabled },
                    [ConfigParser.ArchiveFiletypeKey] = new Dictionary<string, object>
                        { ["enum"] = new[] { "7z", "zip" }, ["description"] = texts.SchemaArchiveFiletype },
                    [ConfigParser.ArchiveCompressionLevelKey] = new Dictionary<string, object>
                        { ["type"] = "integer", ["minimum"] = 0, ["maximum"] = ConfigParser.MaxCompressionLevel,
                            ["description"] = texts.SchemaArchiveCompressionLevel },
                    [ConfigParser.ArchiveEncryptedKey] = new Dictionary<string, object>
                        { ["type"] = "boolean", ["description"] = texts.SchemaArchiveEncrypted },
                    [ConfigParser.ArchiveOnLowestLevelKey] = new Dictionary<string, object>
                        { ["type"] = "boolean", ["description"] = texts.SchemaArchiveOnLowestLevel }
                }
            };
            properties[KeywordsParser.UseFromKey] = KeywordsSchema.UseFrom(texts);
            properties[KeywordsParser.DefaultKey] = KeywordsSchema.Default(texts);
            properties["files"] = new Dictionary<string, object>
            {
                ["description"] = texts.SchemaFiles,
                ["type"] = "array",
                ["items"] = new Dictionary<string, object>
                {
                    ["type"] = "object",
                    ["additionalProperties"] = false,
                    ["required"] = new[] { "name" },
                    ["properties"] = new Dictionary<string, object>
                    {
                        ["name"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = texts.SchemaFileName },
                        ["password"] = Password(isFile: true),
                        ["passwordHash"] = PasswordHash(),
                        [ConfigParser.UnzipPendingKey] = UnzipPending(),
                        [ConfigParser.UnzipErrorKey] = UnzipError(),
                        [ConfigParser.OptionsKey] = OptionsSchema.Of(OptionsPlace.File, texts, texts.SchemaOptions),
                        [ConfigParser.ForcedOptionsKey] = OptionsSchema.Of(OptionsPlace.File, texts, texts.SchemaForcedOptions),
                        [KeywordsParser.KeywordsKey] = KeywordsSchema.Keywords(texts)
                    }
                }
            };
        }

        return new Dictionary<string, object>
        {
            ["$schema"] = "http://json-schema.org/draft-07/schema#",
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = forFile ? Array.Empty<string>() : ["version", "gitignore", "files"],
            ["properties"] = properties
        };
    }

    /// <summary>The version of the format, whose current one is completed (also for <see cref="Permissions.PermsSchema"/>).</summary>
    internal static Dictionary<string, object> Version(ConfigTexts texts, SemVersion current)
        => new()
        {
            ["type"] = "string",
            ["pattern"] = @"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$",
            ["description"] = texts.SchemaVersion,
            ["examples"] = new[] { current.ToString() }
        };

    // (The editor can't count bytes: how long a password may be is said, and checked when it is saved)
    private Dictionary<string, object> Password(bool isFile)
        => new() { ["type"] = new[] { "string", "null" }, ["minLength"] = 1, ["description"] = texts.SchemaPassword(isFile) };

    private Dictionary<string, object> PasswordHash()
        => new() { ["type"] = "string", ["description"] = texts.SchemaPasswordHash };

    private void AddOptions(Dictionary<string, object> properties, OptionsPlace place)
    {
        properties[ConfigParser.OptionsKey] = OptionsSchema.Of(place, texts, texts.SchemaOptions);
        properties[ConfigParser.ForcedOptionsKey] = OptionsSchema.Of(place, texts, texts.SchemaForcedOptions);
    }

    private void AddUnzip(Dictionary<string, object> properties)
    {
        properties[ConfigParser.UnzipPendingKey] = UnzipPending();
        properties[ConfigParser.UnzipErrorKey] = UnzipError();
    }

    private Dictionary<string, object> UnzipPending()
        => new() { ["type"] = "boolean", ["description"] = texts.SchemaUnzipPending };

    private Dictionary<string, object> UnzipError()
        => new() { ["type"] = new[] { "string", "null" }, ["description"] = texts.SchemaUnzipError };
}
