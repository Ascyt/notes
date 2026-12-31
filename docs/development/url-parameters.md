# URL parameters

Every parameter the addresses of entries take, and what it does. An address is the path of an entry (`/docs/plan.md`) with a query; the query says what is asked of it. How each value is checked, and what a wrong one is answered with, is in [User input](user-input.md#the-query); who may do what, in the [security specification](security-specification.md#operations).

The rules for all of them:

- **Once each.** A parameter given twice is answered with 400.
- **At most one action** (the parameters marked *action*, one per request and method; see [Adding an action](../development.md#adding-an-action)). Without one, a `GET` shows the entry, a `POST` of a file saves it, a `DELETE` deletes it.
- **Unknown parameters are ignored**, by the server. Some are only for the page's scripts (marked *page*).

## Showing an entry

| Parameter | On | Does |
|---|---|---|
| `edit` | Markdown file | The editor instead of the rendered file (the source, read-only, where it may not be changed). |
| `commonMark` | Markdown file, *action* | The page that shows it [as Markdown for elsewhere](../usage/commonmark.md), read-only. Works with `before` and `commit`. |
| `autosave=true\|false` | File | The option `autoSave` for this page only (see [Options](#options) below). With `true` the page shows the file as it is, not a draft of its own kept in the browser: the link of "Unable to save…" opens the current state so. See [Saving by hand](live-connection.md#saving-by-hand). |
| `draft=false` | File, *page* | The page shows the file as it is, not a draft of its own kept in the browser, and keeps none, without setting `autoSave`: what the link of "Unable to save…" has where a forced option or the address turns auto-save off. |
| `new-directory`, `new-file` | Directory, *page* | The page makes a new directory or file in it at once and goes there. See [Creating by an address](#creating-by-an-address). |
| `raw` | File, *action* | Its bytes, as the browser shows them (media, PDFs). |
| `thumbnail` | Image or video, *action* | A small picture of it, for the grid of media. |
| `card`, `card=<section>` | Directory, Markdown file, image or video, *action* | What the [card](../usage/references.md#the-card) of a reference to it (or to a section of it) shows, as HTML. |
| `download` | Entry, *action* | The file, or a zip of the directory. |
| `showUnlisted` | Directory | Also the entries that aren't listed (`listed` permission), and those a [lock](../preferences/locks.md) hides, marked. Admins only (403 otherwise). |
| `fragment=<name>` | Any, *action* | A part of the page as HTML, without the page around it: a dialog (`upload`, `archive` with `of=selection`, `history` with `kind`, `open-tabs`, `information`, `editor-help`, …) an extra (`recently-opened` with `max`, `tab`), or what is folded in (`json-description` with `of`, the name of what is described; `usable-keywords`). 404 for one that doesn't exist or isn't for the user. See [Fragments](components.md#fragments). |
| `preferences` | Entry, *action* | Its [preferences](../preferences/editing.md): the page (`GET`), saving the user's own for its path (`POST`). |
| `unzipping=<name>` | Directory | Whether the uploaded archive of that name is being unzipped (the page of a directory that waits for one). |
| `runner=<query>` | Entry, *action* | Where a query of the [runner](../usage/browsing.md#the-runner) leads from the directory (or the file's folder), or 404 if it leads nowhere. Answered as HTML (`_RunnerResults`): links to what its last part matches, best first, at most 100, the first being where it leads. Each has its path (`data-path`) and what Tab puts in the field (`data-completion`: the path, with a `/` after a directory that can be gone into). Ending with `/`, the results are everything in the directory reached. Ending with `..` or `.`, or with `/` after an empty directory, the one result is the directory it goes to. The page lists them and goes there itself. |

## Options

Some [options](../preferences/options.md) can be set for one page, by their name (`?theme=light`, `?ordering.by=modified`): `autoSave`, `lock`, `ordering.by`, `ordering.direction`, `recentlyOpened`, `downloadArchive.filetype`, `downloadArchive.compressionLevel`, `openMarkdownIn`, `showInCard`, `editor`, `zoom`, `theme`. They come after a forced option and before everything else:

> forced option > URL parameter > local preference > user preference > option > inferred > default

A value the option doesn't take is refused with 400, and so is one that differs from a forced option (`lock` aside, where the user may not be told of the lock: it is then ignored). They are read on `GET` only, and the page's links don't carry them. `lock` on a `GET` is this option; on a `POST` it is the action that locks passwords again (see [Passwords](#passwords)). How they work is in [URL parameters](../preferences/layers.md#url-parameters) of the preferences.

## Changing entries

| Parameter | On | Does |
|---|---|---|
| (none), `POST` | File | Saves the body as its text. The header `X-Notes-Version` names the version the text was made on; see [Saving by hand](live-connection.md#saving-by-hand). |
| `render` (`POST`) | Markdown file, *action* | Renders the body, a text that isn't saved, as the page of the file would show it, as HTML. Saves nothing. For the [peek](components.md#the-peek) opened from the editor. |
| `commonMark` (`POST`) | Markdown file, *action* | Translates the body, a text that isn't saved, as `?commonMark` does the file. Saves nothing. For the peek opened from the editor. |
| (none), `DELETE` | Entry | Deletes it. |
| `create=file\|directory` | Directory, *action* | Makes a new file or directory in it, under a name that is free (the next number added to the usual one). In a list, the file is a [new item](../usage/lists.md#a-new-item). |
| `create=list` | Directory, *action* | Makes a new directory in it that is a [list](../usage/organizing.md#creating-something-else), with the fields of the list at `fieldsFrom`; without one, an ordinary directory, whose definition is then opened. |
| `create=redirect` | Directory, *action* | Adds a listed [redirect](../preferences/redirects.md#without-writing-json) to it, for everyone or only for the user. The dialog for this and for `create=list` is `fragment=create-other`. |
| `rename=<name>` | Entry, *action* | Renames it. |
| `upload=start\|<id>` | Directory, *action* | An upload in pieces: `start`, then each piece with `name`, `folder` (where in it), `offset`, `last` (the last piece), `size` (of the whole file, with the last piece) `unzip` (unzip the `.zip` or `.7z` once it is there) and `settings` (with `unzip`: which of the app's own files in it come in); `settings` in place of the id tells which there are in an archive, from its index; `start` takes `folder` too, for the disk it is collected on. `state` tells how far it got, or how it ended; `abort` discards it. See [Uploads](storage-operations.md#uploads). |
| `hashes=<name>` with `size`, `piece` | Directory, *action* | The hashes of the pieces of a file, so that an upload goes on where it stopped. |
| `selection` (`GET`), `selection=add\|remove\|clear` (`POST`) | Any (the root), *action* | The user's selection. |
| `transfer=copy\|move\|delete` | Directory, *action* | Copies or moves the selection into it, or deletes it. With `Prefer: respond-async`, what takes longer goes on [after the answer](storage-operations.md#going-on-without-the-page) (202). With redirects in the selection, `redirects=everyone\|me` says who is to have them there (not for `delete`). |
| `pin=everyone\|me`, `unpin=everyone\|me` | Directory, *action* | [Pins or unpins](../usage/organizing.md#pinning) the selection, all of which has to be directly in it. |
| `config` | Entry, *action* | Its configuration: the page (`GET`), saving it (`POST`). |
| `keywords` (`POST`) | Entry, *action* | Saves its [keywords](../administration/keywords.md#the-keywords-button), for a directory also the default values and where keywords are included from. The dialog for them is `fragment=keywords`. |
| `listdef` | Directory, *action* | Its [definition](../administration/lists.md), which makes it a list: the page (`GET`), saving it (`POST`), deleting it (`DELETE`). The dialog that asks before that is `fragment=delete-list-definition`. Saved with `items=change`, the items [follow the change](../administration/lists.md#changing-the-items-too), and `deleteValues=fax,pager` names the removed fields whose values are deleted too. With `Prefer: respond-async`, that goes on [after the answer](storage-operations.md#going-on-without-the-page) (202). |
| `definitionChanges` (`POST`) | Directory, *action* | What saving the definition that is sent could change in the items, as the dialog that asks for it (HTML), or 204 if nothing. Nothing is saved. |
| `references` (`POST`) | File, *action* | Where in the text that is sent [references](../usage/references.md#in-the-editors) are, and their colors, as JSON. Nothing is saved. |
| `suggestions` (`POST`) | File, *action* | How the reference whose start is sent can [go on](../usage/references.md#suggestions), as JSON: what is before the cursor, from the last whitespace on (with the `<` or the `](` it is in, if any). |
| `itemProblems` (`POST`) | File, *action* | Why the text that is sent doesn't follow the definition of the list the file is in, as HTML. Nothing is saved. For the file as it is, it is `fragment=item-problems`. |
| `perms` | Entry, *action* | Its permissions, for admins: the page (`GET`), saving them (`POST`). |

### Creating by an address

`/docs?new-file` opens `/docs`, whose script makes a new file at once, as the plus below the files does (`POST ?create=file`), and goes to it; `?new-directory` does the same with a directory. It is for bookmarks and [redirects](../preferences/redirects.md) (`"today": "/journal?new-directory&new-file&edit"`).

- **Chained:** what else the address asks for goes along to what was made. `/docs?new-directory&new-file&edit` makes a directory and goes to it with `?new-file&edit`, which makes a file in it and goes to that with `?edit`, so it opens in the editor. The first of them in the address is made first; each can be there once, as every parameter. What is left once a file was made (`?new-file&new-directory`) makes nothing, as nothing can be made in a file.
- **Without `edit`** a new Markdown file opens rendered, unlike one made with the plus.
- **Once:** the parameters are taken out of the address before anything is made, and the new entry takes the place of the directory in the browser's history, so neither loading the page again nor going back makes another.
- **Where it can't be made**, a message says why, and the page stays at the directory, without making the rest. Whoever isn't logged in has the parameters kept through the login button.
- An earlier state, `?config`, `?perms` and `?preferences` ignore them.

## Work that runs

| Parameter | On | Does |
|---|---|---|
| `operations=cancel` (`POST`) | Any, *action* | Cancelling a running storage operation. (The list of them comes over the [live connection](live-connection.md).) |
| `operations=switch` (`POST`) | Any, *action* | [Switching off or on](storage-operations.md#switching-them-off) all storage operations, for admins. |
| `archive=directory\|selection` (`POST`), `archive=<id>` (`GET`), with `progress` | Entry, *action* | Making an archive to download, downloading it, how far it got (its step, or how it ended; 409 if it was cancelled). |
| `zip`, `zip=entry` | Entry, *action* | Zips the unzipped archived directories (the archive button), or only that of the page. |
| `zipping` | Archived directory, *action* | How its zipping ended. |
| `unzip` | Archived directory | Unzips it (the page that waits for it). |
| `problem=<way>` (`POST`), `problem=compare` (`GET`) | Archived directory, *action* | Solves a [problem](storage-operations.md#directories-that-need-attention) of it (`putIn`, `deleteFiles`, `unzipHere`, `turnOn`, `deleteArchive`, `openWithPassword`, `tryToOpen`, `deleteDirectory`, `keepCopy`, `keepArchive`, `confirm`, `unlock`), or says which files next to its archive it has already. |

## Passwords

| Parameter | On | Does |
|---|---|---|
| `unlock` | Entry, *action* | Unlocks it with the password in the body. |
| `lock` (`POST`) | Entry, *action* | Locks it again for this browser. (On a `GET`, `lock` is the [option](#options).) |

## The history

| Parameter | On | Does |
|---|---|---|
| `before=<time>` | Entry | The entry as it was then (ISO 8601 with a time zone). Every link of the page keeps it. |
| `commit=<id>` | Entry | The entry as that commit left it; with `changes`, what the commit changed of it (`previous`: of a file, the side before). |
| `fragment=history` | Entry | The dialog to choose a state, with the times at which it can be seen as it was. |
| `commits` with `page`, `newer` | Entry | A page of its list of changes (HTML, for the sidebar). |

See the [history specification](history-specification.md#the-address).

## The app's own addresses

| Address | Parameter | Does |
|---|---|---|
| `/_/Login` | `returnUrl` | Where to go after logging in (an address of this site only). |
| `/_/Live` | `page`, `path` | The [live connection](live-connection.md) of a page: the page's random id, and the entry it has open. |
| `/_/Account` | — | The [account page](../preferences/editing.md#the-account-page) (`GET`). A `POST` needs one of the parameters below, and only one (400 otherwise). |
| `/_/Account` | `preferences` | [All of the user's preferences](../preferences/editing.md#all-preferences): the page (`GET`), saving them (`POST`). |
| `/_/Account` | `enablePreferences=true`, `enablePreferences=false` | Enables or [disables](../preferences/editing.md#disabling-preferences) the user's preferences (`POST`). |

## Redirects

Any address of an entry may have a [redirect](../preferences/redirects.md) in it, which is followed before anything else, for `GET` and `HEAD`: the query goes along to a target in the app, together with the target's own (a page answered at once, anything else with a 302; the address wins where both have a parameter), and is dropped for another site (a 302).
