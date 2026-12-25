using System.Text.Json.Nodes;
using Notes.Features.Keywords;
using Notes.Features.OwnFiles;
using Semver;

namespace Notes.Features.Configuration.Migrations;

/// <summary>
/// 2.6.0: the keywords (<c>useKeywordsFrom</c>, <c>keywordDefault</c>, and <c>keywords</c>, the folder's and each file's) move into a file of
/// their own, <c>.keywords.json</c>, if anything is set. Done on the text, so the comments of both stay.
/// </summary>
public sealed class MoveKeywordsToOwnFile : ISplittingConfigMigration
{
    /// <summary>The format of the <c>.keywords.json</c> it makes, which later versions bring up to date as any other.</summary>
    private static readonly SemVersion KeywordsVersion = new(1, 0, 0);

    public SemVersion Version => new(2, 6, 0);
    public string Description => "what is set about keywords moves into .keywords.json";
    public OwnFile Into => OwnFile.Keywords;

    public string? SplitOff(string text) => ConfigText.SplitOffKeywords(text, KeywordsVersion);

    public string ApplyToText(string text)
        => ConfigText.RemoveKeywords(text) ?? ISplittingConfigMigration.ApplyWithoutComments(this, text);

    public void Apply(JsonObject root)
    {
        foreach (string key in new[] { ConfigText.OldIncludeFromKey, ConfigText.OldDefaultKey, KeywordsParser.KeywordsKey })
            _ = root.Remove(key);
        foreach (JsonNode? file in root[ConfigParser.FilesKey] as JsonArray ?? [])
            if (file is JsonObject entry)
                _ = entry.Remove(KeywordsParser.KeywordsKey);
    }
}
