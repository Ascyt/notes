using Notes.Features.HistoryViewing.Requests;
using Notes.Pages.ConfigEditor;
using Notes.Pages.Shared.AppLayout;

namespace Notes.Pages;

/// <summary>
/// The title of the page of an entry (<see cref="IndexModel"/>): how it is shown where that isn't its usual view, what it is called, the
/// directory it is in and the site, put together by <see cref="LayoutTexts.PageTitle"/>.
/// </summary>
public static class EntryPageTitle
{
    public static string Of(IndexModel page, LayoutTexts texts, string siteTitle)
        => texts.PageTitle(NameOf(page), DirectoryOf(page.VirtualPath), siteTitle, StateOf(page, texts));

    /// <summary>The entry's title, a markdown file's title, or the entry's name, the first it has; nothing at the root.</summary>
    private static string? NameOf(IndexModel page)
        => page.Title ?? page.File?.Title ?? (page.VirtualPath.Length == 0 ? null : page.VirtualPath[(page.VirtualPath.LastIndexOf('/') + 1)..]);

    /// <summary>Nothing for the root and what is right in it.</summary>
    private static string? DirectoryOf(string virtualPath)
        => virtualPath.LastIndexOf('/') is var slash and > 0 ? virtualPath[..slash] : null;

    /// <summary>
    /// How the entry is shown, or null where it is its usual view: a directory's listing, a markdown file rendered, any other file in its
    /// usual view (a text file read-only, an image), all as they are now. What the page shows in place of the entry comes first.
    /// </summary>
    private static string? StateOf(IndexModel page, LayoutTexts texts)
    {
        if (page.Unzipping is not null)
            return texts.UnzippingState;
        if (page.ZippedNeedsLogin is not null)
            return texts.ZippedState;
        if (page.PasswordPrompt is not null)
            return texts.PasswordState;
        if (page.ConfigEditor is not null)
            return page.ConfigEditor.Kind switch
            {
                SettingsKind.Permissions => texts.PermissionsState,
                SettingsKind.Keywords => texts.KeywordsState,
                _ => texts.ConfigurationState
            };
        // (In UTC as the address has it; the card of the earlier state puts it into the browser's time zone, _EarlierStateCard.ts)
        if (page.EarlierStateCard is { } earlier)
            return texts.EarlierState(EarlierStateTime.Format(earlier.Time), earlier.ShowsChanges);
        if (page.File is { Translation: not null })
            return texts.CommonMarkState;
        if (page.File is { IsBinary: false, ShowsPreview: false } file)
            return file.CanWrite ? texts.EditingState : file.IsMarkdown ? texts.SourceState : null;
        return null;
    }
}
