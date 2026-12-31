using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Components.Selection;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.Live;
using Notes.Features.Preferences.Options;

namespace Notes.Features.RecentlyOpened;

/// <summary>
/// What the user recently opened further down in the directory, as the last part of its listing (docs/preferences/listing.md, Recently opened).
/// An extra, which the page doesn't wait for: the listing has this without its <see cref="Entries"/>, and fetches it with them
/// (<see cref="RecentlyOpenedFragment"/>).
/// </summary>
public class _RecentlyOpened : PageModel
{
    /// <summary>The script, by its path in the library (see <see cref="Components.Assets.ComponentAssets"/>).</summary>
    public const string Script = "Features/RecentlyOpened/_RecentlyOpened.js";

    /// <summary>The parameter that says how many entries the page shows at most (its option, which its address may set).</summary>
    public const string MaxParameter = "max";

    /// <summary>How many entries are shown at most.</summary>
    public required int MaxEntries { get; init; }

    /// <summary>The entries, or null where they are still to be fetched.</summary>
    public IReadOnlyList<RecentEntry>? Entries { get; init; }

    /// <summary>While they are to be fetched: whether there may be any, so that the page says that they are loading.</summary>
    public bool MayHaveSome { get; init; }

    public bool IsLoading => Entries is null && MayHaveSome;
}

/// <summary><c>?fragment=recently-opened</c> of a directory, with the tab that asks (<c>&amp;tab=</c>), for whoever is logged in.</summary>
public sealed class RecentlyOpenedFragment(RecentlyOpenedEntries entries) : IEntryFragment
{
    public const string FragmentName = "recently-opened";

    public string Name => FragmentName;

    public async Task<FragmentView?> ViewForAsync(EntryRequest request)
    {
        IQueryCollection query = request.Request.Query;
        if (SelectionHandler.UserIdOf(request.User) is not { } userId || !Directory.Exists(request.PhysicalPath)
            || !int.TryParse(query[_RecentlyOpened.MaxParameter], out int max) || max is < 1 or > OptionSettings.MaxRecentlyOpened)
            return null;
        Guid? tab = Guid.TryParse(query[LiveConnection.TabParameter], out Guid id) ? id : null;
        return new FragmentView("/Features/RecentlyOpened/_RecentlyOpened.cshtml", new _RecentlyOpened
        {
            MaxEntries = max,
            Entries = await entries.ShownAsync(request.User, userId, request.PhysicalPath, tab, max)
        });
    }
}
