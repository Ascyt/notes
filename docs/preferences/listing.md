# The listing

> **Order:** forced option > URL parameter > local preference > user preference > option > inferred > default

What a directory's listing shows, and in which order, is up to options of the directory and of its entries.

A listing has these sections, each only where it has anything:

1. **Pinned**: the entries with `pinned`, and the listed redirects with it.
2. **Directories**, **Lists**, **Files** and **Media** (see [Browsing](../usage/browsing.md#directories) and [Lists](../usage/lists.md#in-a-listing)). In a list, its items are in a table of their own before the other files.
3. **Redirects**: the directory's other redirects that are `listed` (see [Redirects](redirects.md#in-the-listing)).
4. **Create other...**, which makes [something else](../usage/organizing.md#creating-something-else) than a file or a directory. It is above what was recently opened, as that is loaded after the page and would push it down.
5. **Recently opened**: what the user opened last further down in the directory (see [Recently opened](#recently-opened)).

Below them, in low emphasis, how many entries a lock hides here, for whoever would see them otherwise (see [Locks](locks.md#what-is-told-about-a-lock)).

## Titles

An entry is shown by the first of these it has:

1. its `title`, from the layers that may set it (see [Where options are set](layers.md)): the configuration, or the user's preferences;
2. inferred: for a Markdown file, the text of its first `# Heading` (as now, see [Browsing](../usage/browsing.md#directories));
3. its name.

[References](../usage/references.md) in the heading of a Markdown file show there what they show in the file, as plain text: with `# Call @johndoe`, the entry is listed as "Call John Doe" where the keyword shows that. They are those of whoever looks: what a reader can't open stays as it is written, so the same entry may have another title for someone else. A `title` that is set is always the text it is.

Directories and files of any kind may have a title. It is shown in the listing and the media grid, in the runner (which also finds the entry by it), and in the title of the browser's tab. Hovering it shows the name; holding Right Ctrl shows the names in place of the titles. The address, the breadcrumb and the order by `name` stay those of the name.

An entry the user may not read is shown by its name only, whatever its title is: a title, set or from a Markdown file, is more than the name and kind (see the [security specification](../development/security-specification.md#what-a-user-may-learn)).

## Pinned

An entry with `"pinned": true` is listed under **Pinned**, at the top of the listing, instead of in its own section. Pinning only changes where an entry is listed: an entry that isn't listed for the user (not listed by the permissions, hidden by a lock) isn't listed under Pinned either, and an entry listed with a lock (one the user may not open) is pinned with its lock.

Under Pinned, entries are rows, as files are (also media), with directories first, then files, then media, each in the order of the listing. They keep the numbers and shortcuts of their kind, numbered first: the pinned directories are `1`, `2`, …, and the other directories go on from there. The section has no box that selects all of it (its entries are selected with the others of their kind); in its place is a small gray pin.

In a [list](../usage/lists.md#the-page-of-a-list), a pinned item isn't under Pinned but in the table of the items, where its values are: at the top of it, before the other items whatever they are ordered by, with the small pin after its name. Everything else that is pinned there is under Pinned.

A listed [redirect](redirects.md#in-the-listing) with `"pinned": true` comes after them, in the order of the short names. It has no number, as it is no entry.

`pinned` is an option of the entry itself (*entry only*): set for `/photos`, it pins `/photos` in the root, not what is in it. As every option, it can be set in the configuration (for everyone) or in a user's preferences (for them).

The card of the selection [pins and unpins](../usage/organizing.md#pinning) entries, for oneself or for everyone. It writes no more than is needed:

| | For me (the user's preferences) | For everyone (`options` of the entry) |
|---|---|---|
| **Pin** | `true`, or nothing if the configuration pins it already: then only the user's own `false` is taken away | `true`. The user's own `false` is taken away too, so that they see what they did |
| **Unpin** | The user's own `true` is taken away. If the configuration pins it, it is `false` | `pinned` is taken away. So is the user's own `true` |

`forcedOptions` are never changed by it.

## Order

`ordering` is the order of a directory's listing, set on the directory (and passed on to what is in it that doesn't set its own), or for one page in its address (`?ordering.by=modified`):

| `by` | Orders by |
|---|---|
| `name` | The name (the default) |
| `title` | What is shown: the title (set, or of the Markdown file, with what its references show), or the name |
| `modified` | When it was last changed |
| `created` | When it was made (where the file system doesn't know, when it was last changed; on Linux, saving a file in the app counts as making it) |
| `size` | The size of a file. Directories, which have no size of their own (it would mean adding up all that is in them), by their name |
| `type` | The extension, then the name. Directories by their name |
| `field:<name>` | The value of a [field](../usage/fields.md), such as `field:born`, for the items of a [list](../usage/lists.md#order) that has it. Everything else, also in a directory that is no list, by its name |

`direction` is `desc` by default, as new entries are named after the time they were made: by name, descending, the newest come first. Names are compared as the listing compares them now (ignoring case); where two entries are the same by what is ordered, their names decide.

- **Directories, lists, files and media stay apart** whatever the order: each section is ordered on its own, and so is Pinned within its kinds.
- **The order is the listing's everywhere**: the media grid, the arrows between media (see [Viewing and editing](../usage/viewing-and-editing.md#images-video-audio-and-pdf)), the numbers of the entries, and the runner where it goes "in the order of the listing".
- **Entries the user may not read are ordered by their name, after those they may read**, in every order: an order by size or date would tell something about them beyond their name and kind.
- Earlier states (`?before=`, `?commit=`) are ordered with the options as they are now.

## Recently opened

At the bottom of the listing are the files and directories the user opened last further down in the directory, the latest at the top: at most `recentlyOpened` of them (5 by default, 0 to 50; 0 leaves the section out). In `docs`, `docs/usage/browsing.md` may be among them; `docs/index.md` isn't, as it is in the listing above, and `projects/plan.md` isn't, as it isn't in `docs`.

It is for going on where one was, also on another device. What counts is the last entry of each tab, whether the tab is still open or was closed, and in whichever browser:

- **A tab has one entry, the last one it showed.** Going from `docs` to `docs/usage` and on to `docs/usage/browsing.md` in one tab leaves only the last of them. A tab that went on to a page of the app (About, the account) still has the entry it showed before.
- **An entry that several tabs have is listed once**, where it was opened last. Loading a page again counts as opening it.
- **Entries with a password are never listed**, nor is anything in a directory with one, also while it is unlocked.
- Only what the user could reach through the listings from here: an entry that is gone, that they may no longer open, or that isn't listed for them is left out. So is what is in an archived directory while that is zipped.
- Only the user's own tabs count. Who isn't logged in has no such section, and neither does an earlier state.

The section is loaded after the rest of the page, and says so until it is there; where there is nothing to show, it is left out.

An entry is shown by its title as in the rest of the listing, with the directory it is in next to it. It has no number and no box, as it is listed elsewhere.

The app keeps the last 100 tabs of each user in memory: after a restart the section starts empty, and fills up again with what is open and what is opened. An entry that is renamed or moved is no longer listed, until it is opened where it is now. Where the tabs come from is in [Live connection](../development/live-connection.md#recently-opened).

## Names of new entries

`newFileName` and `newDirectoryName` are what a new file and a new directory created in a directory are called (see [Organizing](../usage/organizing.md#creating)), with the time they are made put in:

| Placeholder | Is | Example |
|---|---|---|
| `{yyyy}` | The year | `2026` |
| `{yy}` | The year, two digits | `26` |
| `{MM}` | The month, two digits | `12` |
| `{dd}` | The day, two digits | `09` |
| `{HH}` | The hour (0 to 23), two digits | `14` |
| `{mm}` | The minute, two digits | `05` |
| `{ss}` | The second, two digits | `30` |

`{{` and `}}` are a brace. The time is the server's local time, as now. A name that is taken gets the next number before a file's extension, as now (`2026-12-09_14-05_1.md`; a directory's dots are part of its name, so the number goes at its end). An image pasted into the editor is named by `newFileName` of the Markdown file, with its extension in place of the one `newFileName` has, at the browser's time, as before.

The defaults, `{yyyy}-{MM}-{dd}_{HH}-{mm}.md` and `{yyyy}-{MM}-{dd}_{HH}-{mm}`, are the names new entries have now. As they go from the largest unit to the smallest, the order by name is the order by time: another format (`{dd}.{MM}.{yyyy}`) loses that, which `"ordering": { "by": "created" }` makes up for.
