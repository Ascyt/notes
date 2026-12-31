# User input

Everything that comes from outside the app is input, and almost every security problem starts with input handled carelessly. This document lists every kind of input the app takes, how it is checked, and how large it may be. It sits next to the [security specification](security-specification.md), which says who may do what; this one says what may be sent at all.

Every value is checked where it comes in, against a rule that says what it may be (a list of allowed values, a pattern, a parser), not against a list of what it must not be. What doesn't fit is refused with a 400 and a reason. Nothing is cleaned up and then used: a name with a `/` in it is refused, not cut at the `/`. The one exception is turning a name into Unicode's composed form (see [Names of new entries](#names-of-new-entries)), which changes how it is stored, not what it says.

## Where input comes from

| Input | Who sends it | Checked by |
|---|---|---|
| The path of the address | Anyone | `PathService` (one name at a time, see [Paths](#paths)) |
| The query (`?edit`, `?rename=…`, `?before=…`, …) | Anyone | `IndexModel`, then the feature it is for (see [The query](#the-query)) |
| Bodies of requests (text of a file, chunks of an upload, JSON, a configuration) | Logged-in users (the antiforgery token is checked for every `POST` and `DELETE`) | The feature's handler (see [Bodies](#bodies)) |
| Contents of files (Markdown, images) | Whoever may change a file, read by everyone who may read it | `MarkdownRenderer`, `ImageForBrowser` (see [Contents of files](#contents-of-files)) |
| `.config.json` files | Admins and those with `configAllow` (through the editor), and whoever can write to the folder on the server | `ConfigParser` |
| `.perms.json` files | Admins (through the editor) and whoever can write to the folder on the server | `PermsParser` |
| `.keywords.json` files | Admins and those with `keywordsAllow` (through the dialog and the page of the keywords), and whoever can write to the folder on the server | `KeywordsParser` |
| A user's preferences (`_/users/<id>/preferences.json`) | The user (`?preferences`, `/_/Account`) and whoever can write to the folder on the server | The parser of the preferences, with the same rules for options as in a configuration (see [Bodies](#bodies)) |
| Local preferences | The browser, and whoever controls it | The page's scripts, with the same rules; nothing of them reaches the server |
| Cookies and headers | Anyone | ASP.NET (see [Cookies and headers](#cookies-and-headers)) |
| What a page says of itself when it connects (its id, its tab's, the entry it has open, when it was loaded) | Logged-in users | `LiveHub`: ids are GUIDs, a path is at most 4096 characters, a time is not later than now; what doesn't fit counts as not said. It is the page's own word and only counts together with its user (see [The live connection](security-specification.md#the-live-connection)) |
| What Keycloak says about a user (id, name, groups, roles) | Keycloak, signed | The OIDC handler; the id is only used as a folder name if it is safe (see [Users](#users)) |
| The settings of the app (`appsettings.json`, the environment) | The admin of the server | Checked when the app starts: a setting that makes no sense stops it |

## Paths

The path of an address names an entry, one name per segment. `PathService.Resolve` walks from the root one name at a time and only follows a name that is a bridge or an entry the file system actually lists in the current directory. So a path can never lead anywhere the file system didn't give it: `..`, drive letters, UNC paths, encoded slashes and the like name nothing and answer 404.

- Each name has to be one that could be looked up at all (`PathService.IsValid`): not empty, no space at the start or end, no dot at the end (Windows drops it, so `x.` would be another spelling of `x`), not `.`, `..`, `_` (the app's data), `.config.json`, `.perms.json` or any other of [the app's own files](own-files.md) in any case, and none of the characters the system can't have in a name, nor `\`.
- Links (symbolic links, junctions) are never followed: they could point out of the app.
- Names are compared **ignoring case** everywhere: in paths (the exact spelling wins where a file system has several), in the entries of a configuration, and in name collisions (see [Concurrency](#concurrency)).
- The addresses of the app (`/_/…` by default, see `Config:AppPath`) belong to the app, not to the entries, and so does the name they take at the root (`AppAddresses`). A path the site doesn't show (`Config:Exposed`, `ExposedFolders`) answers 404 before anything else looks at it.

How long a path may be in the address is limited by the server itself (see [Limits](#limits)). Names that are already there and break the stricter rules for new names (made outside the app) can still be opened, renamed and deleted.

### Names of new entries

A name that a user gives (an upload, a rename) has to keep more rules (`NewNames.Check`), so that it means the same on every system the entries may be moved to and can be shown without fooling anyone:

- at most 255 bytes in UTF-8 (what Linux allows; most characters take one byte, others up to four);
- none of `< > : " | ? *` (which Windows doesn't allow), on every system;
- no control characters (line breaks, tabs, …) and no invisible formatting characters, such as the marks that turn the direction of the text around (with U+202E in it, `photo<U+202E>gpj.exe` is shown as `photoexe.jpg`), zero-width spaces, line and paragraph separators. The zero-width joiner is allowed, as emoji are made of it;
- not a name Windows keeps for devices (`CON`, `PRN`, `AUX`, `NUL`, `COM0`–`COM9`, `LPT0`–`LPT9`), also not with an extension (`nul.txt`);
- not a short name of a [redirect](../preferences/redirects.md#redirects-and-names) in the directory it goes into, of its configuration or of the user's own preferences (checked with the path the entry gets, as below);
- at the root, not a name an address of the app takes (`AppAddresses.NewEntryRefusal`: `_content`, and the first name of `Config:AppPath`, or with an empty one the names of its pages, such as `Login`); this is checked with the path the entry gets, also for what is copied or moved there;
- the rules of every name above.

The name is stored in Unicode's composed form (NFC), so that `é` typed on a Mac (where it may arrive as `e` and an accent) is the same name as on any other system.

The path the new entry gets, from the root, may be at most `Config:Limits:MaxPathBytes` long. For a directory that is renamed, copied or moved, this holds for everything inside it.

New files and directories that the app names itself (`2026-11-09_14-30.md`) keep these rules by how they are made.

### Paths as addresses

A name may contain what means something in an address (`#`, `%`, `?` where the file system allows it). Every link to an entry is made with `VirtualPaths.ToAddress`, which escapes each name, so that `c# notes.md` is linked as `/c%23%20notes.md` and doesn't stop at the `#`. Razor escapes HTML, not addresses: `href="/@path"` is never enough.

## The query

`IndexModel` decides what a request is by which parameters it has. Every parameter may be given **only once**: `?rename=a&rename=b` would otherwise be read as `a,b`, which is a valid name. A repeated parameter is answered with 400. A request also asks for **at most one action** (`?selection=clear&create=file` would otherwise do one of them and not say which), or for one thing to read of an earlier state (`?raw&download`): more than one is answered with 400.

| Parameter | Allowed values | Otherwise |
|---|---|---|
| `edit`, `commonMark`, `new-directory`, `new-file`, `raw`, `thumbnail`, `download`, `config`, `keywords`, `listdef`, `preferences`, `history`, `changes`, `previous`, `abort`, `state`, `last`, `newer` | Only whether they are there counts | — |
| `card` | Nothing, or the name of a section | 404 for an entry that has no card (also by its `showInCard`); a section the file doesn't have shows it from its start |
| `create` | `file`, `directory` | 400 |
| `rename` | A [name for a new entry](#names-of-new-entries) | 400 with the reason |
| `upload` | `start`, or an id the server made (a GUID) | 400 |
| `name` (of an upload) | A [name for a new entry](#names-of-new-entries) | 400 with the reason |
| `folder` (of an upload) | Names for new entries, separated by `/` (no `.` or `..`) | 400 with the reason |
| `offset` (of an upload) | A whole number from 0, no gap after what was uploaded so far | 400, 409 |
| `size` (of an upload, with `last`) | A whole number from 0: how large the whole file is. If less has arrived, the file isn't finished. | 400 |
| `unzip` (of an upload) | Only whether it is there counts; only for a `.zip` or `.7z` (for any other file it means nothing) | 403 if the folder it would be unzipped into may not be made |
| `unzipping` (GET of a directory) | The name of a file in it (no `/` or `\`) | 400 |
| `operations` (POST) | `cancel`, with `{ "id": "<guid>" }` as JSON | 404 (not logged in, or none of that id runs that the user may see); 403; 409 once it can't be cancelled any more; 400 |
| `operations` (POST) | `switch`, with `{ "on": true }` or `{ "on": false }` as JSON | 404 (not logged in); 403 (no admin); 400 (also without `on`) |
| `hashes` (GET of a directory) | The name of a file in it, with `size` (a whole number from 0) and `piece` (bytes, from 1 MiB to 64 MiB) | 400; `{ "hashes": null }` for no such file, another size, or one the user may not read |
| `problem` | `compare` (GET); a way out: `putIn`, `deleteFiles`, `unzipHere`, `turnOn`, `deleteArchive`, `openWithPassword`, `tryToOpen`, `deleteDirectory`, `keepCopy`, `keepArchive`, `confirm`, `unlock` (POST) | 400 |
| `selection` | `add`, `remove`, `clear` (POST); nothing (GET) | 400 |
| `runner` | Any text but empty or only spaces, at most `Config:Limits:MaxPathBytes` (UTF-8). It is only compared with the names the listing shows, never used as a path on disk: `..` goes up by the virtual path, not above the root | 400; 404 where it leads nowhere |
| `transfer` | `copy`, `move`, `delete` | 400 |
| `redirects` (of `transfer`) | `everyone`, `me`; needed for a `copy` or `move` with redirects in the selection | 400 |
| `pin`, `unpin` | `everyone`, `me` | 400; also if something selected isn't directly in the directory |
| `archive` | `directory`, `selection` (POST); the id of an archive the server made, a GUID (GET) | 400; 404 for an id that is not one of the user's archives |
| `before` | A time in ISO 8601 with a time zone (`2026-11-11T13:30:00Z`), not in the future | A redirect to now with the reason; 400 for `?commits` |
| `commit` | The full id of a commit: 40 hexadecimal digits (upper case is accepted). It is compared with the ids of the history, never handed to git as a revision (`HEAD~1` and the like mean nothing) | A redirect to now with the reason; 400 for `?commits` |
| `page` (of `?commits`) | A whole number from 1 | Taken as 1 |
| Options (`GET`: `autoSave`, `lock`, `ordering.by`, `ordering.direction`, `recentlyOpened`, `downloadArchive.filetype`, `downloadArchive.compressionLevel`, `openMarkdownIn`, `showInCard`, `editor`, `zoom`, `theme`; see [URL parameters](../preferences/layers.md#url-parameters)) | A value the option takes, as in [The options](../preferences/options.md), `null` for automatic; not one that differs from a forced option | 400 with the reason (a `lock` that differs from a forced lock the user may not be told of is ignored) |
| `returnUrl` (of `/_/Login`) | A local address (`Url.IsLocalUrl`) | The root: the login never leads to another site |

Parameters the page doesn't know are ignored. What each parameter does is in [URL parameters](url-parameters.md).

## Bodies

| Body | Of | Rules |
|---|---|---|
| Text of a file | `POST /file` (save) | UTF-8, at most `Config:Limits:MaxTextBytes` (413 otherwise). Read completely before anything is checked or written. Bytes that aren't valid UTF-8 are refused with 400, not replaced. The header `X-Notes-Version` (a whole number, the version the text was made on) is compared with the file's, under the lock of the file; another one is refused with 412, one that is no number counts as none (written, logged). |
| Chunk of an upload | `POST /dir?upload=<id>&…` | Raw bytes, each at most the server's request limit; the whole file at most `Config:Limits:MaxUploadBytes` (413, and the upload is discarded). Chunks of one upload come one after the other: one that arrives while another is written ends that one (409 for it). How far it got, and how it ended, is asked with `&state` ([Uploads](storage-operations.md#uploads)). |
| An archive to unzip | `POST /dir?upload=<id>&…&unzip` | Uploaded as any file; `&unzip` means something only for a `.zip` or `.7z` (by its name), which then gets `"unzipPending": true` in its entry and is unzipped in the background into a folder of the app's data first (`_/temp/unzip`), then renamed into place under the lock of the directory it goes into. Every entry is checked as a new name (one that can't be one, or that leads out of it: `..`, a path from the root, fails it); archives of archived folders and the app's data (`_`) are left out and counted. Which of the app's own files come in says `&settings=`, their names with commas between them (`.keywords.json,.listdef.json`): any other name is refused with 400, one the user may not bring in with 403. Empty is none; without it, only the definitions of lists come in, and the others are counted as left out. Each of them is at most 1 MiB, in UTF-8, and checked as its page checks it; see [What an archive says about its directories](../usage/organizing.md#what-an-archive-says-about-its-directories). At most `Config:Limits:MaxUnzippedBytes` written and `Config:Limits:MaxUnzippedEntries` entries. Encrypted ones are not unzipped. What fails it leaves the archive as it is, with `unzipError` in its entry; nothing of what was unzipped is kept. |
| What an archive holds that is to be uploaded | `POST /dir?upload=settings&name=<name>&size=<bytes>&from=<offset>` | The first 32 bytes of the file, and all of it from `from` on, at most 16 MiB in all: enough to read its index, so that nothing has to be uploaded to find out. Read by the same library as an uploaded archive, in memory; nothing is kept. Answered with the names of the app's own files in it, or with where it would have to begin (`from`). A file that is no archive, is encrypted or damaged has none. |
| A change of a file edited live | The hub method `EditDocument` | A JSON list of steps: positive integers (keep), negative ones (delete), strings (insert); anything else, or steps that don't fit the length of the text, are refused (the page joins again). The text it makes is at most `Config:Limits:MaxTextBytes` as UTF-8 (refused otherwise), and it may not cut a UTF-16 surrogate pair or insert half of one. A message to the hub is at most twice `MaxTextBytes` plus 64 KiB (SignalR's limit, raised for pasted text). |
| What to select or unselect | `POST /?selection=add\|remove` | JSON (`Content-Type: application/json`) `{ "paths": [...], "redirects": [{ "directory": "links", "shortName": "cats" }] }`, either of which may be left out, at most 10,000 of both together. What can't be selected is left out. |
| Version of the selection | `POST /dir?transfer=…`, `?pin=…`, `?unpin=…` | JSON `{ "version": <number> }`. A transfer or a pin only runs if it is the version the user's selection has. |
| A new list | `POST /dir?create=list` | JSON `{ "fieldsFrom": "…" }`: a path as in a [definition](../administration/lists.md#the-fields-of-another-list), or `null` or empty for fields of its own. Anything else is refused with 400, and nothing is made. |
| A new redirect | `POST /dir?create=redirect` | JSON `{ "shortName": "…", "to": "…", "onlyForMe": true }`, all needed. Checked as [redirects](../preferences/redirects.md#short-names-and-targets) are where they are saved, with their limits (400 with the reason). |
| How to make an archive | `POST /entry?archive=directory\|selection` | JSON `{ "format": "7z"\|"zip", "compression": "store"\|"min"\|"medium"\|"high"\|"max", "password": "…", "version": <number>, "asIs": [ "docs/a", … ], "leaveOut": [ ".keywords.json", … ] }`, at most 1 MiB (`leaveOut`: the names of the app's own files that are not to go in; the version only for the selection, see above; `asIs` only from admins: the archived folders that go in as they are kept, each of which has to be in what is downloaded). `store` only with `zip`, `min` only with `7z` (the 7z writer always compresses). The password is optional (missing or empty: none), at most 256 characters, without control characters; see [Passwords of archives](#passwords-of-archives). Anything else is refused with 400. |
| What a problem is solved with | `POST /dir?problem=<way>` | JSON `{ "found": "…", "password": "…" }`. `found` is what the page showed (a hash of the names, sizes and times): if the disk has something else by then, nothing is done (409). The password is that of the archive, only used to open it; it is kept in memory until the archive is unzipped, and never logged or stored. |
| A configuration | `POST /entry?config` | At most 1 MiB of text, in UTF-8 (400 otherwise, not replaced), parsed completely by `ConfigParser` (strict JSON with comments: unknown or repeated properties and wrong types are errors) before anything is written. |
| The keywords of an entry as text | `POST /entry?keywords` | The whole `.keywords.json` of a directory, or the entry of a file without its name: JSON with comments, at most 1 MiB, in UTF-8, checked as [Keywords](#keywords) says. An entry in `files` has to be of a file that is there and whose keywords the user may see, unless it was in it before |
| The keywords of an entry in the dialog | `POST /entry?keyword-parts` | JSON `{ "keywords": "…", "default": "…", "includeFrom": "…" }`, at most 1 MiB, in UTF-8. Each is the text of that part, JSON with comments, checked as [Keywords](#keywords) says; an empty text unsets it, and one that isn't sent stays as it is. Anything but `keywords` is refused for a file. The whole `.keywords.json` they are put into is checked again before it is written. |
| A text whose references the editor colors | `POST /file?references` | As the text of a file that is rendered without being saved. Nothing of it is kept, but where its references are, for a minute, if finding them was slow. |
| The text of an item, to be checked | `POST /file?itemProblems` | As the text of a file that is rendered without being saved. Nothing of it is kept. |
| The definition of a list | `POST /dir?listdef`, `POST /dir?definitionChanges` | At most 1 MiB of text (413 otherwise), in UTF-8 (400 otherwise, not replaced), parsed completely before anything is written (see [Definitions of lists](#definitions-of-lists)). `items` is `change` or isn't there; `deleteValues` has names of fields that the new definition removes, comma-separated (400 otherwise, and without `items`). `X-Notes-Version` names the definition the dialog was made on: if it is another by now, nothing is saved (412). |
| Permissions | `POST /entry?perms` | As a configuration, by `PermsParser`; misspelled principals are errors too, and a principal is at most 256 characters. |
| The preferences of an entry | `POST /entry?preferences` | At most 64 KiB of text, in UTF-8 (400 otherwise), parsed completely before anything is written: strict JSON with comments, `inherit` and the [options](../preferences/options.md) only, each with a value it may have (unknown or repeated properties, wrong types, a value that isn't allowed and an option that can't be set for this entry are errors). Saved into the user's preferences as the block of that path; `{}` removes the block. Whatever is saved for a path (a redirect or a pin for oneself too) is refused with 409 if the whole preferences would go over the limits of the next row, or aren't valid as they are. |
| Whether a user's preferences count | `POST /_/Account?enablePreferences=…` | No body; the parameter is `true` or `false` (400 otherwise). Refused with 409 while the saved preferences aren't valid, as a pin or redirect for oneself is while they are disabled. |
| A user's preferences | `POST /_/Account?preferences` | At most 1 MiB of text, in UTF-8, parsed completely as above: `version`, `enabled` (`true` or `false`), `profile` (`displayName` with the rules of an option's `title` but at most 64 characters, `color` `#rrggbb` or `null`), and `entries`, at most 10,000, each a path from the root (each name one that could be looked up, at most `Config:Limits:MaxPathBytes`), unique ignoring case, with `inherit` and `options` as above. A version newer than the app's is refused. |

The options themselves (in a configuration or in a user's preferences) are checked as [The options](../preferences/options.md#values) says: a title of at most 255 characters without control or invisible characters, formats of new names that give a valid name, and for [redirects](../preferences/redirects.md#short-names-and-targets) short names that are names, unique ignoring case, at most 1,000 in one block, and targets that are paths of names (with a query of at most 2048 characters without spaces or `#`) or `http`, `https` or `mailto` addresses of at most 2048 characters, with a title that is checked like an entry's. A title, a short name and an external target are always put into a page as text or as an escaped attribute, never as markup; an external target only into a link and the `Location` header.

### Keywords

The [keywords](../administration/keywords.md) of a directory (`.keywords.json`) are checked when they are read and when they are saved, as strictly as a configuration: names by [their rules](../administration/keywords.md#names), no name twice in one entry, types and colors (`#rrggbb`) by their values, titles as an entry's, directories of `includeFrom` as the path of a [redirect's target](../preferences/redirects.md#short-names-and-targets), without a query. A directory that is new in the list must be one the user may open (with the unlocks of the browser), otherwise saving is refused (400), with the same answer whether it is hidden, unreadable or missing. Whether another entry has the same keyword isn't checked and isn't told. Names and titles are put into a page as text only. A color is never put into a page as it was written, but as the number it was read as.

### Definitions of lists

The [definition](../administration/lists.md) of a list is checked when it is read and when it is saved: strict JSON with comments, unknown or repeated properties and wrong types are errors, and so is a property that the type of the field doesn't have (`min` of a `line`). Names of fields by [their rules](../usage/fields.md#names), unique ignoring case; titles as an entry's; `min` not above `max`; one type of the field or several, each once; defaults and the limits themselves by these types; `renamedFrom` a name that no field of the definition has, and that isn't there twice; the directories of `to` as those of `includeFrom`; `referenceType` as a type, a title and colors of a [keyword](#keywords). A directory of `to` that isn't there or that whoever saves may not open is no error and isn't told: it gives nobody anything. Names, titles, descriptions and values are put into a page as text only.

### Passwords of archives

The password an archive is encrypted with is the one secret a user types into the app, so it is kept as short a time and in as few places as can be:

- It is sent in the body of a `POST`, never in an address (which would end up in the history of the browser, the logs of proxies and the `Referer`), and the download of the finished archive (`GET ?archive=<id>`) carries only the id.
- It is used to encrypt the archive and nothing else: it is not logged, not stored, not shown, and not kept in the browser (the field is emptied once the dialog is closed; the format and compression are saved). The field is a password field that password managers are told not to fill in (`autocomplete="new-password"`), and it can be shown while typing.
- A 7z is encrypted with AES-256, its names included (nothing about what is in it can be read without the password); a zip with AES-256 too (WinZip's AES, which 7-Zip and most programs open, not zip's old encryption, which is easily broken), with its names readable, as zip has no way to hide them.
- The finished archive is a file in the app's data (`_/temp/archive`) until it is deleted, an hour after it was made at the latest. It is as safe as its password: the app doesn't check how strong that is.

### Passwords of entries

The [password of an entry](../administration/passwords.md) is typed in two places, and handled like that of an archive:

- **In the configuration editor**, as `password`: checked with the rest of the text (not empty, no control characters, at most 72 bytes of UTF-8, which is what bcrypt reads; longer is refused, never cut off), and replaced by its hash before anything is written. The text the editor gets back has only the hash.
- **To unlock**, in the body of `POST ?unlock` (JSON, at most 4 KB), or in the header `X-Notes-Password`, base64 of its UTF-8 (one per header value or comma-separated; at most 16 are decoded per request, each at most 288 characters, and what isn't valid base64 of UTF-8 is left out). Each wrong one counts towards the wait. Checked the same way before it is compared with the hash; it is not kept, logged or shown. The dialog forgets it once it is closed, and the field is one password managers may fill in (`autocomplete="current-password"`).

## Contents of files

A file is written by whoever may change it and read by everyone who may read it, so its contents are input for everyone who opens it.

- **Markdown** never becomes HTML that can run code: see "Rendered markdown can't run code" in the [security specification](security-specification.md#what-a-user-may-learn).
- **What a file mentions is read for who reads it** (see [References](security-specification.md#references)), and what it puts in place counts towards the limits of the file: together no larger and no longer to render than one file may be. What goes past 5 files inside each other, 100 in one or the largest text, or round in a circle, is a link; what takes too long together is shown as its source.
- **Markdown that can't be rendered is shown as its source**, below why, so that it can still be read and repaired (`MarkdownPreviews`): a file larger than `Config:Limits:MaxRenderedMarkdownBytes`, one that is nested too deeply, and one that takes longer than 5 seconds to look through for references or to render (a small file can be written to take minutes). A code block is highlighted for about a second at most, all of those of a file together, and stays plain otherwise. Only so many files are rendered at once (half the processors); the rest wait. What took long is kept in memory for a minute, so that loading the page again doesn't render it again. Each rendering has a highlighter of its own: one that is shared writes the code of one file into the page of another.
- **Fields** ([Fields](../usage/fields.md)) are read from the Markdown of a file and are as little to be trusted as the rest of it. In a list, each value is read as its type by C#'s own parsers, independent of the language of the server, and what doesn't fit is text to be shown, never an error of the page. `string`, `char` and `choice` are put into a page as text; `line` and `text` are rendered by `MarkdownRenderer`, also in the cells of the table, within the limits of one file for the whole table: what goes past them is shown as it is written.
- **Text** is shown in the editor or rendered only up to `Config:Limits:MaxTextBytes`; a larger file is shown as one that can't be viewed, and can still be downloaded. A file whose start has a NUL byte or isn't UTF-8 is binary.
- **Media** is sent with the type its extension names (never what its contents claim, never SVG, which can carry scripts) and `X-Content-Type-Options: nosniff`.
- **Images the browser can't show** (HEIC, raw photos, …) are converted by ImageMagick, which only ever reads them as the format their extension names (so none of its other readers, such as scripts or URLs, can be reached). Files larger than `Config:Limits:MaxConvertedImageBytes`, or with more than `Config:Limits:MaxConvertedImagePixels` pixels or 30,000 on a side, aren't converted (they can be downloaded); ImageMagick refuses too many pixels before it reads them, as it may not keep an image on disk instead of in memory (`ResourceLimits.Disk`). The same goes for the thumbnails of images (`?thumbnail`), of every image format, which are read only as the format their extension names too; the one exception is an image the browser shows itself (JPEG, PNG, GIF, WebP, AVIF, BMP, ICO), whose first bytes may say it is another of these (a WebP named `.jpg`, as images saved from the web often are), never anything else. Only so many images are converted at once (half the processors), thumbnails included; the rest wait, and their files are only read into memory once it is their turn.
- **Downloads** are always `application/octet-stream`, as attachments.

## Cookies and headers

- The login cookie (`.notes.auth`) and the antiforgery cookie are protected by ASP.NET's data protection: one that was changed is no cookie.
- The notice cookies (`.notes.notice`, `.notes.history-notice`) only carry a key; what is shown is the text the app has for that key, and any other value shows nothing.
- `X-Forwarded-For` and `X-Forwarded-Proto` are trusted, as the app is only reachable through its reverse proxy (see [Deployment](../administration/deployment.md)). Running it reachable in another way would let anyone claim another address or HTTPS.
- Every answer tells the browser (`SecurityHeaders`): no other site may show the app in a frame (`frame-ancestors 'self'`, `X-Frame-Options: SAMEORIGIN`), so that nobody can make a user click its buttons unawares; never to guess a type (`nosniff`); no `<base>` that would send links elsewhere; to run only the app's own script files (`script-src 'self'`: no inline scripts or handlers, nothing from other sites), so that markup in a file that ever got past the Markdown renderer still couldn't run; and not to tell other sites which address of an entry a request came from (`Referrer-Policy: same-origin`).

## Users

The id of a user (Keycloak's `sub`) names the folder of their unfinished uploads, and that of their preferences (`_/users/<id>`). It is used as it is only if it is made of letters, digits and `-` and is at most 64 characters (as Keycloak's are); otherwise the folder is named after a hash of it. Names, groups and roles are only compared with the configuration, never used as paths or markup without escaping.

## Limits

Nothing a user sends is unbounded. The limits that can be changed are in `Config:Limits` (see [Limits](../administration/limits.md)); their defaults are far beyond normal use. The others are fixed:

| What | Limit | Where it comes from |
|---|---|---|
| A name of a new entry | 255 bytes (UTF-8) | `NewNames.MaxNameBytes`: what file systems allow |
| The path of a new entry, from the root | `Config:Limits:MaxPathBytes` (2048 bytes) | So that its address stays usable |
| The request line (method, path and query) | 8 KiB | Kestrel |
| All headers of a request | 32 KiB | Kestrel |
| A request body | 30,000,000 bytes (about 28.6 MiB) | Kestrel. Uploads are sent in chunks of 8 MiB, so a file may be larger. |
| An uploaded file | `Config:Limits:MaxUploadBytes` (64 GiB) | |
| What an uploaded archive holds, unzipped | `Config:Limits:MaxUnzippedBytes` (64 GiB), `Config:Limits:MaxUnzippedEntries` (100,000) | What is written counts |
| Unfinished uploads of one user | `Config:Limits:MaxUploadsInProgressPerUser` (100); they are discarded an hour after their last chunk | |
| Text that is saved, shown in the editor or rendered | `Config:Limits:MaxTextBytes` (16 MiB) | |
| Markdown that is rendered | `Config:Limits:MaxRenderedMarkdownBytes` (2 MiB), 5 seconds | `MarkdownPreviews` |
| Paths in one selection request | 10,000 | `SelectionHandler` |
| The options of an archive, with the folders that go in as they are kept | 1 MiB of JSON; a password of 256 characters | `ArchiveHandler`, `ArchiveOptions` |
| Archives being made | One at a time for each user (409 for another); for everyone together half the processors, the others wait. The compression of a 7z takes up to about 400 MB of memory (Max) while it runs | `PreparedArchives`, `ArchiveWriter` |
| Archives kept to be downloaded | 5 for each user (a new one deletes the oldest); each is deleted an hour after it was made | `PreparedArchives`, `ClearStaleArchivesJob` |
| A configuration | 1 MiB of text; a principal 256 characters | `ConfigParser`, `Principal` |
| The preferences of an entry | 64 KiB of text | |
| A user's preferences | 1 MiB of text; 10,000 paths; a display name of 64 characters | |
| Options | A title of 255 characters (of an entry or a redirect); 1,000 redirects in one block, a target of 2048 characters | |
| Keywords | 255 characters with their prefix, a title of 255; 1,000 of one entry, 100 directories in `includeFrom` | |
| The definition of a list | 1 MiB of text; a path of 4,096 bytes in `fieldsFrom`; 100 fields, a name of 64 characters, a title of 255, a description of 1,000; 1,000 values of a choice, each of 255 characters; 100 directories in `to`, each of 4,096 bytes | |
| Fields of a file | 1,000 values; what comes after is ordinary text | |
| Paths a file mentions | 1,000 different ones are looked up, the rest are ordinary text | `MarkdownPreviews` |
| Files put in place in a file | 100, at most `Config:Limits:MaxInplaceDepth` (5) inside each other; all of it within the limits of rendered Markdown. Looking for references in all of them takes 5 seconds at most, otherwise the file is shown as its source | `InplaceFiles` |
| Titles with references that a listing, the runner or the suggestions show | 1,000 with the values in them, in 2 seconds for one request; the rest stay as they are written | `MarkdownPreviews`, `ShownTitles` |
| Values and titles with references of their own that the references in a file show | 1,000, at most `Config:Limits:MaxInplaceDepth` inside each other, in 5 seconds; the rest stay as they are written | `MarkdownPreviews` |
| An image that is converted | `Config:Limits:MaxConvertedImageBytes` (256 MiB), `MaxConvertedImagePixels` (200 million), 30,000 pixels on a side | `ImageForBrowser` |

How much disk space all users together may take is not limited by the app: that is the job of the disk (or a quota of the server).

## Concurrency

Requests run at the same time, and a check is only worth something if what it checked can't change before it is acted on.

- **Changes lock what they touch.** Create, upload (while placing the finished file), rename, copy, move, delete, saving a file and saving a configuration hold the locks of the entries they touch (`EntryLocks`: the directory they add to, what they rename, move or delete with the configurations that name it, the target, the file or configuration they write) from their checks until they are done. A lock covers what is inside its entry and clashes with the folders around it; operations elsewhere don't wait for it. Paths in the unzipped copy of an archived folder count as the folder's. They check again under it whatever they looked at before (a file being saved is still there and still writable; the directory an upload goes into is still there and still readable). Saving reads the text first, as the client may send it slowly, but only ever replaces the file that is there: it never makes one where a file was renamed or deleted in the meantime.
- **Reading holds no lock, so nothing may ever be seen half done.** Every change is made so that someone reading at any moment sees the state before or the state after:
  - deleting moves the entries into the app's data (`_`) in one rename each and only then removes them there, so a directory never stands without its `.config.json` while its files are still there;
  - copying and moving copy into the app's data first and then rename the finished copy into place, with its `.config.json` inside it;
  - a configuration and the text of a saved file are written to a temporary file and put in place of the old one (`File.Replace`), so that whoever reads them meanwhile gets all of the old text or all of the new one. A reader that already has the file open goes on reading the old text. On Windows, a file held open by something that doesn't allow it to be replaced (another program, or a download that is still running) isn't saved: 409 for a file, 500 for a configuration;
  - a renamed file gets the entry of its new name in the configuration (a copy of its own) *before* it is renamed, and the old entry goes after, so it is never under a name without its own permissions;
  - the cache of the configurations doesn't keep what it read while a configuration was being written.
- **Names are the same in any case.** On a file system that tells cases apart (Linux, so the Docker image), `Secret.md` next to `secret.md` would share the entry of `secret.md` in the configuration (entries are found ignoring case), and deleting it would take that entry away, opening `secret.md` to everyone the folder lets in. So a new entry never gets a name that is there in another case.
- **What isn't covered:** files changed on the server directly (outside of the app), and permissions that change while an operation runs (it acts on what it checked). A request that has checked an entry and is reading it may still get what was there a moment ago when someone with the right to do so replaced it at that instant: it never gets what the user may not see at the time they asked.
- **One instance only.** The lock, the selections and the uploads in progress live in the memory and disk of one process.

## Rules for new features

1. **Say what a value may be, and refuse the rest.** A list of values, a pattern, a parser. A value that doesn't fit is a 400 with a reason, never something guessed at or cleaned up.
2. **Names users give go through `NewNames.Check`,** paths through `PathService`; nothing joins a user's text into a physical path in any other way.
3. **Everything has a limit.** A body is read with a limit (never `ReadToEndAsync` on what a client sends), a list has a maximum length, a file that is read into memory has a size it isn't read beyond. Limits that an admin may want to change go into `Config:Limits`; every limit goes into the table above.
4. **Links are made with `VirtualPaths.ToAddress`.**
5. **Check again under the lock** whatever a change depends on, and make every change so that a reader sees the state before or after it, never between.
6. **Add it here,** with its rules and limits, and test what is refused (see [Tests](tests.md)).

## Where it is implemented

| What | Where |
|---|---|
| Paths, names that can be looked up | `src/Notes/Features/Helpers/PathService.cs` |
| Names of new entries | `src/Notes/Features/Helpers/NewNames.cs` |
| Links to entries | `src/Notes/Features/Helpers/VirtualPaths.cs` |
| The limits | `src/Notes/Features/Helpers/LimitsConfig.cs` |
| The query, repeated parameters, one action per request | `src/Notes/Pages/Index.cshtml.cs`, `src/Notes/Features/EntryActions/EntryActions.cs` |
| Headers of every answer | `src/Notes/Extensions/SecurityHeaders.cs` |
| The options and password of an archive | `src/Notes/Features/Components/Archive/ArchiveOptions.cs`, `ArchiveHandler.cs` |
| Options: their values, a block of them, redirects' short names and targets | `src/Notes/Features/Preferences/Options/*` (`OptionSettings`, `OptionsParser`, `RedirectTargets`, `NewNameFormat`) |
| Redirects where they are saved (a short name that names an entry, a target above the root or at the app's addresses), and new entries named like a short name | `src/Notes/Features/Redirects/RedirectChecks.cs`, for a single one that is created `RedirectCreator`; `EntryOptions.IsShortNameIn`, asked by `NewEntryCreator`, `UploadHandler` and `TransferPlanner` |
| Keywords, their names, the directories of `includeFrom` | `src/Notes/Features/Keywords/*` (`KeywordsParser`, `KeywordNames`, `KeywordSources`) |
| References in a file, and the files put in place in it | `src/Notes/Features/Markdown/References/*` (`EntryReference`, `ReferenceParser`, `InplaceFiles`) |
| Fields in a file | `src/Notes/Features/Markdown/Fields/*` (`WrittenFields` finds them, `FieldsRenderer` shows them, `ItemValues` by their types) |
| The values of an item | `src/Notes/Features/Lists/Fields/ListFieldType.cs` (reads them), `ListField.cs` (limits), `ItemReferences.cs` |
| Options in the address | `src/Notes/Features/Preferences/Resolution/AddressOptions.cs`, checked by `EntryOptions.TakeAddress` |
| A user's preferences, and the folder named after their id | `src/Notes/Features/Preferences/Users/UserPreferencesParser.cs`, `src/Notes/Features/Auth/UserFolders.cs` |
| The bodies of the preferences of an entry and of the account page | `src/Notes/Features/Preferences/Editing/PreferencesHandler.cs`, `src/Notes/Pages/App/Account.cshtml.cs`, read by `src/Notes/Features/Helpers/BodyText.cs` |
| The local preferences | `src/Notes/Pages/Preferences/PreferencesView.ts` |
| Names in any case | `EntryLocations.IsFree` (`src/Notes/Features/Bridges/EntryLocations.cs`) |
| The tests | In `tests/Notes.Tests.Integration`: `Requests/*`, `Entries/NewNameTests.cs`, and `AddressOptionsTests.cs`, `PreferencesPageTests.cs` and `RedirectTests.cs` of `Preferences`; in `tests/Notes.Tests.Unit`: `OptionsParserTests.cs` and `UserPreferencesTests.cs` of `Preferences`, `Keywords/KeywordsParserTests.cs`, and `PathReferenceTests.cs` and `KeywordReferenceTests.cs` of `Markdown` |
