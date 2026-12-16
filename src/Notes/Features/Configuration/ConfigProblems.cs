using System.Text.Json;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Helpers;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Configuration;

/// <summary>
/// What was found wrong so far in the text of a <c>.config.json</c> (<see cref="ConfigParser"/>) or <c>.perms.json</c>
/// (<see cref="Permissions.PermsParser"/>), and the checks the two have in common.
/// </summary>
internal sealed class ConfigProblems(ConfigTexts? texts) : List<string>
{
    public ConfigTexts Texts { get; } = texts ?? ConfigTexts.Default;

    public JsonDocument? Open(string text)
        => StrictJson.Open(text, ConfigParser.MaxLength, Texts, this);

    /// <summary>See <see cref="StrictJson.ReadObject"/>.</summary>
    public Dictionary<string, JsonElement>? ReadObject(JsonElement element, string path, string[] allowed, string[] required)
        => StrictJson.ReadObject(element, path, allowed, required, Texts, this);

    /// <summary>
    /// The version only has to be spelled right here: that it is the current one is for <see cref="ConfigMigrator"/> to see to, before the
    /// text is read.
    /// </summary>
    public void CheckVersion(Dictionary<string, JsonElement> root)
    {
        if (root.TryGetValue(ConfigParser.VersionKey, out JsonElement version) && (version.ValueKind != JsonValueKind.String
            || !ConfigVersions.TryParse(version.GetString(), out _)))
            Add(Texts.NotAVersion(ConfigParser.VersionKey));
    }

    /// <summary>
    /// The entries of <c>files</c>, each with where it is and its name, which is null (and reported) if it isn't right or is there twice.
    /// </summary>
    /// <param name="existingFiles">If given, every entry must be one of them.</param>
    public List<(string Path, string? Name, Dictionary<string, JsonElement> Properties)> ReadFiles(JsonElement files, string[] allowed,
        string[] required, IReadOnlySet<string>? existingFiles)
    {
        List<(string, string?, Dictionary<string, JsonElement>)> entries = [];
        if (files.ValueKind != JsonValueKind.Array)
        {
            Add(Texts.NotAnArray(ConfigParser.FilesKey));
            return entries;
        }

        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        int index = 0;
        foreach (JsonElement element in files.EnumerateArray())
        {
            string path = $"{ConfigParser.FilesKey}[{index++}]";
            if (ReadObject(element, path, allowed, required) is { } properties)
                entries.Add((path, ParseName(properties[ConfigParser.NameKey], $"{path}.{ConfigParser.NameKey}", names, existingFiles), properties));
        }
        return entries;
    }

    private string? ParseName(JsonElement element, string path, HashSet<string> names, IReadOnlySet<string>? existingFiles)
    {
        if (element.ValueKind != JsonValueKind.String || element.GetString() is not { } name)
            Add(Texts.NotAString(path));
        else if (!PathService.IsValid(name))
            Add(Texts.NotAFileName(path, name));
        else if (!names.Add(name))
            Add(Texts.FileTwice(path, name));
        else if (existingFiles is not null && !existingFiles.Contains(name))
            Add(Texts.NoSuchFile(path, name));
        else
            return name;
        return null;
    }
}
