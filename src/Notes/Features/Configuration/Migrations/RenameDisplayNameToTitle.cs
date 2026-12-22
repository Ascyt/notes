using System.Text.Json.Nodes;
using Notes.Features.Preferences.Options;
using Semver;

namespace Notes.Features.Configuration.Migrations;

/// <summary>
/// 2.0.0: the option <c>displayName</c> is called <c>title</c>, in <c>options</c> and <c>forcedOptions</c> (the folder's and each file's) and in
/// their <c>redirects</c>. Done on the text, so the file's comments stay.
/// </summary>
public sealed class RenameDisplayNameToTitle : ITextConfigMigration
{
    private const string OldName = "displayName";
    private const string NewName = "title";

    public SemVersion Version => new(2, 0, 0);
    public string Description => "\"displayName\" is renamed to \"title\" in options, forcedOptions and their redirects";

    public string ApplyToText(string text)
        => ConfigText.RenameProperties(text, NewName, IsRenamed)
            ?? throw new InvalidOperationException("The text can't be read as a configuration.");

    public void Apply(JsonObject root)
    {
        RenameInBlocksOf(root);
        foreach (JsonNode? file in root[ConfigParser.FilesKey] as JsonArray ?? [])
            if (file is JsonObject entry)
                RenameInBlocksOf(entry);
    }

    private static bool IsRenamed(IReadOnlyList<string> path)
    {
        // A file's entry has the same blocks as the folder
        int block = path.Count > 2 && path[0] == ConfigParser.FilesKey && path[1] == ConfigText.ArrayItem ? 2 : 0;
        return path[block] is ConfigParser.OptionsKey or ConfigParser.ForcedOptionsKey && IsOldNameInBlock(path, block + 1);
    }

    /// <summary>
    /// Whether the path leads to a <c>displayName</c> of the block of options that starts at <paramref name="start"/>: its own, or that of one of its
    /// redirects (a redirect's short name may be <c>displayName</c> too, and stays). The same for a user's preferences.
    /// </summary>
    internal static bool IsOldNameInBlock(IReadOnlyList<string> path, int start)
        => path[^1] == OldName && (path.Count == start + 1 || (path.Count == start + 3 && path[start] == OptionSettings.Redirects));

    private static void RenameInBlocksOf(JsonObject parent)
    {
        foreach (string key in new[] { ConfigParser.OptionsKey, ConfigParser.ForcedOptionsKey })
        {
            if (parent[key] is not JsonObject options)
                continue;
            Rename(options);
            foreach ((_, JsonNode? redirect) in options[OptionSettings.Redirects] as JsonObject ?? [])
                if (redirect is JsonObject properties)
                    Rename(properties);
        }
    }

    // The property stays where it is among the others
    private static void Rename(JsonObject properties)
    {
        int index = properties.IndexOf(OldName);
        if (index < 0)
            return;
        JsonNode? value = properties[OldName];
        properties.RemoveAt(index);
        properties.Insert(index, NewName, value);
    }
}
