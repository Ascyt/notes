using System.Text.Json.Nodes;
using Notes.Features.Permissions;
using Semver;

namespace Notes.Features.Configuration.Migrations;

/// <summary>
/// 1.7.0: <c>listedAllow</c> and <c>listedDeny</c> come in. Every <c>perms</c> block (the folder's and each file's) gets
/// <c>"listedAllow": ["l"]</c>, as a new one has it, so that everything stays listed as it was. Done on the text, so the file's comments stay.
/// </summary>
public sealed class AddDefaultListed : ITextConfigMigration
{
    public SemVersion Version => new(1, 7, 0);
    public string Description => "\"listedAllow\": [\"l\"] is added to every perms block";

    public string ApplyToText(string text)
        => ConfigText.AddDefaultListed(text) ?? throw new InvalidOperationException("The text can't be read as a configuration.");

    public void Apply(JsonObject root)
    {
        AddTo(root[PermsParser.PermsKey]);
        if (root[ConfigParser.FilesKey] is JsonArray files)
            foreach (JsonNode? file in files)
                AddTo((file as JsonObject)?[PermsParser.PermsKey]);
    }

    /// <summary>Adds the list to the block, if it is one and has no listed list yet (what isn't a block is for the parser to report).</summary>
    private static void AddTo(JsonNode? perms)
    {
        if (perms is JsonObject block && !block.ContainsKey(PermsParser.ListedAllowKey) && !block.ContainsKey(PermsParser.ListedDenyKey))
            block[PermsParser.ListedAllowKey] = new JsonArray("l");
    }
}
