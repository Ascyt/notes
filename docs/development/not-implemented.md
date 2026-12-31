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
- [The listing](../preferences/listing.md): titles (in the listing, the media grid, the runner and the title of the tab), the Pinned part, the order (also of the runner and the arrows between media), the names of new entries and of pasted images, what was recently opened, and where a Markdown file's link leads (`openMarkdownIn`, the other view on Alt and a click), and whether an entry has a card (`showInCard`).
- [The options the page applies itself](../preferences/options.md): `theme`, `editor` (the simple one on phones), `zoom`, `autoSave` and `downloadArchive`, from every layer, on every page; what is switched on a page is kept in the local preferences, and can't be where the configuration forces it or the address sets it. The choices pages remembered before are taken along.
- [The pages](../preferences/editing.md): the preferences of an entry (`?preferences`, the sliders button, P) with the user's own and the local preferences and what applies, colored by layer; the account page (`/_/Account`, the user name in the navbar, Alt+U) with disabling the preferences, resetting the local ones, and logging out; the whole `preferences.json` on a page below it (`/_/Account?preferences`).

Not built yet, in the order they are planned:

1. **Locks** ([Locks](../preferences/locks.md)): `lock` is checked and decided, but nothing applies it. A `?lock=` that a forced lock sets otherwise is always left out, also for users who may be told of the lock (who get 400 by the specification).
2. **The profile** ([A user's preferences](../preferences/layers.md#a-users-preferences)): `displayName` and `color` are checked and kept, but not shown to anyone.

Also:

- The target of a redirect is checked against `Config:Limits:MaxPathBytes` only where a configuration or a user's preferences is saved, not where one is read.

### References and keywords

Specified in [References in files](../usage/references.md), [Keywords](../administration/keywords.md) and the [security specification](security-specification.md#references). Built so far:

- Paths (`./a.md`, `/docs/a.md`), in angle brackets, with a type, and as the target of a link with a type: found, looked up for who reads the file, and shown as a link or in red.
- [Keywords](../administration/keywords.md) with all of their settings. They are in [`.keywords.json`](../administration/keywords.md), and what an old configuration has of them moves there.
- What the app does for keywords by itself: keywords of what is [moved or copied](../administration/keywords.md#copying-moving-archiving).
- Files put in place (`./a.md:inplace`), and sections of them (`./a.md#prices:inplace`).
- [The value of a field](../usage/references.md#a-field-of-the-entry) (`@johndoe#phone`) and [something about the entry](../usage/references.md#something-about-the-entry) (`@johndoe$title`), also [of the file itself](../usage/references.md#of-the-file-itself) (`#phone`, `$title`).
- The [card](../usage/references.md#the-card) of a reference.
- Their colors [in both editors](../usage/references.md#in-the-editors), and [suggestions](../usage/references.md#suggestions) in the code editor.

### Fields, lists and the keywords button

Specified in [Fields](../usage/fields.md), [Lists](../usage/lists.md), [The definition of a list](../administration/lists.md) and [The keywords button](../administration/keywords.md#the-keywords-button), with who may do what in the [security specification](security-specification.md#the-definition-of-a-list). Built so far:

- **Fields** in every Markdown file (how they are written and shown, as sections, in Markdown for elsewhere, and in the editors).
- **The definition** of a list (`.listdef.json`, `?listdef`) with all of its types and properties, fields that are taken from another list, and items that follow a change of it. Titles, descriptions and values by their types in the rendered items, items in place inside of others, new items, and the notice of an item that doesn't follow the definition.
- **The permissions** of the keywords (`keywordsAllow`, `keywordsReadonly`, `keywordsDeny`), with the version 1.1.0 of `.perms.json` that copies them from the `config` lists.
- **[The keywords button](../administration/keywords.md#the-keywords-button)** and its dialog (`?fragment=keywords`, `?keyword-parts`), and [the file as text](../administration/keywords.md#the-file-as-text) (`?keywords`).
- **The table** of the items, with their values kept in memory, the order by a field (`ordering.by` with `field:`), and the part **Lists** in the listing.

Not specified yet, only kept in mind:

- **An order by hand** (`ordering.by` with `manual`), for the entries of any directory: how an entry is put between two others, and where that is kept.
- **Dates for a calendar:** the types `TimeOnly`, `DateTimeOffset` and `TimeSpan`, and what repeats, by the rules of iCalendar ([RFC 5545](https://www.rfc-editor.org/rfc/rfc5545)), which calendar apps understand.
- **More types:** links, e-mail addresses, coordinates, users, text that matches a pattern.
- **Addons**, compiled C# that adds to the app, which could work with the values of items by their C# types.

### Writing Markdown, and information about entries

Specified in [Writing Markdown](../usage/writing-markdown.md), [Markdown for elsewhere](../usage/commonmark.md) and [Information about an entry](../usage/information.md). Built so far: the [editor toolbar](../usage/writing-markdown.md#the-editor-toolbar), with switching markup on and off, the [help of the editor](../usage/writing-markdown.md#the-help-of-the-editor), the [boxes](../usage/writing-markdown.md#boxes) of the code editor, [lists](../usage/writing-markdown.md#lists) that count by themselves, [folding](../usage/writing-markdown.md#folding), [Markdown for elsewhere](../usage/commonmark.md), and the [information about an entry](../usage/information.md), for a directory only its times and how many entries are directly in it.

Not planned yet: **the sizes of directories** ([Information about a directory](../usage/information.md#a-directory)), how many entries are further down in them, and what takes up the room. The idea to start from, which is still to be specified together with how it is shown:

1. A directory has a file of its own (such as `.metadata.json`, next to `.config.json`) with its size, so that showing it is reading one value, and nothing is added up.
2. Whatever the app changes (a file saved, added, removed, moved) changes the size of its directory and of every directory above it, up to the root.
3. To be decided: what is shown to a user who may not open everything in it. The size of all of it would tell them how much there is that they can't see, which the [information about a directory](../usage/information.md#what-counts) doesn't do now. Also what was changed on the server by hand, and two changes at the same time.

### Uploading and downloading

Not planned yet: **settings of a directory that is uploaded as a directory** (not as an archive). Its `.config.json`, `.perms.json`, `.keywords.json` and `.listdef.json` are always left out ([Uploading directories](../usage/organizing.md#uploading-directories)), as its files arrive one by one, also in a directory that is there already and has settings of its own: it would have to be decided which count then, and what applies until all of them are there. An [archive](../usage/organizing.md#what-an-archive-says-about-its-directories) of it can bring them in.

### Storage operations

Specified in [Storage operations](storage-operations.md). All of it is built.

## Where the code doesn't match the documents

- [The value of a field](../usage/references.md#a-field-of-the-entry): where a heading before the field has the same name, `./john.md#phone` leads to the heading but shows the value of the field.
- [Items that don't follow the definition](../usage/lists.md#items-that-dont-follow-the-definition): on the rendered file, the notice follows only changes that show there. An empty field that is added or removed elsewhere doesn't, so the notice is right again once the page is loaded again (the editor is always up to date).
- [Editing preferences](../preferences/editing.md):
  - The pages of the preferences (of an entry, and all of them) and the configuration have no simple editor (the phone icon) yet: they always open in the code editor.
  - The local preferences are checked by the page, but an option written twice in them isn't refused (the last one counts).
  - After saving one's own preferences on the preferences page, what applies is shown without the options of the page's address until the page is loaded again.
  - Saving the preferences of one path writes the user's `preferences.json` again, without the comments written in it where all preferences are edited. Accepted for now: a page made for editing preferences is to take the place of these editors.

- [The listing](../preferences/listing.md#order): an earlier state (`?before=`, `?commit=`) is ordered by the order of the directory as it is now, but the history doesn't know when its entries were changed or made, nor their sizes: ordered by `modified`, `created` or `size`, it is ordered by name instead (in the direction of the order), and by `title` too, as an earlier state shows no titles.

- [Redirects](../preferences/redirects.md#short-names-and-targets): saving the configuration of an archived directory while it is zipped doesn't refuse a short name that names an entry in it, as what is in it is in its archive then.
