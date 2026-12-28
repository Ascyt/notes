using System.Text.Json.Nodes;
using Notes.Features.Configuration;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Components.OptionChanges;

/// <summary>
/// Changes of options that are made together: pins and redirects, in the configurations of directories and in the user's own preferences.
/// Nothing is written before <see cref="OptionWriter.Write"/>. Whoever makes it holds the locks of the configurations.
/// </summary>
/// <remarks>What changes a configuration returns false where that can't be edited: it isn't valid, or doesn't have what is to be changed.</remarks>
public sealed class OptionEdit(FolderConfigStore configs, FolderConfigChanges configChanges)
{
    private readonly Dictionary<string, string> _configurations = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string VirtualPath, Func<OptionsBlock, OptionsBlock> Change)> _own = [];

    /// <summary>The new text of each configuration that changes, by its directory (physical).</summary>
    public IReadOnlyDictionary<string, string> Configurations => _configurations;

    /// <summary>What changes in the user's own options, by the path they are for, in this order.</summary>
    public IReadOnlyList<(string VirtualPath, Func<OptionsBlock, OptionsBlock> Change)> Own => _own;

    /// <param name="file">The name of the file, or null for the directory itself.</param>
    public bool SetPinned(string directory, string? file, bool pinned)
        => ChangeConfiguration(directory, text => ConfigText.SetOption(text, file, OptionSettings.Pinned, pinned ? "true" : null));

    /// <param name="shortName">As the configuration has it.</param>
    public bool SetRedirectPinned(string directory, string shortName, bool pinned)
        => ChangeConfiguration(directory, text => ConfigText.SetRedirectPinned(text, shortName, pinned));

    /// <summary>Adds the redirect, in place of one of its name (ignoring case).</summary>
    public bool AddRedirect(string directory, string shortName, Redirect redirect)
        => ChangeConfiguration(directory, text => ConfigText.SetRedirect(text, shortName, OptionsJson.TextOf(redirect),
            replaced: configs.Get(directory).Config?.Options.Redirects.Keys.FirstOrDefault(name => IsSameName(name, shortName))));

    /// <param name="shortName">As the configuration has it.</param>
    public bool RemoveRedirect(string directory, string shortName)
        => ChangeConfiguration(directory, text => ConfigText.RemoveRedirect(text, shortName));

    /// <param name="pinned">Null takes the user's own setting away.</param>
    public void SetOwnPin(string virtualPath, bool? pinned)
        => _own.Add((virtualPath, block =>
        {
            Dictionary<string, JsonNode?> settings = new(block.Settings, StringComparer.Ordinal);
            _ = settings.Remove(OptionSettings.Pinned);
            if (pinned is { } value)
                settings[OptionSettings.Pinned] = value;
            return block with { Settings = settings };
        }));

    /// <summary>Sets the user's own redirect in the directory, in place of one of its name (ignoring case).</summary>
    public void SetOwnRedirect(string virtualDirectory, string shortName, Redirect redirect)
        => ChangeOwnRedirects(virtualDirectory, redirects => redirects[shortName] = redirect);

    public void RemoveOwnRedirect(string virtualDirectory, string shortName)
        => ChangeOwnRedirects(virtualDirectory, redirects => redirects.Remove(shortName));

    /// <summary>Whether a block would have more redirects than it may, with those short names added to it.</summary>
    public static bool HasNoRoomFor(OptionsBlock? block, IEnumerable<string> shortNames)
        => (block?.Redirects.Keys ?? []).Union(shortNames, StringComparer.OrdinalIgnoreCase).Count() > RedirectTargets.MaxPerBlock;

    private void ChangeOwnRedirects(string virtualDirectory, Action<Dictionary<string, Redirect?>> change)
        => _own.Add((virtualDirectory, block =>
        {
            Dictionary<string, Redirect?> redirects = new(block.Redirects, StringComparer.OrdinalIgnoreCase);
            change(redirects);
            return block with { Redirects = redirects };
        }));

    private bool ChangeConfiguration(string directory, Func<string, string?> change)
    {
        // (One that isn't valid closes the directory for most, and what is in it can't be told)
        if (configs.Get(directory).IsInvalid
            || change(_configurations.GetValueOrDefault(directory) ?? configChanges.TextOf(directory)) is not { } changed)
            return false;
        _configurations[directory] = changed;
        return true;
    }

    private static bool IsSameName(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
