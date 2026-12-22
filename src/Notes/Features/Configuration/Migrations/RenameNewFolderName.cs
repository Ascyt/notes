using System.Text.Json.Nodes;
using Notes.Features.Preferences.Options;
using Semver;

namespace Notes.Features.Configuration.Migrations;

/// <summary>
/// 2.4.0: the option <c>newFolderName</c> is called <c>newDirectoryName</c>, in <c>options</c> and <c>forcedOptions</c> (the directory's and each
/// file's). Done on the text, so the file's comments stay.
/// </summary>
public sealed class RenameNewFolderName : ITextConfigMigration
{
    private const string OldName = "newFolderName";

    public SemVersion Version => new(2, 4, 0);
    public string Description => "\"newFolderName\" is renamed to \"newDirectoryName\" in options and forcedOptions";

    public string ApplyToText(string text)
        => ConfigText.RenameProperties(text, OptionSettings.NewDirectoryName, IsRenamed)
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
        // A file's entry has the same blocks as the directory
        int block = path.Count > 2 && path[0] == ConfigParser.FilesKey && path[1] == ConfigText.ArrayItem ? 2 : 0;
        return path[block] is ConfigParser.OptionsKey or ConfigParser.ForcedOptionsKey && IsOldNameInBlock(path, block + 1);
    }

    /// <summary>
    /// Whether the path leads to the <c>newFolderName</c> of the block of options that starts at <paramref name="start"/> (a redirect's short name
    /// may be that too, and stays). The same for a user's preferences.
    /// </summary>
    internal static bool IsOldNameInBlock(IReadOnlyList<string> path, int start)
        => path.Count == start + 1 && path[start] == OldName;

    private static void RenameInBlocksOf(JsonObject parent)
    {
        foreach (string key in new[] { ConfigParser.OptionsKey, ConfigParser.ForcedOptionsKey })
        {
            if (parent[key] is not JsonObject options || options.IndexOf(OldName) is not (>= 0 and int index))
                continue;
            // The option stays where it is among the others
            JsonNode? value = options[OldName];
            options.RemoveAt(index);
            options.Insert(index, OptionSettings.NewDirectoryName, value);
        }
    }
}
