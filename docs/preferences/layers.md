# Where options are set

> **Order:** forced option > URL parameter > local preference > user preference > option > inferred > default

## The layers

An option can be set in seven places. For each entry and each option, the first of these that sets it decides:

| # | Layer | Set by | Applies to | Kept in |
|---|---|---|---|---|
| 1 | Forced options | Admins | Everyone | `forcedOptions` in `.config.json` |
| 2 | URL parameters | Whoever writes the address | That page only | The address (`?theme=dark`) |
| 3 | Local preferences | Anyone, also without logging in, and the controls of a page (the theme button) | This browser | The browser's local storage |
| 4 | User preferences | The user, logged in | This user | `_/users/<id>/preferences.json` |
| 5 | Options | Admins | Everyone | `options` in `.config.json` |
| 6 | Inferred | Nobody: from the environment | Where it applies | Nowhere: worked out each time |
| 7 | Default | The app | Everyone | The app |

- **Forced options** are for what an installation wants the same for everyone, whatever they prefer: a folder that is frozen for good (`"lock": "readonly"`), an order that makes sense only one way. Nothing can set them otherwise, not even the address.
- **URL parameters** set an option for the one page they are in: a link that opens a file read-only (`?lock=readonly`), in the editor, or in the light theme. See [URL parameters](#url-parameters) below.
- **Local preferences** are saved in the browser: on the preferences page, and where the user switches something (the theme, the editor, auto-save) or uses it (the zoom, the format chosen in the download dialog).
- **User preferences** are what the user chose, for every browser they log in from.
- **Options** are what admins think is best for a directory, and users may still choose otherwise: a folder of photos ordered by date, a title.
- **Inferred** values come from the environment: the first heading of a Markdown file is its title, a phone gets the simple editor, the theme follows the system.

Each option says which layers may set it (see [The options](options.md)). Most may not be set locally: the server applies them while it makes the page, and the browser's local storage is not sent to it. Only options that the page itself applies (the theme, the editor, the zoom, auto-save, the defaults of the download dialog) may be set locally. Options about the user themselves (their title, their color) are only in the user's preferences.

## URL parameters

Some options can be set in the address of a page, for that page only: `autoSave`, `lock`, `ordering`, `recentlyOpened`, `downloadArchive`, `openMarkdownIn`, `showInCard`, `editor`, `zoom` and `theme`. The parameter is the option's name, and the property's for an object, after a dot. Names are compared ignoring case (`?autosave=` is `?autoSave=`):

| Parameter | Example |
|---|---|
| `autoSave` | `?autoSave=false` |
| `lock` | `?lock=readonly` |
| `ordering.by`, `ordering.direction` | `?ordering.by=modified&ordering.direction=asc` |
| `recentlyOpened` | `?recentlyOpened=20` |
| `downloadArchive.filetype`, `downloadArchive.compressionLevel` | `?downloadArchive.filetype=zip` |
| `openMarkdownIn` | `?openMarkdownIn=editor` |
| `showInCard` | `?showInCard=false` |
| `editor` | `?editor=simple` |
| `zoom` | `?zoom=150` |
| `theme` | `?theme=light` |

- **Values** are those of the option, written as they are in JSON without quotes: `readonly`, `150`, `false`, and `null` for automatic. A value the option doesn't take is refused (400, with the reason).
- **For that page only.** It applies to the page of the address and to what that page does (a listing's order, the editor it opens), and isn't kept: the page's links don't carry it, and nothing is saved. What switches such an option on the page (the theme button with `?theme=light`) is disabled meanwhile and says that the address sets it; without the parameter it works again.
- **A forced option can't be set in the address.** A parameter for an option that a forced option sets to another value is refused (400), and the answer says that the configuration sets it. A `lock` parameter is the one exception where the lock may not be mentioned to the user (see [What is told about a lock](locks.md#what-is-told-about-a-lock)): it is ignored there, and the answer is the one without it.
- **`?lock=` is a convenience, not a protection.** Whoever gets a link with `?lock=readonly` can take the parameter away. It can lift a lock of `options` or of the user's own preferences for that page too (`?lock=null`), as they could themselves, but never one of `forcedOptions`. It is read on `GET` only; `POST ?lock` stays the action that locks passwords again (see [URL parameters](../development/url-parameters.md#passwords)).

## Not set, and set to automatic

In every layer, an option that isn't there is **not set**: the next layer decides. An option set to `null` is **set to automatic**: it stops the layers below it from deciding, and the value is what is inferred, or the default. So `"title": null` in a user's preferences takes away a title the configuration gives, and the entry is shown by its Markdown title or its name again; `"lock": null` lifts a lock of `options` (not one of `forcedOptions`, which comes first).

An option whose value is an object (`ordering`, `downloadArchive`) is decided property by property: `"ordering": { "direction": "asc" }` changes the direction and leaves `by` to the layers below. `redirects` is decided name by name (see [Redirects](redirects.md#where-they-are-set)).

## Along the path

In the configuration and in a user's preferences, options are set for a path. The options of a path are looked for from the most specific block to the root, as the [permissions](../administration/permissions.md#what-they-mean) are:

1. for a file, the block of the file itself (its entry in the `files` of its directory's configuration, or the user's entry for its path);
2. the block of its directory;
3. the block of the directory above, and so on up to the root.

A block with `"inherit": false` is the last one looked at. `inherit` is on the whole block, not on each option, and it is `true` where it isn't written. `options` and `forcedOptions` are two separate walks, each with its own `inherit`, as is a user's preferences. Local preferences are looked for the same way.

Within one layer, the first block that sets an option decides it, however far down that is. Across layers, the order of the layers decides first: a user's preference for `/` beats `options` set on the very file.

### What an entry passes on

Not every option means something for what is in a directory:

| Kind | Applies to | Example |
|---|---|---|
| **Passed on** | The entry it is set on, and everything in it that doesn't set it otherwise | `ordering`, `lock`, `newFileName`, `autoSave`, `theme` |
| **Entry only** | Only the entry it is set on. The walk doesn't look for it above the entry's own block | `title`, `pinned` |
| **Contents only** | What is in the directory it is set on (a file's block can't have it) | `redirects` |

`"title": "Photos"` in the configuration of `/photos` names that directory, not every file in it; `"pinned": true` pins `/photos` in the listing of the root, not everything in it.

## Where each layer is kept

### The configuration

Every directory's `.config.json` has `options` and `forcedOptions`, and so may the entry of each file in `files` (see [Configuration](../administration/configuration.md)). A new configuration has both, empty: `{}`, which is `inherit: true` with nothing set, so a new directory takes everything from above. The file doesn't list the options: the preferences page shows all of them, with their values, defaults and what they mean (see [Editing preferences](editing.md)).

```jsonc
{
    "version": "2.2.0",
    "perms": { "inherit": true, "listedAllow": ["l"] },
    "gitignore": false,
    "password": null,
    "archive": { "enabled": false },
    // Options of this folder and of what is in it (the order, the names of new entries, a lock, ...). Users may set otherwise for themselves.
    // The sliders button (P) shows every option, its value and what it means. A file's entry can have options and forcedOptions too.
    "options": {
        "ordering": { "by": "modified", "direction": "desc" },
        "title": "Photos of 2026"
    },
    // As options, but nobody can set otherwise, admins included.
    "forcedOptions": {
        "lock": "readonly"
    },
    "files": [
        { "name": "plan.md", "perms": { "inherit": true }, "options": { "pinned": true } }
    ]
}
```

The options of a configuration are checked like everything else in it, when it is saved and when it is read: an unknown option, a value of the wrong type, or an option in a block that can't have it (`redirects` in a file's entry) is an error, and an invalid configuration closes what it applies to to everyone but admins (see [Permissions](../administration/permissions.md)). Like the rest of the configuration, only admins see and change them; users see them only as they apply to entries they may open (see [Editing preferences](editing.md)).

### A user's preferences

Each user who set anything has a file in the app's data, `_/users/<id>/preferences.json`, named after their Keycloak id (as the folder of their uploads: a hash of it where the id isn't letters, digits and `-`). No path of the app leads to it, and only the user changes it, through the pages of the app.

```jsonc
{
    "version": "3.5.0",
    // Whether any of this counts, and the preferences saved in the browser (the theme always does).
    "enabled": true,
    // About the user themselves, shown to others.
    "profile": {
        "displayName": "Alice",
        "color": "#3b82f6"
    },
    // Options for paths of the app, as in a configuration.
    "entries": [
        { "path": "/", "options": { "theme": "dark", "autoSave": false } },
        { "path": "/work", "options": { "ordering": { "by": "modified" } } },
        { "path": "/work/archive", "options": { "lock": "hidden" } },
        { "path": "/work/plan.md", "options": { "pinned": true, "title": "Plan" } },
        { "path": "/projects", "inherit": false, "options": {} }
    ]
}
```

- **`enabled`** (optional, default `true`): `false` leaves out the layers 3 and 4, except for `theme`, wherever options are decided for this user (see [Disabling preferences](editing.md#disabling-preferences)). It is what the switch on the account page sets.
- **`profile`** (both optional): `displayName`, shown to others in place of the user name (which stays in its tooltip), and `color`, which marks the user's cursor and selections in a file edited live, and their name where others see who is there (`#rrggbb`; `null` or missing: a color picked from their id).
- **`entries`**: one per path, which need not exist. `inherit` is optional (default `true`). A path is written from the root, compared ignoring case like names, and may be in the list only once.

The app keeps every user's preferences in memory, read when it starts. What the app writes counts at once; a file changed on the server by hand counts once the [background job](../administration/jobs.md) that looks for configurations changed by hand has found it, and a soft restart reads all of them again. `version` is the version of the format, with a history of its own: an older file is brought up to date (and written again, with its comments) when it is read, as a [configuration](../administration/configuration.md#versions-and-migrations) is. 2.0.0 renamed `displayName` to `title`, in `options` and in redirects; it did so in `profile` too, which 3.0.0 took back. 3.1.0 brought the option `recentlyOpened`, 3.2.0 the theme `midnight`, 3.4.0 `enabled`; files only get the new version. A file that is invalid (edited by hand) is not used at all until it is fixed, and the preferences page says so.

**When entries move.** Preferences are for a path, not for an entry: renaming, moving, copying or deleting an entry changes no user's preferences. Alice pinned `/work/plan.md`; once it is renamed to `/work/roadmap.md`, it isn't pinned for her any more, and her entry for `/work/plan.md` applies again to whatever is put there next. Following the entry would need to know, for every user, whether they may know of the rename (their preferences mustn't tell them of one they may not), which can't be checked for users who aren't logged in at that moment. Paths that no longer exist are tidied up where all preferences are edited (see [Editing preferences](editing.md#all-preferences)).

### Local preferences

Local preferences are kept in the browser's local storage, in the same form as `entries` above, without `profile`, and only with the options that may be set locally. They are for this browser only, whoever is logged in, and like a user's preferences they stay with their path when an entry is renamed. The account page resets them (see [Editing preferences](editing.md#the-account-page)).

What is chosen on a page (with the theme button, the editor's switch and auto-save switch, the zoom, the format and compression chosen in the download dialog) is saved in the local preferences of `/`, so that it applies everywhere, as it did before options existed. Only what is chosen otherwise than it applies already is saved: downloading with what the dialog started with saves nothing, so that a later change of the configuration still counts. A local preference for a deeper path still comes first there, as the walk along the path says. Where a forced option or the address sets the option, the switch is disabled and says why.

The choices that pages kept under names of their own before options existed (the theme, the zoom, the editor, auto-save, the download dialog) are moved into the local preferences of `/` once, by the first page that is opened; a local preference that is there already comes first, and a choice that is the default anyway isn't kept. A value in the local storage that the option doesn't take (changed there by hand) counts as not set.

## Where options are applied

The server works out every option for the page it makes, from the layers that are on the server: the configurations it reads on the way to the entry anyway (no file is read for the options alone), the address, and the user's preferences, from memory. It hands the page the value of each option the page applies itself, with the layer it came from. The page then applies its local preferences where that layer comes after them (a user preference, an option, an inferred value or the default), never over a forced option or the address, and works out what can only be inferred in the browser (a phone). Where the user [disabled their preferences](editing.md#disabling-preferences), the server leaves theirs out and tells the page which local ones still count.

A page that is about no entry (About, the account page, the login, an error) has the options of the root `/`. So has the answer for an entry that isn't shown (it isn't there, may not be opened, asks for its password, is being unzipped): the options of its path would tell of it. An earlier state of an entry (`?before=`, `?commit=`) has the options of the entry as it is now, and those of its address; where nothing is at the path any more, or the user may not read what is there, it has those of the root, and the options of the address are left out.

Only the user's own pages see their preferences: a page made for another user never carries them, and nothing tells one user what another prefers, beyond what their profile shows. A page that is open keeps the preferences it was made with: one changed in another tab counts in this one once it is loaded again.
