using System.Text.Json.Nodes;
using Notes.Features.Permissions;
using Semver;

namespace Notes.Features.Configuration.Migrations;

/// <summary>
/// 1.1.0 of the <c>.perms.json</c>: <c>keywordsAllow</c>, <c>keywordsReadonly</c> and <c>keywordsDeny</c> come in. The <c>config</c> lists decided
/// about the keywords until then, so every <c>perms</c> block (the folder's and each file's) gets those it has as its <c>keywords</c> lists too:
/// who may do what stays the same. Done on the text, so the file's comments stay.
/// </summary>
public sealed class AddKeywordsLists : ITextConfigMigration
{
    public SemVersion Version => new(1, 1, 0);
    public string Description => "the config lists of every perms block are copied to its new keywords lists";

    public string ApplyToText(string text)
        => ConfigText.AddKeywordsLists(text) ?? throw new InvalidOperationException("The text can't be read as permissions.");

    public void Apply(JsonObject root)
    {
        AddTo(root[PermsParser.PermsKey]);
        if (root[ConfigParser.FilesKey] is JsonArray files)
            foreach (JsonNode? file in files)
                AddTo((file as JsonObject)?[PermsParser.PermsKey]);
    }

    /// <summary>Copies the lists of the block, if it is one (what isn't a block is for the parser to report).</summary>
    private static void AddTo(JsonNode? perms)
    {
        if (perms is not JsonObject block || PermsParser.KeywordsKeys.Any(block.ContainsKey))
            return;
        foreach ((string config, string keywords) in PermsParser.ConfigKeys.Zip(PermsParser.KeywordsKeys))
            if (block.TryGetPropertyValue(config, out JsonNode? list))
                block[keywords] = list?.DeepClone();
    }
}
