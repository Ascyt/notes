# Not implemented yet

What the documents specify but the code doesn't do yet, and where the code is known not to match them. The documents are the specification: a feature is specified there first and listed here until the code matches. Each entry is removed in the same change that makes the code match, so this page always describes the code as it is.

## Features not built yet

### Preferences

Specified in [Preferences](../preferences.md). Built so far:

- `options` and `forcedOptions` in `.config.json` (folders and the entries of files): checked when a configuration is read and when it is saved, offered by the configuration editor, added to existing files by the migration to 1.8.0.
- Every user's `preferences.json`: read, checked, kept in memory, read again by the rescan job and the soft restart.
- Which layer decides an option for an entry ([Where options are set](../preferences/layers.md)), for the layers the server knows.
- [URL parameters](../preferences/layers.md#url-parameters): a value an option doesn't take, and one a forced option sets otherwise, is refused with 400.
- [Redirects](../preferences/redirects.md): followed in every address of the notes (a page answered at once as the target's, with "Redirected from …"; anything else and another site with a 302), the listed ones in the listing, refused where they are saved if a keyword names an entry or a target leads above the root, and no new entry may take a keyword's name.
- [The listing](../preferences/listing.md): display names (in the listing, the media grid, the runner and the title of the tab), the Pinned part, the order (also of the runner and the arrows between media), the names of new entries and of pasted images, and where a Markdown file's link leads (`openMarkdownIn`, the other view on Alt and a click).
- [The pages](../preferences/editing.md): the preferences of an entry (`?preferences`, the sliders button, P) with the user's own and the browser's own preferences and what applies, colored by layer; the account page (`/_/Account`, the user name in the navbar, Alt+U) with the whole `preferences.json`, resetting the browser's own preferences, and logging out.

Not built yet, in the order they are planned:

1. **The options the page applies itself** ([The options](../preferences/options.md)): `theme`, `editor`, `zoom`, `autoSave` and `downloadArchive` are shown on the preferences page as they apply, but the pages still use the choices they remember as before (the theme toggle, the zoom buttons, the auto-save button, `?autosave=`), not these options. Nor is anything inferred where they are used: a phone doesn't get the simple editor by itself (the preferences page only shows that it would).
2. **Locks** ([Locks](../preferences/locks.md)): `lock` is checked and decided, but nothing applies it. A `?lock=` that a forced lock sets otherwise is always left out, also for users who may be told of the lock (who get 400 by the specification).
3. **The profile** ([A user's preferences](../preferences/layers.md#a-users-preferences)): `displayName` and `color` are checked and kept, but not shown to anyone.

Also:

- The target of a redirect is checked against `Config:Limits:MaxPathBytes` only where a configuration or a user's preferences is saved, not where one is read.

## Where the code doesn't match the documents

- [Editing preferences](../preferences/editing.md):
  - The pages of the preferences, the account page and the configuration have no simple editor (the phone icon) yet: they always open in the code editor.
  - Log out is still in the navbar as well, not only on the account page.
  - The browser's own preferences are checked by the page, but an option written twice in them isn't refused (the last one counts).
  - After saving one's own preferences on the preferences page, what applies is shown without the options of the page's address until the page is loaded again.
  - Saving the preferences of one path writes the user's `preferences.json` again, without the comments written in it on the account page. Accepted for now: a page made for editing preferences is to take the place of these editors.

- [The listing](../preferences/listing.md#order): an earlier state (`?before=`, `?commit=`) is ordered by the order of the directory as it is now, but the history doesn't know when its entries were changed or made, nor their sizes: ordered by `modified`, `created` or `size`, it is ordered by name instead (in the direction of the order), and by `title` too, as an earlier state shows no display names.

- [Redirects](../preferences/redirects.md#keywords-and-targets): saving the configuration of an archived directory while it is zipped doesn't refuse a keyword that names an entry in it, as what is in it is in its archive then.

- The example of a configuration in [Configuration](../administration/configuration.md#the-file) has no `listedAllow` in its `perms`, which every configuration the app writes has.
