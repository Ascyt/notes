using System.Text.Json.Nodes;
using Notes.Features.Keywords;
using Semver;

namespace Notes.Features.Configuration.Migrations;

/// <summary>
/// 2.5.0: keywords come in (docs/administration/keywords.md), whose settings every directory's configuration has with nothing set and a comment
/// for each, as a new configuration had them then (2.6.0 moves them out again). Done on the text, so the file's comments stay.
/// </summary>
public sealed class AddNoKeywords : ITextConfigMigration
{
    public SemVersion Version => new(2, 5, 0);
    public string Description => "\"useKeywordsFrom\": null, \"keywordDefault\": null and \"keywords\": [] are added before files";

    public string ApplyToText(string text)
        => ConfigText.AddNoKeywords(text) ?? throw new InvalidOperationException("The text can't be read as a configuration.");

    public void Apply(JsonObject root)
    {
        // Where the text version puts them: before files (without the comments, which an object can't hold)
        foreach ((string key, JsonNode? value) in new (string, JsonNode?)[]
                     { (ConfigText.OldIncludeFromKey, null), (ConfigText.OldDefaultKey, null), (KeywordsParser.KeywordsKey, new JsonArray()) })
            if (!root.ContainsKey(key) && root.IndexOf(ConfigParser.FilesKey) is >= 0 and var files)
                root.Insert(files, key, value);
    }
}
