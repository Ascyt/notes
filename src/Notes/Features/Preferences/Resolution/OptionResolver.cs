using System.Text.Json.Nodes;
using Notes.Features.Bridges;
using Notes.Features.Configuration;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Users;

namespace Notes.Features.Preferences.Resolution;

// Which layer decides an option is specified in docs/preferences/layers.md. Keep the two in step.

/// <summary>The options of a URL (<see cref="AddressOptions"/>), and the entry whose page they are for.</summary>
/// <param name="VirtualPath">The page's entry, as <see cref="EntryLocations.ToVirtualPath"/> writes it.</param>
public sealed record AddressBlock(string VirtualPath, OptionsBlock Block);

/// <summary>
/// Decides the options of an entry from the layers the server knows: forced options, the address, the user's preferences, the options of the
/// configuration and the defaults, in that order (docs/preferences/layers.md). Local preferences are the browser's: the page applies them
/// itself where the layer that decided comes after them (<see cref="ResolvedSetting.Source"/>). Reads nothing from disk but the configurations
/// of the folders on the way, which the request has read anyway (<see cref="FolderConfigStore.Get"/>).
/// </summary>
public sealed class OptionResolver(EntryLocations locations, FolderConfigStore configs)
{
    /// <summary>One block of each place on the way from the entry to the root, the most specific first.</summary>
    private sealed record Step(string VirtualPath, string? ConfigDirectory, OptionsBlock? Forced, OptionsBlock? Options);

    /// <summary>The options of the entry (physical path; need not exist).</summary>
    /// <param name="user">The preferences of the user the options are for; null for someone who isn't logged in.</param>
    /// <param name="address">The options of the page's address, which apply to its entry and what is in it; null for none.</param>
    public ResolvedOptions Resolve(string physicalPath, bool isDirectory, UserPreferences? user, AddressBlock? address = null)
    {
        List<Step> steps = StepsOf(physicalPath, isDirectory);
        Dictionary<string, ResolvedSetting> settings = new(StringComparer.Ordinal);
        foreach (OptionSetting setting in OptionSettings.All)
            settings[setting.Name] = Decide(setting, steps, user, address);
        return new ResolvedOptions(settings);
    }

    /// <summary>One setting of the entry, decided as <see cref="Resolve"/> does, without deciding the others.</summary>
    public ResolvedSetting ResolveOne(string physicalPath, bool isDirectory, string setting, UserPreferences? user, AddressBlock? address = null)
        => Decide(OptionSettings.Find(setting) ?? throw new ArgumentException($"Unknown setting {setting}.", nameof(setting)),
            StepsOf(physicalPath, isDirectory), user, address);

    /// <summary>
    /// Only the options of the entry itself (<see cref="OptionKind.EntryOnly"/>: its title, whether it is pinned), which need nothing
    /// but its own blocks: what a listing asks of each of its entries. The address can't set them.
    /// </summary>
    public EntryOnlyOptions ResolveEntryOnly(string physicalPath, bool isDirectory, UserPreferences? user)
    {
        List<Step> steps = StepsOf(physicalPath, isDirectory, ownOnly: true);
        ResolvedSetting title = Decide(OptionSettings.Find(OptionSettings.Title)!, steps, user, address: null);
        ResolvedSetting pinned = Decide(OptionSettings.Find(OptionSettings.Pinned)!, steps, user, address: null);
        return new EntryOnlyOptions(title.Value?.GetValue<string>(), pinned.Value?.GetValue<bool>() == true);
    }

    /// <summary>Whether the entry itself is pinned, and by which layers.</summary>
    public EntryPin PinOf(string physicalPath, bool isDirectory, UserPreferences? user)
    {
        Step own = StepsOf(physicalPath, isDirectory, ownOnly: true)[0];
        ResolvedSetting pinned = Decide(OptionSettings.Find(OptionSettings.Pinned)!, [own], user, address: null);
        return new EntryPin(pinned.Value?.GetValue<bool>() == true, pinned.Source == OptionSource.Forced, PinIn(own.Options) == true,
            PinIn(user?.OptionsOf(own.VirtualPath)));

        static bool? PinIn(OptionsBlock? block)
            => block is not null && block.TryGet(OptionSettings.Pinned, out JsonNode? value) ? value?.GetValue<bool>() == true : null;
    }

    /// <summary>
    /// What the forced options of the entry say about each setting they set (and only those), for checking the options of an address against.
    /// </summary>
    public IReadOnlyDictionary<string, JsonNode?> ForcedOf(string physicalPath, bool isDirectory)
    {
        List<Step> steps = StepsOf(physicalPath, isDirectory);
        Dictionary<string, JsonNode?> forced = new(StringComparer.Ordinal);
        foreach (OptionSetting setting in OptionSettings.All)
            if (FirstSetting(setting, steps.Select(step => step.Forced)) is ({ } value, _))
                forced[setting.Name] = value.Value;
        return forced;
    }

    /// <summary>
    /// The virtual paths that are looked at for the entry, the most specific first (the entry, then each folder up to the root), for the page,
    /// which walks the local preferences along the same way.
    /// </summary>
    public IReadOnlyList<string> PathsOf(string physicalPath, bool isDirectory)
        => [.. StepsOf(physicalPath, isDirectory).Select(step => step.VirtualPath)];

    /// <summary>
    /// The redirects of the directory (physical path), name by name, from its own blocks only (they are about what is in it): forced
    /// options, the user's preferences, then the options. A short name set to null takes away the short name of the layers after it.
    /// </summary>
    public IReadOnlyDictionary<string, ResolvedRedirect> RedirectsOf(string physicalDirectory, UserPreferences? user)
    {
        Dictionary<string, ResolvedRedirect> redirects = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> decided = new(StringComparer.OrdinalIgnoreCase);
        foreach ((OptionSource source, OptionsBlock? block) in RedirectLayersOf(physicalDirectory, user))
            foreach ((string shortName, Redirect? redirect) in block?.Redirects ?? new Dictionary<string, Redirect?>())
                if (decided.Add(shortName) && redirect is not null)
                    redirects[shortName] = new ResolvedRedirect(shortName, redirect, source);
        return redirects;
    }

    /// <summary>
    /// Every short name that some layer of the directory (physical path) has a redirect for, also one a layer before it takes away: a new entry
    /// may take none of them (docs/preferences/redirects.md, Redirects and names), as for someone else the redirect still counts.
    /// </summary>
    public IReadOnlySet<string> ShortNamesOf(string physicalDirectory, UserPreferences? user)
        => RedirectLayersOf(physicalDirectory, user)
            .SelectMany(layer => layer.Block?.Redirects.Where(redirect => redirect.Value is not null).Select(redirect => redirect.Key) ?? [])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The blocks of the directory's own that may have redirects, in the order they decide.</summary>
    private (OptionSource Source, OptionsBlock? Block)[] RedirectLayersOf(string physicalDirectory, UserPreferences? user)
    {
        FolderConfig? config = configs.Get(physicalDirectory).Config;
        string virtualPath = locations.ToVirtualPath(physicalDirectory);
        return
        [
            (OptionSource.Forced, config?.ForcedOptions),
            (OptionSource.User, user?.OptionsOf(virtualPath)),
            (OptionSource.Options, config?.Options)
        ];
    }

    /// <summary>
    /// The setting decided by the first layer that sets it. Within a layer, the first block on the way to the root decides, and a block with
    /// <c>inherit: false</c> is the last one looked at; an option of the entry only is looked for in the entry's own block alone.
    /// </summary>
    private static ResolvedSetting Decide(OptionSetting setting, List<Step> steps, UserPreferences? user, AddressBlock? address)
    {
        IEnumerable<Step> along = setting.Kind == OptionKind.EntryOnly ? steps.Take(1) : steps;
        List<Step> walked = [.. along];

        // Each layer, in the order they come (the local preferences are left to the page)
        if (FirstSetting(setting, walked.Select(step => step.Forced)) is ({ } forced, int forcedAt))
            return Resolved(setting, forced.Value, OptionSource.Forced, walked[forcedAt].ConfigDirectory);
        if (setting.InAddress && address is not null && walked.Any(step => IsSame(step.VirtualPath, address.VirtualPath))
            && address.Block.TryGet(setting.Name, out JsonNode? fromAddress))
            return Resolved(setting, fromAddress, OptionSource.Address, null);
        if (user is not null && FirstSetting(setting, walked.Select(step => user.OptionsOf(step.VirtualPath))) is ({ } own, _))
            return Resolved(setting, own.Value, OptionSource.User, null);
        if (FirstSetting(setting, walked.Select(step => step.Options)) is ({ } option, int optionAt))
            return Resolved(setting, option.Value, OptionSource.Options, walked[optionAt].ConfigDirectory);
        return new ResolvedSetting(setting.Name, setting.Default?.DeepClone(), OptionSource.Default, Automatic: true);
    }

    /// <summary>The value the layer set (null for automatic, which gives the default), or the default where it set nothing.</summary>
    private static ResolvedSetting Resolved(OptionSetting setting, JsonNode? value, OptionSource source, string? configDirectory)
        => value is null
            ? new ResolvedSetting(setting.Name, setting.Default?.DeepClone(), source, Automatic: true, configDirectory)
            : new ResolvedSetting(setting.Name, value.DeepClone(), source, Automatic: false, configDirectory);

    /// <summary>
    /// The value the first of the blocks sets (wrapped, so that null is "set to automatic"), with the index of its block; null if none sets it
    /// before one with <c>inherit: false</c> ends the walk.
    /// </summary>
    private static (Wrapped Value, int At)? FirstSetting(OptionSetting setting, IEnumerable<OptionsBlock?> blocks)
    {
        int index = 0;
        foreach (OptionsBlock? block in blocks)
        {
            if (block is not null)
            {
                if (block.TryGet(setting.Name, out JsonNode? value))
                    return (new Wrapped(value), index);
                if (!block.Inherit)
                    return null;
            }
            index++;
        }

        return null;
    }

    private sealed record Wrapped(JsonNode? Value);

    /// <summary>
    /// The way from the entry to the root: first the entry's own blocks (a file's entry in its folder's configuration, a directory's own
    /// configuration), then each folder above it, across the bridges. A folder whose configuration isn't valid adds no blocks.
    /// </summary>
    /// <param name="ownOnly">Only the entry's own blocks, for the options of the entry only.</param>
    private List<Step> StepsOf(string physicalPath, bool isDirectory, bool ownOnly = false)
    {
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(physicalPath));
        List<Step> steps = [];
        string? folder = path;
        if (!isDirectory)
        {
            folder = locations.ParentOf(path);
            FileEntry? entry = folder is null ? null : configs.Get(folder).Config?.FindFile(Path.GetFileName(path));
            // (Its configuration is the file's own entry, which its own editor shows)
            string virtualPath = locations.ToVirtualPath(path);
            steps.Add(new Step(virtualPath, virtualPath, entry?.ForcedOptions, entry?.Options));
            if (ownOnly)
                return steps;
        }

        while (folder is not null)
        {
            FolderConfig? config = configs.Get(folder).Config;
            string folderPath = locations.ToVirtualPath(folder);
            steps.Add(new Step(folderPath, folderPath, config?.ForcedOptions, config?.Options));
            folder = ownOnly ? null : locations.ParentOf(folder);
        }

        return steps;
    }

    private static bool IsSame(string virtualPath, string other) => string.Equals(virtualPath, other, StringComparison.OrdinalIgnoreCase);
}
