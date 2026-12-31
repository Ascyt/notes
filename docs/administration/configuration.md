# Configuration

What applies to a directory of the app and the files in it is written down in a file called `.config.json` in that directory: its [options](../preferences.md), a [password](passwords.md), whether it is kept in an [archive](archived-directories.md), and whether the [history](history.md) keeps it. Who may see and change what is in another file next to it, `.perms.json` (see [Permissions](permissions.md)), and [keywords](keywords.md) are in a third, `.keywords.json`. That file also says who may open (`configReadonly`) or edit (`configAllow`) the configuration; unless it gives that to someone, only admins (users with the `admin` realm role) can.

## Editing

Whoever may open the configuration has a gear button below the breadcrumb of the directory or file (right of the button of the permissions, which admins have; shortcut `c`). It opens the configuration of that entry at `?config`, in an editor. Save checks the text completely and says what is wrong, and saves it exactly as written (nothing is reformatted). Reset puts the default into the editor (nothing changes until Save). The magnifying glass icons zoom the editor, as in the [editor of a file](../usage/viewing-and-editing.md#the-editors), with which it shares the zoom. It opens in the code editor; the phone icon switches to the simple editor, for phones, with a message that it shows no highlighting or tooltips (see [The editors of these pages](../preferences/editing.md#the-editors-of-these-pages)).

Whoever may only open it sees it without Save and Reset, and without the hashes of passwords. Users who aren't admins don't see everything in the configuration of a directory: what is left out is in [What they mean](permissions.md#what-they-mean).

The configuration of an entry that a [lock](../preferences/locks.md) hides still opens at `?config` for admins, so that the lock can be lifted.

- For a **directory** the editor shows its whole `.config.json`.
- For a **file** it shows only that file's entry in the `.config.json` of the directory it is in, without the `name`.

**JSON description** below the editor (Alt+1) lists every setting with its type, what it does and the values it takes. The arrow at the name of one with settings of its own, such as `archive` and `options`, opens those below it.

For admins, below the editor is where the entry is on disk (its physical path), which tells which folder its `.config.json` is in, also for a [bridge](bridges.md).

`.config.json` is never listed, can't be opened or created by any other means, and is left out of copies by everyone but admins. It is part of a download of a directory as an archive for whoever may open it here (without the entries they aren't shown), unless they [leave it out](../usage/viewing-and-editing.md#downloading), and whoever may change it can bring one in with [an archive that is unzipped](../usage/organizing.md#what-an-archive-says-about-its-directories). For admins it is part of a copy or move of a directory. When a non-admin copies or moves a directory, the copy has no configuration of its own and has that of where it went.

## The file

JSON, in which comments are allowed (`//` and `/* */`). Everything is checked strictly: an unknown or repeated property, or a value of the wrong type is an error.

```jsonc
{
    "version": "2.7.0",                       // the version of this format, see "Versions and migrations"
    "gitignore": false,                       // required: whether the history leaves this directory out
    "passwordHash": "$2a$12$…",               // optional: the hash of a password that protects the directory, see Passwords
    "archive": { "enabled": false, "filetype": "7z", "compressionLevel": 2, "encrypted": false, "onLowestLevel": false },
    "options": { "ordering": { "by": "modified" } },   // options users may set otherwise, see Preferences
    "forcedOptions": { "lock": "readonly" },  // options nobody may set otherwise
    "files": [                                // required: one entry per file, kept up to date by the app
        { "name": "plan.md", "options": { "pinned": true } },
        { "name": "diary.md", "passwordHash": "$2a$12$…" },
        { "name": "photos.zip", "unzipPending": true }
    ]
}
```

- **`version`** is the version of the format of the file, `major.minor.patch` (see [Versions and migrations](#versions-and-migrations)). The app keeps it up to date; it is not changed by hand. Saving a directory's configuration needs it, and refuses one that is newer than the app's.
- **`gitignore`** says whether the [history](history.md) leaves out the files of the directory and of everything below it. A subdirectory with a `.config.json` of its own decides for itself (so `false` there brings it back); one without follows the directory above. The `.config.json`, `.perms.json` and the app's other files themselves are always kept, also in a directory that is left out.
- **`files`** has an entry for every file of the directory. The app adds one when a file is created, uploaded, copied or moved in, renames it when the file is renamed, and removes it when the file is deleted or moved away; saving the directory's configuration adds the ones that are missing. Entries are for files only: a directory has its own `.config.json`. A file without an entry has the settings of its directory.

- **`password`** (in the editor) or **`passwordHash`** (as it is saved), of the directory or of a file's entry, protects it with a password that everyone needs to open it, admins included. Saving replaces a password with its hash. `"password": null` is no password; a new configuration has it. How it works is in [Passwords](passwords.md).

- **`unzipPending`** and **`unzipError`** (a file's entry only) are the app's: an uploaded archive that is being unzipped into a directory next to it (see [Organizing](../usage/organizing.md#uploading)), and why that failed. Removing `unzipPending` stops the unzipping (what was unzipped so far is thrown away); removing `unzipError` takes the red mark away. Neither is kept when the file is renamed. Setting `unzipPending` by hand on a `.zip` or `.7z` unzips it once its directory is listed (after the app has found the change: see [Permissions](permissions.md)).

- **`archive`** (directories only) keeps the directory in an archive, `_.7z` or `_.zip` inside it, which is unzipped while it is used and zipped again after a while (see [Archived directories](archived-directories.md)). `enabled` is required in it; the rest have defaults: `filetype` `"7z"` or `"zip"` (default 7z), `compressionLevel` from 0 (none; a 7z, which always compresses, the least) to 3 (most), default 2, `onLowestLevel` (default false) archives only the directories below that hold files (and no archived directories), instead of this one. `encrypted` (default false) encrypts the archive with the directory's password, which it then needs ([Encrypted](archived-directories.md#encrypted)). Without `archive`, or with `"archive": null`, a directory is not archived, unless a directory above says `onLowestLevel`; a new configuration has it, with every setting (or `null`, below such a directory). Setting `enabled` to `false` on an archived directory turns it back into an ordinary one.

- **`options`** and **`forcedOptions`** (of the directory, and optional in a file's entry) set [options](../preferences.md) for the entry and what is in it: how a directory is ordered, what new files are called, a lock, redirects, and the rest. Users may set `options` otherwise for themselves; nobody can set `forcedOptions` otherwise, as the order of the layers says: forced option > URL parameter > local preference > user preference > option > inferred > default. Each has its own `inherit` (default `true`), as the `perms` of `.perms.json` have. A new configuration has both, empty (`{}`): the file doesn't list the options, the preferences page of the entry (P) shows all of them with their values and what they mean. How they are written and decided is in [Where options are set](../preferences/layers.md).

A directory without a `.config.json` sets nothing: for each setting, that of the directory above applies.

## Versions and migrations

The format of `.config.json` changes over time (a new required property, a property that moves into an object, ...). So that files that were written for an older format keep working, every file says which version of the app wrote it (`version`), and the app brings older files up to date. The same goes for `.perms.json`, whose version is counted on its own (`PermsVersions.Current`, now 1.1.0), and for the other files next to it.

- The version of the format is the app's own (`ConfigVersions.Current` in the code, `major.minor.patch`, e.g. `1.2.0`), not a setting: it changes with the app, which has the migrations up to it.
- A file **without** a `version` is from before there were versions: it counts as `0.0.0`.
- Not every version needs a migration. When a file is read, and its version is lower than the app's, every migration after its version up to the current one is applied, oldest first (there may be none), and the file gets the current version. A file with the current version is not touched. A file with a **higher** version (written by a newer app, then rolled back) is never guessed at: it counts as invalid, so only admins have access where it applies, and the editor says why.
- The migrated text is what the app uses and what the editor shows. It is **written to disk** when the app starts (every `.config.json` under the entries is looked at once), and by anything that writes the file anyway (saving it, or adding, renaming and removing a file's entry). A file that can't be migrated (a migration fails) is left as it is, logged, and counts as invalid.
- **Comments:** a file that goes through a migration that changes its structure is written again in the standard layout, without its comments (text can't follow such a change). A migration that only adds something works on the text and keeps everything, comments included, as does a file for which only the version has to be set (no migration lies between).

The migrations there are:

| Version | What changes |
|---|---|
| 1.1.0 | `gitignore` comes in, and every file gets `"gitignore": false`: everything stays in the history. |
| 1.2.0 | `historyAllow`, `historyExistingOnly` and `historyDeny` come in. They are optional, so files only get the new version: nobody but admins may see the history until it is given. |
| 1.3.0 | `password` and `passwordHash` come in (see [Passwords](passwords.md)). They are optional, so files only get the new version. |
| 1.4.0 | A directory without a password gets `"password": null` before `files`, as a new configuration has it. This migration works on the text: comments and layout stay. (A file's entry doesn't get one; it may have it.) |
| 1.5.0 | `archive` comes in. Every directory gets it, not enabled, with every setting at its default, before `files` (on the text, so comments stay). |
| 1.6.0 | `unzipPending` and `unzipError` come in, in the entries of files. They are optional, so files only get the new version. |
| 1.7.0 | `listedAllow` and `listedDeny` come in (see [Permissions](permissions.md)). Every `perms` block, the directory's and each file's, gets `"listedAllow": ["l"]` (on the text, so comments stay): everything stays listed as it was. |
| 1.8.0 | `options` and `forcedOptions` come in (see [Preferences](../preferences.md)). Every directory gets both, empty, before `files` (on the text, so comments stay): nothing changes. A file's entry doesn't get them; it may have them. |
| 2.0.0 | The option `displayName` is called `title`, in `options` and `forcedOptions` (the directory's and each file's) and in their `redirects` (on the text, so comments stay). |
| 2.1.0 | The option `recentlyOpened` comes in (see [Recently opened](../preferences/listing.md#recently-opened)). It is optional, so files only get the new version. |
| 2.2.0 | The option `theme` takes `"midnight"` (see [Themes](../usage/browsing.md#themes)). Files only get the new version. |
| 2.3.0 | `perms` moves out of `.config.json`, the directory's and each file's, into a [`.perms.json`](permissions.md#the-file) next to it (on the text: the comments in a `perms` block go along with it, and those above it that the app didn't write). The `.perms.json` is written first, so that a directory is never without its permissions. One that is there already is replaced. |
| 2.4.0 | The option `newFolderName` is called `newDirectoryName`, in `options` and `forcedOptions` (on the text, so comments stay). |
| 2.5.0 | `useKeywordsFrom`, `keywordDefault` and `keywords` come in (see [Keywords](keywords.md)). Every directory gets them, with nothing set, before `files` (on the text, so comments stay). A file's entry doesn't get `keywords`; it may have it. |
| 2.6.0 | `useKeywordsFrom`, `keywordDefault` and `keywords`, the directory's and each file's, move into a [`.keywords.json`](keywords.md#installations-from-before-there-was-a-keywordsjson) next to it, where the first two are called `includeFrom` and `default` (on the text: their comments go along, but for those the app wrote). Where nothing is set, they are only taken out. The `.keywords.json` is written first. |
| 2.7.0 | The option `showInCard` comes in (see [The options](../preferences/options.md)). It is optional, so files only get the new version. |

The editor doesn't take the text of a configuration from before 2.3.0 (pasted in, say), as its permissions would be lost: it says so, and that they go into the permissions. The same goes for one from before 2.6.0 that sets keywords.

How a migration is added is in [Migrations of the configuration files](../development/config-migrations.md).
