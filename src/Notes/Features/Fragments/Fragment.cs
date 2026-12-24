using Notes.Features.EntryActions;

namespace Notes.Features.Fragments;

/// <summary>The HTML of a fragment: a partial view with its viewmodel.</summary>
public sealed record FragmentView(string ViewName, object Model);

/// <summary>
/// A part of a page that the browser fetches on its own (<c>?fragment={name}</c>, on the address of the page): a dialog once it is opened, or an
/// extra that the page doesn't wait for (docs/development/components.md, Fragments). Each says itself who gets it; to everyone else it is
/// answered like one that doesn't exist.
/// </summary>
public interface IFragment
{
    /// <summary>What <c>?fragment=</c> calls it.</summary>
    string Name { get; }
}

/// <summary>
/// One that is the same on every page (the open tabs). It is answered at any address, also one whose entry can't be opened (locked, not there),
/// before the entry is looked at (<see cref="AppFragmentFilter"/>): so it must tell nothing of the entry.
/// </summary>
public interface IAppFragment : IFragment
{
    /// <summary>Null for whoever doesn't get it.</summary>
    FragmentView? ViewFor(HttpContext context);
}

/// <summary>
/// One of an entry (uploading to a directory). The user may know of the entry and has unlocked it, as for every action
/// (<see cref="FragmentHandler"/>); whether they may also read or change it is asked by the fragment.
/// </summary>
public interface IEntryFragment : IFragment
{
    /// <summary>Null for whoever doesn't get it. A fragment that has to wait for something implements <see cref="ViewForAsync"/> instead.</summary>
    FragmentView? ViewFor(EntryRequest request) => null;

    /// <summary>What is asked for; by default <see cref="ViewFor"/>.</summary>
    Task<FragmentView?> ViewForAsync(EntryRequest request) => Task.FromResult(ViewFor(request));
}
