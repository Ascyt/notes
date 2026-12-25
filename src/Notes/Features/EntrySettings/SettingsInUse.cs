namespace Notes.Features.EntrySettings;

/// <summary>
/// Which settings of an entry have anything set, which the buttons that lead to them show (docs/usage/organizing.md, The settings of an entry).
/// Who may see a button is decided apart from this.
/// </summary>
public sealed record SettingsInUse(bool Permissions, bool Configuration, bool Keywords, bool Preferences)
{
    public static SettingsInUse None { get; } = new(false, false, false, false);
}
