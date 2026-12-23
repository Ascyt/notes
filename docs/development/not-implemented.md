# Not implemented yet

What the documents specify but the code doesn't do yet, and where the code is known not to match them. The documents are the specification: a feature is specified there first and listed here until the code matches. Each entry is removed in the same change that makes the code match, so this page always describes the code as it is.

## Features not built yet

### Preferences

Specified in [Preferences](../preferences.md). Built so far:

- `options` and `forcedOptions` in `.config.json` (folders and the entries of files): checked when a configuration is read and when it is saved, offered by the configuration editor, added to existing files by the migration to 1.8.0.
- Every user's `preferences.json`: read, checked, kept in memory, read again by the rescan job and the soft restart.
- Which layer decides an option for an entry ([Where options are set](../preferences/layers.md)), for the layers the server knows.
- [URL parameters](../preferences/layers.md#url-parameters): a value an option doesn't take, and one a forced option sets otherwise, is refused with 400.
- [Redirects](../preferences/redirects.md): followed in every address of an entry (a page answered at once as the target's, with "Redirected from …"; anything else and another site with a 302), the listed ones in the listing, refused where they are saved if a short name names an entry or a target leads above the root, and no new entry may take a short name's name.
- [The listing](../preferences/listing.md): titles (in the listing, the media grid, the runner and the title of the tab), the Pinned part, the order (also of the runner and the arrows between media), the names of new entries and of pasted images, what was recently opened, and where a Markdown file's link leads (`openMarkdownIn`, the other view on Alt and a click).
- [The options the page applies itself](../preferences/options.md): `theme`, `editor` (the simple one on phones), `zoom`, `autoSave` and `downloadArchive`, from every layer, on every page; what is switched on a page is kept in the local preferences, and can't be where the configuration forces it or the address sets it. The choices pages remembered before are taken along.
- [The pages](../preferences/editing.md): the preferences of an entry (`?preferences`, the sliders button, P) with the user's own and the local preferences and what applies, colored by layer; the account page (`/_/Account`, the user name in the navbar, Alt+U) with the whole `preferences.json`, resetting the local preferences, and logging out.

Not built yet, in the order they are planned:

1. **Locks** ([Locks](../preferences/locks.md)): `lock` is checked and decided, but nothing applies it. A `?lock=` that a forced lock sets otherwise is always left out, also for users who may be told of the lock (who get 400 by the specification).
2. **The profile** ([A user's preferences](../preferences/layers.md#a-users-preferences)): `displayName` and `color` are checked and kept, but not shown to anyone.

Also:

- The target of a redirect is checked against `Config:Limits:MaxPathBytes` only where a configuration or a user's preferences is saved, not where one is read.

### References and keywords

Specified in [References in files](../usage/references.md), [Keywords](../administration/keywords.md) and the [security specification](security-specification.md#references). Built so far:

- Paths (`./a.md`, `/docs/a.md`), in angle brackets, with a type, and as the target of a link with a type: found, looked up for who reads the file, and shown as a link or in red.
- [Keywords](../administration/keywords.md) with all of their settings, but for the colors: these are read and checked, and change nothing.
- What the app does for keywords by itself: the [empty lists](../administration/keywords.md#the-empty-lists), and keywords of what is [moved or copied](../administration/keywords.md#copying-moving-archiving).
- Files put in place (`./a.md:inplace`), and sections of them (`./a.md#prices:inplace`).
- The [card](../usage/references.md#the-card) of a reference.

Not built yet: the colors, which are `previewColor` in the rendered file, and references [in the editors](../usage/references.md#in-the-editors) with `editorColor`. They come last: a plain text field can't color parts of its text, so the simple editor may have to become another one first.

### Writing Markdown, and information about entries

Specified in [Writing Markdown](../usage/writing-markdown.md), [Markdown for elsewhere](../usage/commonmark.md) and [Information about an entry](../usage/information.md). Built so far: the [editor toolbar](../usage/writing-markdown.md#the-editor-toolbar), with switching markup on and off and the [help of the editor](../usage/writing-markdown.md#the-help-of-the-editor).

Not built yet, in the order it is planned:

1. **Boxes** ([Boxes](../usage/writing-markdown.md#boxes)), with the code editor's own snippets. Tried out: nesting them, leaving them with Tab, and changes by others before and in a box all work. Two things the snippets don't do by themselves: take away the marks of an empty box, and end when the box is undone (they stay active without their marks, so that Tab would be caught). Until then, the code editor writes marks without a box, as the simple editor does.
2. **Lists and folding** ([Lists](../usage/writing-markdown.md#lists), [Folding](../usage/writing-markdown.md#folding)): `. ` as a numbered list, in the preview and the editors, and counting on after an item was put in. The numbered list button writes `1. ` until then, and the button that folds or unfolds all isn't there yet.
3. **Markdown for elsewhere** ([Markdown for elsewhere](../usage/commonmark.md)).
4. **Information about files**, and about directories without sizes ([Information about an entry](../usage/information.md)).

Not planned yet: **the sizes of directories** ([Information about a directory](../usage/information.md#a-directory)), how many entries are further down in them, and what takes up the room.

### Storage operations

Specified in [Storage operations](storage-operations.md). All of it is built.

## Where the code doesn't match the documents

- [Editing preferences](../preferences/editing.md):
  - The pages of the preferences, the account page and the configuration have no simple editor (the phone icon) yet: they always open in the code editor.
  - The local preferences are checked by the page, but an option written twice in them isn't refused (the last one counts).
  - After saving one's own preferences on the preferences page, what applies is shown without the options of the page's address until the page is loaded again.
  - Saving the preferences of one path writes the user's `preferences.json` again, without the comments written in it on the account page. Accepted for now: a page made for editing preferences is to take the place of these editors.

- [The listing](../preferences/listing.md#order): an earlier state (`?before=`, `?commit=`) is ordered by the order of the directory as it is now, but the history doesn't know when its entries were changed or made, nor their sizes: ordered by `modified`, `created` or `size`, it is ordered by name instead (in the direction of the order), and by `title` too, as an earlier state shows no titles.

- [Redirects](../preferences/redirects.md#short-names-and-targets): saving the configuration of an archived directory while it is zipped doesn't refuse a short name that names an entry in it, as what is in it is in its archive then.
