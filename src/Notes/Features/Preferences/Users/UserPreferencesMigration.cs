using System.Text.Json;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Preferences.Options;
using Semver;

namespace Notes.Features.Preferences.Users;

/// <summary>
/// Brings the text of a user's <c>preferences.json</c> up to the current version of its format (<see cref="UserPreferencesParser.CurrentVersion"/>).
/// 2.0.0 renamed <c>displayName</c> to <c>title</c>; 3.0.0 took that back for the <c>profile</c>, whose <c>displayName</c> is the user's. So what is
/// older than 2.0.0 already has the profile right, and only the options are renamed. 3.3.0 renamed the option <c>newFolderName</c> to
/// <c>newDirectoryName</c>.
/// </summary>
public static class UserPreferencesMigration
{
    private static readonly SemVersion OptionsRenamed = new(2, 0, 0);
    private static readonly SemVersion ProfileRenamedBack = new(3, 0, 0);
    private static readonly SemVersion NewDirectoryNameRenamed = new(3, 3, 0);
    private static readonly JsonDocumentOptions DocumentOptions = new() { CommentHandling = JsonCommentHandling.Skip };

    /// <summary>The text up to date, with its comments, or as it is if there is nothing to do or it can't be read (which the parser reports).</summary>
    public static string Migrate(string text)
    {
        if (VersionOf(text) is not { } version || version.ComparePrecedenceTo(UserPreferencesParser.CurrentVersion) >= 0)
            return text;
        string? renamed = version.ComparePrecedenceTo(OptionsRenamed) < 0
            ? ConfigText.RenameProperties(text, OptionSettings.Title, IsOldNameInOptions)
            : version.ComparePrecedenceTo(ProfileRenamedBack) < 0
                ? ConfigText.RenameProperties(text, UserPreferencesParser.DisplayNameKey, IsTitleOfProfile)
                : text;
        if (renamed is not null && version.ComparePrecedenceTo(NewDirectoryNameRenamed) < 0)
            renamed = ConfigText.RenameProperties(renamed, OptionSettings.NewDirectoryName, IsNewFolderNameInOptions);
        return renamed is not null
            ? ConfigText.SetVersion(renamed, UserPreferencesParser.CurrentVersion) ?? text
            : text;
    }

    private static bool IsOldNameInOptions(IReadOnlyList<string> path)
        => IsInOptions(path) && RenameDisplayNameToTitle.IsOldNameInBlock(path, 3);

    private static bool IsNewFolderNameInOptions(IReadOnlyList<string> path)
        => IsInOptions(path) && RenameNewFolderName.IsOldNameInBlock(path, 3);

    private static bool IsInOptions(IReadOnlyList<string> path)
        => path.Count > 3 && path[0] == UserPreferencesParser.EntriesKey && path[1] == ConfigText.ArrayItem
            && path[2] == UserPreferencesParser.OptionsKey;

    private static bool IsTitleOfProfile(IReadOnlyList<string> path)
        => path.Count == 2 && path[0] == UserPreferencesParser.ProfileKey && path[1] == OptionSettings.Title;

    private static SemVersion? VersionOf(string text)
    {
        if (text.Length > UserPreferencesParser.MaxLength)
            return null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(text, DocumentOptions);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(UserPreferencesParser.VersionKey, out JsonElement element)
                && element.ValueKind == JsonValueKind.String && ConfigVersions.TryParse(element.GetString(), out SemVersion? version)
                    ? version : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
