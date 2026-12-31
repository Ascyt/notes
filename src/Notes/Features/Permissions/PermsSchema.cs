using System.Text.Json;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;

namespace Notes.Features.Permissions;

/// <summary>
/// The schema of the permissions as JSON Schema, for their editor, as <see cref="ConfigSchema"/> is for that of the configuration. The server
/// doesn't depend on it: <see cref="PermsParser"/> is what decides.
/// </summary>
public sealed class PermsSchema(ConfigTexts texts)
{
    /// <summary>What the list of what can be in it is called.</summary>
    public static string DescriptionOf(bool isFile) => isFile ? "perms-file" : "perms-directory";

    private string? _folder;
    private string? _fileBody;

    /// <summary>The schema of a folder's permissions, as JSON.</summary>
    public string Folder => _folder ??= JsonSerializer.Serialize(Build(forFile: false));

    /// <summary>The schema of what the editor of a single file shows (its entry without the name), as JSON.</summary>
    public string FileBody => _fileBody ??= JsonSerializer.Serialize(Build(forFile: true));

    private Dictionary<string, object> Build(bool forFile)
    {
        // (In the order of the file, which is how what can be set is listed)
        Dictionary<string, object> properties = [];
        if (!forFile)
            properties[ConfigParser.VersionKey] = ConfigSchema.Version(texts, PermsVersions.Current);
        properties[PermsParser.PermsKey] = PermsOf(forFile);
        if (!forFile)
        {
            properties[ConfigParser.FilesKey] = new Dictionary<string, object>
            {
                ["description"] = texts.SchemaPermsFiles,
                ["type"] = "array",
                ["items"] = new Dictionary<string, object>
                {
                    ["type"] = "object",
                    ["additionalProperties"] = false,
                    ["required"] = new[] { ConfigParser.NameKey, PermsParser.PermsKey },
                    ["properties"] = new Dictionary<string, object>
                    {
                        [ConfigParser.NameKey] = new Dictionary<string, object> { ["type"] = "string", ["description"] = texts.SchemaFileName },
                        [PermsParser.PermsKey] = PermsOf(isFile: true)
                    }
                }
            };
        }

        return new Dictionary<string, object>
        {
            ["$schema"] = "http://json-schema.org/draft-07/schema#",
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = forFile ? new[] { PermsParser.PermsKey } : [ConfigParser.VersionKey, PermsParser.PermsKey, ConfigParser.FilesKey],
            ["properties"] = properties,
            ["definitions"] = new Dictionary<string, object>
            {
                ["perms"] = Perms(),
                ["principals"] = PrincipalList(@"^([al]|[ugr]:\S(.*\S)?)$", texts.SchemaPrincipals, ["u:alice", "g:team-a", "r:viewer", "l", "a"]),
                // The lists that allow changing something: no "a", those who are not logged in may not change anything
                ["changingPrincipals"] = PrincipalList(@"^(l|[ugr]:\S(.*\S)?)$", texts.SchemaChangingPrincipals, ["u:alice", "g:team-a", "r:editor", "l"])
            }
        };
    }

    private Dictionary<string, object> PermsOf(bool isFile)
        => new() { ["$ref"] = "#/definitions/perms", ["description"] = texts.SchemaPerms(isFile) + " " + texts.SchemaOneListOfEach };

    private Dictionary<string, object> Perms()
    {
        Dictionary<string, object> properties = new()
        {
            [PermsParser.InheritKey] = new Dictionary<string, object> { ["type"] = "boolean", ["description"] = texts.SchemaInherit }
        };
        foreach (string key in PermsParser.ListKeys)
            properties[key] = new Dictionary<string, object>
            {
                ["$ref"] = "#/definitions/" + (PermsParser.NoAnonymousKeys.Contains(key) ? "changingPrincipals" : "principals"),
                ["description"] = texts.SchemaList(key)
            };

        return new Dictionary<string, object>
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = new[] { PermsParser.InheritKey },
            ["properties"] = properties
        };
    }

    private static Dictionary<string, object> PrincipalList(string pattern, string description, string[] examples)
        => new()
        {
            ["type"] = "array",
            ["uniqueItems"] = true,
            ["items"] = new Dictionary<string, object>
            {
                ["type"] = "string",
                ["pattern"] = pattern,
                ["description"] = description,
                ["examples"] = examples
            }
        };
}
