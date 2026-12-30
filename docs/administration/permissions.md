# Permissions

Who may see and change what is written down in a file called `.perms.json` in each directory, next to its [configuration](configuration.md) (`.config.json`). Only admins (users with the `admin` realm role) can see or change these files. Everything else about what the permissions *mean* is in the [security specification](../development/security-specification.md); this document is about how they are written.

## Editing

Admins have a button with a user and a shield left of the gear of the configuration, on every directory and file (shortcut `Shift+C`). It opens the permissions of that entry at `?perms`, in the same editor as the [configuration](configuration.md#editing), with Save and Reset. Nobody else is told that there is such a page.

- For a **directory** the editor shows its whole `.perms.json`.
- For a **file** it shows only that file's entry in the `.perms.json` of the directory it is in, without the `name`.

![The permissions of a directory](../screenshots/permissions-desktop.png)

Like `.config.json`, `.perms.json` is never listed, can't be opened or created by any other means, and is left out of downloads and copies by everyone but admins. For admins it is part of a download of a directory (unless they [leave it out](../usage/viewing-and-editing.md#downloading)), and of a copy or move of it. Only admins can bring one in with [an archive that is unzipped](../usage/organizing.md#what-an-archive-says-about-its-directories). When a non-admin copies or moves a directory, the copy has no permissions of its own and has those of where it went.

## The file

JSON in which comments are allowed, checked as strictly as a [configuration](configuration.md#the-file), and laid out like one. **JSON description** below its editor (Alt+1) lists everything there is, with its type.

```jsonc
{
    "version": "1.1.0",                       // the version of this format, not changed by hand
    "perms": {                                // required: the permissions of the directory
        "inherit": true,                      // required
        "rwAllow": ["g:team-a"],
        "listedAllow": ["l"]
    },
    "files": [                                // required: one entry per file, kept up to date by the app
        { "name": "plan.md", "perms": { "inherit": true, "listedAllow": ["l"] } },
        { "name": "secret.md", "perms": { "inherit": false, "rwAllow": ["u:alice"] } }
    ]
}
```

- **`version`** is the version of the format of this file. It is counted apart from that of `.config.json`, and kept up to date in the same way (see [Versions and migrations](configuration.md#versions-and-migrations)).
- **`perms`** are the permissions of the directory, which its files and subdirectories start from.
- **`files`** has an entry for every file of the directory, kept in step with the files as the one of the [configuration](configuration.md#the-file) is. The permissions of a file do not travel when it is copied or moved. A file without an entry has the permissions of its directory.

The two files don't need each other: a directory may have either, both or neither.

**Version 1.1.0** brought in `keywordsAllow`, `keywordsReadonly` and `keywordsDeny`. Before that, the `config` lists decided about keywords too, so every block's `config` lists were copied to its new ones: who may do what stayed the same.

**Installations from before there was a `.perms.json`** had the permissions in `.config.json`. When the app starts, it moves them (see [Versions and migrations](configuration.md#versions-and-migrations)); who may do what stays the same. As long as a `.config.json` of that time is there (put back from a backup, say), its permissions count, and replace those of a `.perms.json` next to it.

## Writing them

```jsonc
"perms": {
    "inherit": true,                      // required
    "rwAllow":      ["g:team-a"],         // may read and write
    "rwReadOnly":   ["g:team-b", "r:viewer", "u:alice"],   // may read
    "rwDeny":       [],                   // may not read
    "cdAllow":      ["g:team-a"],         // may create and delete
    "cdCreateOnly": ["u:alice"],          // may create
    "cdDeny":       [],                   // may neither
    "historyAllow": ["g:team-a"],         // may see earlier states, also of what was deleted since
    "historyExistingOnly": ["a"],         // may see earlier states of what exists now
    "historyDeny":  ["u:bob"],            // may not
    "listedAllow":  ["l"],                // shown in the listing of its directory
    "listedDeny":   ["g:team-b"],         // not shown there (its address still works)
    "configAllow":    ["u:alice"],        // may open and edit the configuration
    "configReadonly": ["g:team-a"],       // may open the configuration
    "configDeny":     [],                 // may not (as whoever no list mentions)
    "keywordsAllow":    ["g:team-a"],     // may open and edit the keywords
    "keywordsReadonly": ["l"],            // may open the keywords
    "keywordsDeny":     []                // may not (as whoever no list mentions)
}
```

- **Principals** are `u:<user name>`, `g:<group>` and `r:<role>`. User names are not case sensitive, group and role names are. A user also matches `u:<id>` with their Keycloak id.
- **`a`** stands for **all users**, logged in or not, so a user who is logged in never gets less than one who is not. Anonymous users can never change anything, so `a` is not allowed in `rwAllow`, `cdAllow`, `cdCreateOnly`, `configAllow` and `keywordsAllow`: there it is an error (400 when saving, and a `.perms.json` that has it is invalid, which closes it to everyone but admins). Pages of entries tell anonymous users that they may need to log in to see more or to change anything. `a` in `rwDeny` or `cdDeny` denies everyone (except admins), those in a group included.
- **`l`** stands for **all users who are logged in**, so that no group with everyone in it has to be made in Keycloak. It is allowed in every list, e.g. `"rwAllow": ["l"]` lets every logged-in user write, while `"rwReadOnly": ["a"]` lets the public read.
- **Only `inherit` is required** in a `perms` block; a list that is missing is empty.
- **A principal can be in only one of the `rw` lists, only one of the `cd` lists, only one of the `history` lists, only one of the `listed` lists, only one of the `config` lists and only one of the `keywords` lists** (it may be in one of each). Anything else is an error when saving.
- **Every new block says `"listedAllow": ["l"]`**: that of a directory and that of each of its files (the app writes it into each new entry of `files`, and those from before there were listed lists got it by a [migration](configuration.md#versions-and-migrations)). So the listed lists of a directory are about the directory itself, not about what is in it.

## What they mean

`rw` is about the contents: *read* lets a user open, download, select and copy it; *write* also lets them save a file. `cd` is about its existence: *create* lets them bring entries into a directory (or a file into existence at a path), *delete* also lets them delete, move and rename it. `history` is about its earlier states: *existing only* lets a user see them, read-only, for what exists now; *allow* also for what was deleted, moved or renamed since. Seeing an entry as it was at a time needs `history` and `read` on it, both now and at that time (as the configuration was then), and `read` on the directories above it, now and then: giving it today opens nothing from before today, and taking it away closes all of the history at once. What the history leaves out (`gitignore`) has none (see the [history specification](../development/history-specification.md#who-may-see-a-state)). The details, and what else is needed for an operation (for example reading a directory in order to create anything in it), are in the specification.

`listed` is about the listing of the directory an entry is in: what isn't listed for a user is left out of it, but opens by its address if they may read it (a link given to them, say), with a crossed-out link after its name in the breadcrumb. One they may not read is hidden, as if it weren't there. Nothing done with its directory tells of it either: a download or copy of the directory leaves it out, a move leaves it where it is, and a delete takes it along, all without a word (admins get everything). It exists for whoever knows its name: trying a name, by its address or by creating something with it, tells whether it is taken, and nothing else does.

`config` is about the [configuration](configuration.md) of the entry (`?config`, the gear button), which nobody but admins may open unless it is given: *readonly* lets a user open it, *allow* also save it. It needs `read` on the entry too, and is never about the permissions themselves: `.perms.json` is for admins only.

- **`configAllow` gives everything the configuration can do**: options and forced options, the password, archiving, `gitignore`, and for a directory also its [definition](lists.md) as a list. A password set this way is asked of everyone, admins included. Only `onLowestLevel` archiving, which changes the configurations of the directories below, is refused unless the user may edit every one of those.
- **`configReadonly` leaves out the hashes of passwords** (`"passwordHash": "(hidden)"`).
- **In the configuration of a directory, entries of files are left out** that aren't listed for the user, that they may not read (also as a password locks them), or whose own configuration they may not open (for `configAllow`: edit). Saving leaves those entries as they are. If an entry that is shown has a password, and what is saved has no such entry at all, its password stays too: it is removed in the entry. So a list in a file's entry of `.perms.json` decides about its entry in the configuration, too.
- The physical path below the editor is shown to admins only.

`keywords` is about the [keywords](keywords.md) of the entry (the hash button), which nobody but admins may open unless it is given. It is independent of `config`: neither gives anything of the other. *Readonly* lets a user open the dialog and [the file as text](keywords.md#the-file-as-text) and read everything in them, *allow* also change it. It needs `read` on the entry too. It is not about using keywords: those of an entry a user can read work in files, whatever these lists say.

- **`keywordsAllow` on a directory** gives its own keywords, its `default` and its `includeFrom`. The keywords of a file in it need it on that file too: without, they are left out of [the file as text](keywords.md#the-file-as-text). As with every list, it also counts for what is in the directory, unless something closer says otherwise.
- **`default` reaches further than the directory:** a new prefix renames the keywords of everything it applies to, also of entries whose keywords the user may not change.

For a user, each of the six kinds is decided on its own:

1. The layers that apply are looked at from the most specific: the file's own entry (for a file), then the permissions of its directory, then those of the directory above, and so on up to the root. A layer with `"inherit": false` is the last one looked at.
2. The first layer in which any of the user's principals (their name, groups and roles) is in one of the lists decides. **Within that layer, a deny beats an allow, and an allow beats read-only / create-only / existing-only.**
3. If no layer says anything, the user gets nothing (but is listed).
4. Admins are not subject to any of this, and neither is a missing `.perms.json`: **without any permissions only admins have access.** The one exception is `listed`: listings leave out what isn't listed for an admin's principals too, until they ask for it with the toolbar's crossed-out link (`?showUnlisted`), which shows it marked.

So `inherit: true` with empty lists means "as above", and `inherit: false` with empty lists closes the entry to everyone but admins. A more specific layer can both take away and give: it overrides what is above for the principals it mentions.

`inherit` only decides where an entry's own permissions come from: it looks *up*, never down. A folder with `inherit: false` still passes its permissions on to its files and subfolders; each of them decides with its own `inherit` whether to take them. For `/a/b`: with `inherit: true`, `b` has what `a` has (whatever `a`'s `inherit` is), plus or minus `b`'s own lists; with `inherit: false`, `b` has only its own lists. A directory without a `.perms.json` counts as `inherit: true` with empty lists.

**A [lock](../preferences/locks.md)** (the option `lock`, in the configuration or in a user's preferences) can take away more on top of what the permissions give, also from admins: it freezes, closes or hides an entry. It never gives anything.

**A `.perms.json` or `.config.json` changed on the server by hand** (added, edited or deleted) counts once the app has found it, which its [background job](jobs.md) does every 10 minutes by default: the app doesn't look at the disk for every request. What is saved in the app counts at once.

**An invalid `.perms.json`** (edited by hand, say), or an invalid `.config.json` (which may say that there is a password), is never guessed at: until it is fixed, everyone but admins has no access to anything it applies to (the directory and, through inheritance, everything under it). The editor says what is wrong.

A user needs to read the root to get anywhere, and every directory above something to reach it. A directory or file that a logged-in user may not read is still listed by its name (with a lock), unless `listedDeny` leaves it out: to hide something from them entirely, it has to be in a directory they may not read. Anonymous users don't see what they may not read at all.

## Keycloak

The app takes the permissions' principals from the session: the user name (`preferred_username`), the groups (`groups`) and the realm roles (`roles`). The realm file creates the mappers for the last two. Groups are what an admin uses most: a group made in the Keycloak console, with users added to it, is `g:<its name>` in the permissions. A group can also be given realm roles, which then show up as `r:<role>`.

For a realm that was imported before this existed, the mapper is added by hand: *Clients* → `notes-web` → *Client scopes* → `notes-web-dedicated` → *Add mapper* → *By configuration* → **Group Membership**, with *Token Claim Name* `groups` and *Full group path* **off**, added to the ID token and access token. The realm's *Access Token Lifespan* is set to a couple of minutes (the realm file uses 2). The session lifetimes are in [Sessions](sessions.md#keycloak).

### Changes in Keycloak take effect within minutes

Groups and roles are copied from the tokens into the session when a user logs in. To keep them current, the access token is short-lived, and when it has run out the app gets a new one with the refresh token, which carries the groups and roles the user has by then. So a change takes effect within the access token lifespan, with no need to log in again.

What happens when Keycloak refuses, or can't be reached, is in [Sessions](sessions.md#when-a-session-ends).
