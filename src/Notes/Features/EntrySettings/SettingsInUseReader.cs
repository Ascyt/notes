using System.Security.Claims;
using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Preferences.Users;

namespace Notes.Features.EntrySettings;

/// <summary>
/// Tells which settings of an entry are in use. All from what is kept in memory anyway. A file with settings that isn't valid counts as one
/// that sets something, as there is something to look at.
/// </summary>
public sealed class SettingsInUseReader(FolderConfigStore configs, UserPreferencesStore preferences, EntryLocations locations)
{
    public SettingsInUse Of(ClaimsPrincipal user, string physicalPath, bool isDirectory)
    {
        string folder = isDirectory ? physicalPath : Path.GetDirectoryName(physicalPath)!;
        string? file = isDirectory ? null : Path.GetFileName(physicalPath);
        FolderConfigState state = configs.Get(folder);
        return new SettingsInUse(
            Permissions: state.PermsErrors.Count > 0 || (file is null ? state.Perms?.Perms : state.Perms?.FindFile(file)) is { SetsSomething: true },
            Configuration: state.IsInvalid || (file is null
                ? state.Config is { } config && (config.SetsSomething || config.Gitignore != configs.IsLeftOutOfHistory(folder))
                : state.Config?.FindFile(file) is { SetsSomething: true }),
            Keywords: state.HasKeywords(file),
            Preferences: HasPreferences(user, physicalPath));
    }

    private bool HasPreferences(ClaimsPrincipal user, string physicalPath)
    {
        if (user.FindFirst(Auth.UserClaims.UserId)?.Value is not { } userId)
            return false;
        // (Without valid ones, nothing can be said of the entry, but its page says what is wrong. Those that are disabled are as if they weren't set)
        return preferences.Get(userId).Preferences is not { } own || own.Counting.OptionsOf(locations.ToVirtualPath(physicalPath)) is { IsEmpty: false };
    }
}
