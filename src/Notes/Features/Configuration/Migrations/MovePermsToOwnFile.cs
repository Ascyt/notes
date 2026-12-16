using System.Text.Json;
using System.Text.Json.Nodes;
using Notes.Features.Permissions;
using Semver;

namespace Notes.Features.Configuration.Migrations;

/// <summary>
/// 2.3.0: the permissions (<c>perms</c>, the folder's and each file's) move into a file of their own, <c>.perms.json</c>. Done on the text, so
/// the comments of both stay.
/// </summary>
public sealed class MovePermsToOwnFile : ISplittingConfigMigration
{
    /// <summary>The format of the <c>.perms.json</c> it makes, which later versions bring up to date as any other.</summary>
    private static readonly SemVersion PermsVersion = new(1, 0, 0);

    public SemVersion Version => new(2, 3, 0);
    public string Description => "\"perms\" moves into .perms.json";

    public string SplitOffPerms(string text)
        => ConfigText.SplitOffPerms(text, PermsVersion) ?? throw new InvalidOperationException("The text can't be read as a configuration.");

    public string ApplyToText(string text)
    {
        if (ConfigText.RemovePerms(text) is { } withoutPerms)
            return withoutPerms;

        // Where a comment is in the way of taking them out of the text, the comments go
        if (JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip }) is not JsonObject root)
            throw new InvalidOperationException("The text can't be read as a configuration.");
        Apply(root);
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }

    public void Apply(JsonObject root)
    {
        _ = root.Remove(PermsParser.PermsKey);
        foreach (JsonNode? file in root[ConfigParser.FilesKey] as JsonArray ?? [])
            if (file is JsonObject entry)
                _ = entry.Remove(PermsParser.PermsKey);
    }
}
