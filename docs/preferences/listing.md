# The listing

> **Order:** forced option > URL parameter > local preference > user preference > option > inferred > default

What a directory's listing shows, and in which order, is up to options of the directory and of its entries.

A listing has these sections, each only where it has anything:

1. **Pinned**: the entries with `pinned`, and the listed redirects with it.
2. **Directories**, **Files** and **Media**, as they are now (see [Browsing](../usage/browsing.md#directories)).
3. **Redirects**: the directory's other redirects that are `listed` (see [Redirects](redirects.md#in-the-listing)).

Below them, in low emphasis, how many entries a lock hides here, for whoever would see them otherwise (see [Locks](locks.md#what-is-told-about-a-lock)).

## Display names

An entry is shown by the first of these it has:

1. its `displayName`, from the layers that may set it (see [Where options are set](layers.md)): the configuration, or the user's preferences;
2. inferred: for a Markdown file, its title, the text of its first `# Heading` (as now, see [Browsing](../usage/browsing.md#directories));
3. its name.

Directories and files of any kind may have a display name. It is shown where the listing's titles are shown now: in the listing and the media grid, in the runner (which also finds the entry by it), and in the title of the browser's tab. Hovering it shows the name; holding Right Ctrl shows the names in place of the display names. The address, the breadcrumb and the order by `name` stay those of the name.

An entry the user may not read is shown by its name only, whatever its display name is: like a Markdown title, a display name is more than the name and kind (see the [security specification](../development/security-specification.md#what-a-user-may-learn)).

## Pinned

An entry with `"pinned": true` is listed under **Pinned**, at the top of the listing, instead of in its own section. Pinning only changes where an entry is listed: an entry that isn't listed for the user (not listed by the permissions, hidden by a lock) isn't listed under Pinned either, and an entry listed with a lock (one the user may not open) is pinned with its lock.

Under Pinned, entries are rows, as files are (also media), with directories first, then files, then media, each in the order of the listing. They keep the numbers and shortcuts of their kind, numbered first: the pinned directories are `1`, `2`, …, and the other directories go on from there.

A listed [redirect](redirects.md#in-the-listing) with `"pinned": true` comes after them, in the order of the keywords. It has no number and can't be selected, as it is no entry.

`pinned` is an option of the entry itself (*entry only*): set for `/photos`, it pins `/photos` in the root, not what is in it. As every option, it can be set in the configuration (for everyone) or in a user's preferences (for them).

## Order

`ordering` is the order of a directory's listing, set on the directory (and passed on to what is in it that doesn't set its own), or for one page in its address (`?ordering.by=modified`):

| `by` | Orders by |
|---|---|
| `name` | The name (the default) |
| `title` | What is shown: the display name, the Markdown title, or the name |
| `modified` | When it was last changed |
| `created` | When it was made (where the file system doesn't know, when it was last changed) |
| `size` | The size of a file. Directories, which have no size of their own (it would mean adding up all that is in them), by their name |
| `type` | The extension, then the name. Directories by their name |

`direction` is `desc` by default, as new entries are named after the time they were made: by name, descending, the newest come first. Names are compared as the listing compares them now (ignoring case); where two entries are the same by what is ordered, their names decide.

- **Directories, files and media stay apart** whatever the order: each section is ordered on its own, and so is Pinned within its kinds.
- **The order is the listing's everywhere**: the media grid, the arrows between media (see [Viewing and editing](../usage/viewing-and-editing.md#images-video-audio-and-pdf)), the numbers of the entries, and the runner where it goes "in the order of the listing".
- **Entries the user may not read are ordered by their name, after those they may read**, in every order: an order by size or date would tell something about them beyond their name and kind.
- Earlier states (`?before=`, `?commit=`) are ordered with the options as they are now.

## Names of new entries

`newFileName` and `newFolderName` are what a new file and a new directory created in a directory are called (see [Organizing](../usage/organizing.md#creating)), with the time they are made put in:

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
