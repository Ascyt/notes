using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Components.SelectedRedirects;
using Notes.Features.Preferences.Resolution;

namespace Notes.Features.Components.Pinning;

/// <summary>What the card of the selection offers to do with the pins of what is selected (docs/usage/organizing.md, Pinning).</summary>
/// <param name="Unpins">Whether any of them is pinned for the user, so that it unpins those that are. Otherwise it pins all of them.</param>
/// <param name="ForEveryone">Whether that can be done for everyone too, and not only for the user.</param>
/// <param name="Forced">Whether the configuration forces one of the pins it would change, so that it can't be done at all.</param>
/// <param name="OnlyRedirects">Whether it would change no pins of entries, so that there is nobody to choose: a redirect's pin is its own.</param>
/// <param name="ForMeDeniedReason">Why it can't be done for the user alone, or null if it can.</param>
public sealed record PinOffer(bool Unpins, bool ForEveryone, bool Forced, bool OnlyRedirects = false, string? ForMeDeniedReason = null);

/// <summary>An entry whose pin is asked for.</summary>
public sealed record PinnableEntry(string PhysicalPath, bool IsDirectory);

/// <summary>Tells the <see cref="PinOffer"/> of what is selected, for showing it only: <see cref="SelectionPinner"/> checks everything again.</summary>
public sealed class PinOffers(EntryOptions options, AccessTree tree)
{
    public PinOffer? For(ClaimsPrincipal user, IReadOnlyList<PinnableEntry> entries, IReadOnlyList<FoundRedirect> redirects)
    {
        if (entries.Count + redirects.Count == 0)
            return null;
        List<EntryPin> pins = [.. entries.Select(entry => options.PinOf(user, entry.PhysicalPath, entry.IsDirectory))];
        List<EntryPin> pinned = [.. pins.Where(pin => pin.IsPinned)];
        bool unpins = pinned.Count > 0 || redirects.Any(redirect => redirect.Redirect.Pinned);
        List<EntryPin> changed = unpins ? pinned : pins;
        return new PinOffer(unpins,
            ForEveryone: changed.Count > 0 && (!unpins || pinned.Any(pin => pin.IsPinnedForEveryone)) && MayChangeForEveryone(user, entries),
            Forced: changed.Any(pin => pin.IsForced),
            OnlyRedirects: changed.Count == 0,
            ForMeDeniedReason: options.WhyNotSavedForUser(user));
    }

    /// <summary>Whether the user may change the configuration of every one of them, where a pin for everyone is.</summary>
    public bool MayChangeForEveryone(ClaimsPrincipal user, IReadOnlyList<PinnableEntry> entries)
        => entries.All(entry => tree.GetConfigAccess(user, entry.PhysicalPath) == ConfigAccess.ReadAndWrite);
}
