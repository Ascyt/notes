using System.Security.Claims;
using Notes.Features.Components.OptionChanges;
using Notes.Features.Components.SelectedRedirects;
using Notes.Features.Preferences.Resolution;

namespace Notes.Features.Components.Pinning;

/// <summary>An entry that is pinned or unpinned.</summary>
/// <param name="VirtualPath">Its path from the root, by which the preferences know it.</param>
/// <param name="Pin">Its pin before that.</param>
public sealed record SelectedPin(string VirtualPath, PinnableEntry Entry, EntryPin Pin);

/// <summary>
/// Writes pins into the user's preferences or into the configurations of the entries, no more than is needed (docs/preferences/listing.md,
/// Pinned), and into the redirects themselves: all of them, or none. Who may do it is checked by <see cref="SelectionPinner"/>, which also
/// holds the locks of the configurations.
/// </summary>
public sealed class PinWriter(OptionWriter writer, PinTexts texts)
{
    /// <summary>Returns why nothing was saved, or null once it is.</summary>
    /// <param name="forEveryone">For the entries. A redirect's pin is for whoever has the redirect.</param>
    public string? Write(ClaimsPrincipal user, bool pins, bool forEveryone, IReadOnlyList<SelectedPin> entries, IReadOnlyList<FoundRedirect> redirects)
    {
        OptionEdit edit = writer.NewEdit();
        foreach (SelectedPin entry in entries)
            if (!forEveryone)
                // What is so for everyone needs nothing of the user's own
                edit.SetOwnPin(entry.VirtualPath, entry.Pin.IsPinnedForEveryone == pins ? null : pins);
            else if (!SetForEveryone(edit, pins, entry))
                return texts.ConfigurationInvalid;
        foreach (FoundRedirect redirect in redirects)
            if (redirect.IsOwn)
                edit.SetOwnRedirect(redirect.Name.Directory, redirect.Name.ShortName, redirect.Redirect with { Pinned = pins });
            else if (!edit.SetRedirectPinned(redirect.PhysicalDirectory, redirect.Name.ShortName, pins))
                return texts.ConfigurationInvalid;
        return writer.Write(user, edit, texts.ConfigurationInvalid).Problem;
    }

    private static bool SetForEveryone(OptionEdit edit, bool pins, SelectedPin entry)
    {
        // The user's own that says otherwise goes, so that they see what they did
        if (entry.Pin.IsPinnedByUser == !pins)
            edit.SetOwnPin(entry.VirtualPath, null);
        string physicalPath = entry.Entry.PhysicalPath;
        return entry.Pin.IsPinnedForEveryone == pins
            || (entry.Entry.IsDirectory ? edit.SetPinned(physicalPath, null, pins)
                : edit.SetPinned(Path.GetDirectoryName(physicalPath)!, Path.GetFileName(physicalPath), pins));
    }
}
