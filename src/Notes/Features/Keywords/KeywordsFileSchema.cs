using System.Text.Json;
using Notes.Features.Configuration;

namespace Notes.Features.Keywords;

/// <summary>The JSON schemas that the page of the keywords completes and checks against, put together from those of the parts.</summary>
public sealed class KeywordsFileSchema(ConfigTexts texts)
{
    /// <summary>What the list of what can be in it is called.</summary>
    public static string DescriptionOf(bool isFile) => isFile ? "keywords-file" : "keywords-directory";

    private string? _directory, _fileBody;

    /// <summary>For the <c>.keywords.json</c> of a directory.</summary>
    public string Directory => _directory ??= JsonSerializer.Serialize(ObjectOf(new()
    {
        [ConfigParser.VersionKey] = new Dictionary<string, object> { ["const"] = KeywordsVersions.Current.ToString(), ["description"] = texts.SchemaVersion },
        [KeywordsParser.IncludeFromKey] = KeywordsSchema.IncludeFrom(texts),
        [KeywordsParser.DefaultKey] = KeywordsSchema.Default(texts),
        [KeywordsParser.KeywordsKey] = KeywordsSchema.Keywords(texts),
        [ConfigParser.FilesKey] = new Dictionary<string, object>
        {
            ["type"] = "array", ["description"] = texts.SchemaKeywordsOfFiles,
            ["items"] = ObjectOf(new()
            {
                [ConfigParser.NameKey] = new Dictionary<string, object> { ["type"] = "string", ["description"] = texts.SchemaFileName },
                [KeywordsParser.KeywordsKey] = KeywordsSchema.Keywords(texts)
            }, ConfigParser.NameKey)
        }
    }, ConfigParser.VersionKey));

    /// <summary>For the entry of a file, without its name.</summary>
    public string FileBody => _fileBody ??= JsonSerializer.Serialize(ObjectOf(new() { [KeywordsParser.KeywordsKey] = KeywordsSchema.Keywords(texts) }));

    private static Dictionary<string, object> ObjectOf(Dictionary<string, object> properties, params string[] required)
        => new() { ["type"] = "object", ["additionalProperties"] = false, ["required"] = required, ["properties"] = properties };
}
