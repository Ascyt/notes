using System.Text.Json.Serialization;
using Notes.Features.Helpers;
using Notes.Features.Preferences.Resolution;

namespace Notes.Features.Components.Selection;

/// <summary>What a user has selected, as the pages see it.</summary>
/// <param name="Version">Changes with every change of the selection, so a page can tell that it is showing an outdated one.</param>
/// <param name="Busy">Whether a copy or move of the selection is running.</param>
/// <param name="Paths">Virtual paths of the selected files and directories.</param>
/// <param name="DirectoryCount">How many of the <paramref name="Paths"/> are directories (the rest are files).</param>
/// <param name="CanDelete">Whether the user may delete (and so move away) every selected entry itself, as far as was known when it was selected.
/// Not what is inside a directory: that is up to the transfer.</param>
/// <param name="Work">While <paramref name="Busy"/>: how far the transfer got. Otherwise null.</param>
public sealed record SelectionSnapshot(long Version, bool Busy, IReadOnlyList<string> Paths, int DirectoryCount, bool CanDelete,
    WorkStatus? Work = null)
{
    public static SelectionSnapshot Empty { get; } = new(0, false, [], 0, true);

    public IReadOnlyList<SelectedRedirect> Redirects { get; init; } = [];

    public bool IsEmpty => Paths.Count + Redirects.Count == 0;
}

/// <summary>
/// An entry to select: its virtual path, whether it is a directory, and what was found out about its permissions when it was selected.
/// That is only for showing what can be done with the selection (and only about the entry itself, not what is inside it); whatever is done
/// with it checks everything again.
/// </summary>
public sealed record SelectionEntry(string Path, bool IsDirectory, bool CanDelete);

/// <summary>A redirect as a request names it: its short name, and the virtual path of the directory it is in ("" for the root).</summary>
public record RedirectName(string Directory, string ShortName)
{
    /// <summary>The path an entry of that name would have.</summary>
    [JsonIgnore]
    public string Path => Directory == "" ? ShortName : Directory + "/" + ShortName;
}

/// <summary>A selected redirect.</summary>
/// <param name="Source">
/// The layer it was from when it was selected. If another layer has the name by the time something is done with it, that isn't what the user
/// selected, and nothing is done.
/// </param>
public sealed record SelectedRedirect(string Directory, string ShortName, [property: JsonIgnore] OptionSource Source)
    : RedirectName(Directory, ShortName);

/// <summary>Everything a selection holds.</summary>
public sealed record SelectedItems(IReadOnlyList<SelectionEntry> Entries, IReadOnlyList<SelectedRedirect> Redirects)
{
    public static SelectedItems None { get; } = new([], []);
}

public enum TransferBeginOutcome
{
    Started,
    /// <summary>A transfer of this user's selection is already running (e.g. started in another tab).</summary>
    Busy,
    /// <summary>The selection is not the one the page that asked was showing.</summary>
    Changed,
    Empty
}

public sealed record TransferBegin(TransferBeginOutcome Outcome, IReadOnlyList<string> Paths)
{
    public IReadOnlyList<SelectedRedirect> Redirects { get; init; } = [];
}
