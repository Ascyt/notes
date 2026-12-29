using Notes.Features.Bridges;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;

namespace Notes.Features.Preferences.OnPage;

/// <summary>
/// The options that the page of a request applies itself (<see cref="_PageOptions"/>): those of the entry it shows, or of the root for every
/// other page (About, an error, an entry that isn't shown, whose options would tell of it).
/// </summary>
public sealed class PageOptionsReader(EntryOptions options, OptionResolver resolver, EntryLocations locations, OptionTexts texts)
{
    /// <summary>Where the request keeps the entry its page shows.</summary>
    private static readonly object EntryKey = new();

    private sealed record ShownEntry(string PhysicalPath, bool IsDirectory);

    /// <summary>Says that the page shows the entry (physical path), which the user may: its options are the page's.</summary>
    public static void SetEntry(HttpContext context, string physicalPath, bool isDirectory)
        => context.Items[EntryKey] = new ShownEntry(physicalPath, isDirectory);

    /// <summary>The options of the page of the request, for its user.</summary>
    public _PageOptions Of(HttpContext context)
    {
        ShownEntry entry = context.Items[EntryKey] as ShownEntry ?? new ShownEntry(locations.Root.PhysicalPath, IsDirectory: true);
        ResolvedOptions resolved = options.For(context.User, entry.PhysicalPath, entry.IsDirectory);
        bool areEnabled = options.ArePreferencesEnabled(context.User);
        return new _PageOptions
        {
            Paths = [.. resolver.PathsOf(entry.PhysicalPath, entry.IsDirectory).Select(path => "/" + path)],
            Settings = [.. OptionSettings.All.Where(setting => setting.Locally)
                .Select(setting => SettingOf(setting, resolved[setting.Name], localCounts: areEnabled || setting.CountsWhileDisabled))]
        };
    }

    private PageSetting SettingOf(OptionSetting setting, ResolvedSetting applied, bool localCounts)
        => new(
            Name: setting.Name,
            Value: applied.Value?.DeepClone(),
            Automatic: applied.Automatic,
            DisabledReason: applied.Source switch
            {
                OptionSource.Forced => texts.SetByConfiguration,
                OptionSource.Address => texts.SetByAddress,
                _ => null
            },
            LocalCounts: localCounts,
            Default: setting.Default?.DeepClone(),
            Type: setting.TypeName,
            Choices: setting.Choices,
            Min: setting.Min,
            Max: setting.Max,
            Step: setting.Step);
}
