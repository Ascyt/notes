using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Configuration;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Users;

namespace Notes.Features.Components.OptionChanges;

/// <summary>What came of writing an <see cref="OptionEdit"/>.</summary>
/// <param name="Problem">Why nothing was written, or null once all of it is.</param>
/// <param name="Undo">Puts everything back as it was, for whoever does something else with it that fails.</param>
public sealed record OptionWriteResult(string? Problem, Action Undo);

/// <summary>Writes an <see cref="OptionEdit"/>: all of it, or nothing.</summary>
public sealed class OptionWriter(FolderConfigStore configs, FolderConfigChanges configChanges, UserPreferencesStore preferences,
    ILogger<OptionWriter> logger)
{
    public OptionEdit NewEdit() => new(configs, configChanges);

    /// <param name="configurationInvalid">The problem where a configuration would not be valid any more.</param>
    /// <exception cref="IOException">If a configuration can't be written; what was written before it is undone.</exception>
    /// <exception cref="UnauthorizedAccessException">As the other.</exception>
    public OptionWriteResult Write(ClaimsPrincipal user, OptionEdit edit, string configurationInvalid)
    {
        // All of it is checked before the first is written: an invalid configuration would close its directory for most
        if (edit.Configurations.Values.Any(text => !ConfigParser.ParseFolder(text, existingFiles: null).IsValid))
            return new OptionWriteResult(configurationInvalid, () => { });

        List<Action> undoing = [];
        void Undo()
        {
            // The last first; one that fails keeps none of the others from being undone
            foreach (Action undo in Enumerable.Reverse(undoing))
                try
                {
                    undo();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    logger.LogError(e, "A changed configuration could not be put back as it was");
                }
            undoing.Clear();
        }

        if (edit.Own.Count > 0 && WriteOwn(UserClaims.IdOf(user)!, edit.Own, undoing) is { } problem)
            return new OptionWriteResult(problem, () => { });
        try
        {
            foreach ((string directory, string text) in edit.Configurations)
            {
                string before = configChanges.TextOf(directory);
                configChanges.Write(user, directory, text);
                undoing.Add(() => configChanges.Write(user, directory, before));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Undo();
            throw;
        }
        return new OptionWriteResult(null, Undo);
    }

    private string? WriteOwn(string userId, IReadOnlyList<(string VirtualPath, Func<OptionsBlock, OptionsBlock> Change)> changes, List<Action> undoing)
    {
        // Only what is changed is put back, as the user may change something else meanwhile
        List<(string VirtualPath, OptionsBlock Block)> before = [];
        IReadOnlyList<string> problems = preferences.Change(userId, own =>
        {
            before = [.. changes.Select(change => change.VirtualPath).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(path => (path, own.OptionsOf(path) ?? OptionsBlock.Empty))];
            return changes.Aggregate(own, (changed, change)
                => UserPreferencesText.WithEntry(changed, change.VirtualPath, change.Change(changed.OptionsOf(change.VirtualPath) ?? OptionsBlock.Empty)));
        });
        if (problems.Count > 0)
            return string.Join("\n", problems);
        undoing.Add(() => _ = preferences.Change(userId,
            own => before.Aggregate(own, (changed, path) => UserPreferencesText.WithEntry(changed, path.VirtualPath, path.Block))));
        return null;
    }
}
