using System.Security.Claims;
using System.Text.Json.Nodes;
using Notes.Features.Configuration;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;
using Notes.Features.Preferences.Users;

namespace Notes.Features.Components.Pinning;

/// <summary>
/// Writes pins into the user's preferences or into the configurations of the entries, no more than is needed (docs/preferences/listing.md,
/// Pinned). Who may do it is checked by <see cref="SelectionPinner"/>, which also holds the locks of the configurations.
/// </summary>
public sealed class PinWriter(UserPreferencesStore preferences, FolderConfigStore configs, FolderConfigChanges configChanges, PinTexts texts)
{
    /// <summary>Returns why nothing was saved, or null once it is.</summary>
    public string? ForMe(string userId, bool pins, IReadOnlyList<(string VirtualPath, EntryPin Pin)> entries)
        // What is so for everyone needs nothing of the user's own
        => SetOwn(userId, entries.Select(entry => (entry.VirtualPath, entry.Pin.IsPinnedForEveryone == pins ? null : (bool?)pins)));

    /// <inheritdoc cref="ForMe"/>
    public string? ForEveryone(ClaimsPrincipal user, string userId, bool pins,
        IReadOnlyList<(string VirtualPath, PinnableEntry Entry, EntryPin Pin)> entries)
    {
        // The new text of each configuration, checked before the first is written
        Dictionary<string, string> newTexts = new(StringComparer.OrdinalIgnoreCase);
        foreach ((_, PinnableEntry entry, EntryPin pin) in entries.Where(entry => entry.Pin.IsPinnedForEveryone != pins))
        {
            string folder = entry.IsDirectory ? entry.PhysicalPath : Path.GetDirectoryName(entry.PhysicalPath)!;
            if (configs.Get(folder).IsInvalid
                || ConfigText.SetOption(newTexts.GetValueOrDefault(folder) ?? configChanges.TextOf(folder),
                    entry.IsDirectory ? null : Path.GetFileName(entry.PhysicalPath), OptionSettings.Pinned, pins ? "true" : null) is not { } changed)
                return texts.ConfigurationInvalid;
            newTexts[folder] = changed;
        }
        if (newTexts.Values.Any(text => !ConfigParser.ParseFolder(text, existingFiles: null).IsValid))
            return texts.ConfigurationInvalid;

        // The user's own that says otherwise goes, so that they see what they did
        IEnumerable<(string, bool?)> otherwise = entries.Where(entry => entry.Pin.IsPinnedByUser == !pins).Select(entry => (entry.VirtualPath, (bool?)null));
        if (SetOwn(userId, otherwise) is { } problem)
            return problem;
        foreach ((string folder, string text) in newTexts)
            configChanges.Write(user, folder, text);
        return null;
    }

    /// <summary>Sets the user's own pin of each path, or takes it away for null.</summary>
    private string? SetOwn(string userId, IEnumerable<(string VirtualPath, bool? Pinned)> pins)
    {
        List<(string VirtualPath, bool? Pinned)> all = [.. pins];
        if (all.Count == 0)
            return null;
        IReadOnlyList<string> problems = preferences.Change(userId, own => all.Aggregate(own, (changed, pin) =>
        {
            OptionsBlock block = changed.OptionsOf(pin.VirtualPath) ?? OptionsBlock.Empty;
            Dictionary<string, JsonNode?> settings = new(block.Settings, StringComparer.Ordinal);
            _ = settings.Remove(OptionSettings.Pinned);
            if (pin.Pinned is { } pinned)
                settings[OptionSettings.Pinned] = pinned;
            return UserPreferencesText.WithEntry(changed, pin.VirtualPath, block with { Settings = settings });
        }));
        return problems.Count > 0 ? string.Join("\n", problems) : null;
    }
}
