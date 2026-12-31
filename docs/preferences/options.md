# The options

> **Order:** forced option > URL parameter > local preference > user preference > option > inferred > default

Every option there is, as the preferences page shows them with their defaults (see [Editing preferences](editing.md)). Above each option is what it does; next to its value, the values it takes.

```jsonc
{
  // Whether the options of the directories above count for this entry.
  "inherit": true, // true | false

  // Shown in place of the name: in the listing, the runner and the title of the tab. This entry only.
  "title": null, // text | null: the Markdown title, else the name

  // Listed under "Pinned", at the top of the listing of its directory. This entry only.
  "pinned": false, // true | false

  // Freezes, closes or hides the entry and everything in it, admins included. Its configuration stays editable.
  "lock": null, // null: not locked | "readonly" | "locked" | "hidden"

  // Name of a new file created in the directory.
  "newFileName": "{yyyy}-{MM}-{dd}_{HH}-{mm}.md", // text, with {yyyy} {yy} {MM} {dd} {HH} {mm} {ss}

  // Name of a new directory created in the directory.
  "newDirectoryName": "{yyyy}-{MM}-{dd}_{HH}-{mm}", // text, with {yyyy} {yy} {MM} {dd} {HH} {mm} {ss}

  // Order of the listing. Directories, files and media are always listed apart, in that order.
  "ordering": {
    "by": "name", // "name" | "title" | "modified" | "created" | "size" | "type"
    "direction": "desc" // "asc" | "desc"
  },

  // How many entries are listed under "Recently opened", at the bottom of the listing.
  "recentlyOpened": 5, // 0 to 50, 0: none

  // What the download dialog starts with.
  "downloadArchive": {
    "filetype": "7z", // "7z" | "zip"
    "compressionLevel": 2 // 0: none (zip) or least (7z) | 1 | 2 | 3: most
  },

  // Saves a file while it is typed in.
  "autoSave": true, // true | false

  // What a Markdown file opens in from the listing.
  "openMarkdownIn": "preview", // "preview" | "editor"

  // Shows what is in the entry in a card, when its name is pointed at.
  "showInCard": true, // true | false

  // The editor of text files.
  "editor": null, // null: simple on phones, else code | "code" | "simple"

  // Size of the text in the editors, in percent.
  "zoom": 100, // 50 to 200, in steps of 10

  // Light, dark, or midnight (dark on black).
  "theme": null, // null: as the system | "light" | "dark" | "midnight"

  // Short names in this directory that lead elsewhere. What is in the directory only.
  "redirects": {} // { "shortName": "target" } | { "shortName": { "to": "target", "title": "text", "listed": true, "pinned": true } }
}
```

## Where each can be set

| Option | Kind | Configuration | URL | Local | User | Inferred |
|---|---|---|---|---|---|---|
| `title` | Entry only | Yes | No | No | Yes | The Markdown title of a `.md` file |
| `pinned` | Entry only | Yes | No | No | Yes | No |
| `lock` | Passed on | Yes | Yes | No | Yes | No |
| `newFileName`, `newDirectoryName` | Passed on | Yes | No | No | Yes | No |
| `ordering` | Passed on | Yes | Yes | No | Yes | No |
| `recentlyOpened` | Passed on | Yes | Yes | No | Yes | No |
| `downloadArchive` | Passed on | Yes | Yes | Yes (also the last choice of the download dialog) | Yes | No |
| `autoSave` | Passed on | Yes | Yes | Yes (also the editor's switch) | Yes | No |
| `openMarkdownIn` | Passed on | Yes | Yes | No | Yes | No |
| `showInCard` | Passed on | Yes | Yes | No | Yes | No |
| `editor` | Passed on | Yes | Yes | Yes (also the editor's switch) | Yes | Simple on phones, code elsewhere |
| `zoom` | Passed on | Yes | Yes | Yes (also the last zoom) | Yes | No |
| `theme` | Passed on | Yes | Yes | Yes (also the theme button) | Yes | The system's theme |
| `redirects` | Contents only | Yes | No | No | Yes | No |

"Configuration" is `options` and `forcedOptions` alike; "URL" is a [URL parameter](layers.md#url-parameters) of one page. The kinds are explained in [What an entry passes on](layers.md#what-an-entry-passes-on), the layers in [Where options are set](layers.md).

The user's own `displayName` and `color` are no options: they are about the user, not about an entry, and are only in the `profile` of their preferences (see [A user's preferences](layers.md#a-users-preferences)).

## What each does

- **`title`**, **`pinned`**, **`ordering`**, **`recentlyOpened`**, **`newFileName`** and **`newDirectoryName`**: see [The listing](listing.md).
- **`lock`**: see [Locks](locks.md).
- **`redirects`**: see [Redirects](redirects.md).
- **`downloadArchive`** is what the [download dialog](../usage/viewing-and-editing.md#downloading) has chosen when it opens; what is chosen there is saved as a local preference. The password is never an option.
- **`autoSave`** is whether a file is saved while it is typed in (see [Editing live](../development/live-connection.md#on-or-off)). The switch in the editor's toolbar sets it as a local preference.
- **`openMarkdownIn`** is where a Markdown file's link in the listing (and the runner) leads: its rendered view, or the editor (`?edit`). Alt-clicking the link opens the other one.
- **`showInCard`** is whether the entry has a [card](../usage/references.md#the-card), everywhere one is shown: at references to it, in listings, in the runner. With `false`, its references of the type `default` are links. It is about convenience, not access: who may open the entry still can.
- **`editor`** is which editor a text file opens in. The phone and keyboard icons of the editor's toolbar set it as a local preference.
- **`zoom`** is the size of the text in both editors. Zooming (the magnifying glasses, Ctrl+Plus, …) sets it as a local preference.
- **`theme`** is light, dark or midnight (see [Themes](../usage/browsing.md#themes)). The menu of the theme button at the top sets it as a local preference.

A control that sets an option the configuration forces or the address sets (the theme button under a forced `theme`, the editor's switch with `?editor=` in the address) is disabled, and says which of them decides: the theme button, the editor's switch, the auto-save switch, the zoom (its buttons, and Ctrl+Plus and the like do nothing), and in the download dialog the format or the compression. One exception: where auto-save is set to on but isn't running, as after a [draft](../development/live-connection.md#drafts-in-the-browser) was restored, its switch can still turn it on.

A forced `downloadArchive` is what the dialog offers, not a rule of the server: an archive asked for otherwise (by a script) is still made.

## Values

What each value may be is checked where it is saved (the configuration editor, the preferences page), and again where it is read; what doesn't fit is an error, never guessed at:

- `title`: at most 255 characters, at least one that isn't a space, with no control or invisible formatting characters (the rules of [names of new entries](../development/user-input.md#names-of-new-entries) for those). It is always shown as text.
- `newFileName`, `newDirectoryName`: the name it gives at the time it is checked has to be one a [new entry](../development/user-input.md#names-of-new-entries) may have. The placeholders are replaced with digits only; `{{` and `}}` are a brace.
- `redirects`: see [Redirects](redirects.md#short-names-and-targets).
- Every other value is one of those listed next to it.
