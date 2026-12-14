namespace Notes.Features.RecentlyOpened;

/// <summary>
/// What the user recently opened further down in the directory, as the last part of its listing (docs/preferences/listing.md, Recently opened).
/// The page gets the entries over its live connection (<see cref="RecentlyOpenedLiveUpdates"/>); until then, and where there are none, the part
/// is hidden.
/// </summary>
public sealed class _RecentlyOpened
{
    /// <summary>The script, by its path in the library (see <see cref="Components.Assets.ComponentAssets"/>).</summary>
    public const string Script = "Features/RecentlyOpened/_RecentlyOpened.js";

    /// <summary>How many entries are shown at most.</summary>
    public required int MaxEntries { get; init; }

    /// <summary>Whether the entries of the listing have a box to select them: these have none, but stay in line with them.</summary>
    public bool KeepsSpaceOfCheckbox { get; init; }
}
