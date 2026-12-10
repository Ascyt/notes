using System.Text.Json.Nodes;
using Semver;

namespace Notes.Features.Configuration.Migrations;

/// <summary>
/// 1.8.0: options come in (docs/preferences.md), which every folder's configuration has as <c>"options": {}</c> and
/// <c>"forcedOptions": {}</c>, with their comments, as a new configuration has them. Done on the text, so the file's comments stay.
/// </summary>
public sealed class AddNoOptions : ITextConfigMigration
{
    public SemVersion Version => new(1, 8, 0);
    public string Description => "\"options\": {} and \"forcedOptions\": {} are added before files";

    public string ApplyToText(string text)
        => ConfigText.AddNoOptions(text) ?? throw new InvalidOperationException("The text can't be read as a configuration.");

    public void Apply(JsonObject root)
    {
        // Where the text version puts them: before files (without the comments, which an object can't hold)
        foreach (string key in new[] { ConfigParser.OptionsKey, ConfigParser.ForcedOptionsKey })
            if (!root.ContainsKey(key) && root.IndexOf(ConfigParser.FilesKey) is >= 0 and var files)
                root.Insert(files, key, new JsonObject());
    }
}
