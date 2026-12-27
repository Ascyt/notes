# Live connection

How the server tells the pages what happens while they are open, so that no page has to ask again and again ([principle 14](principles.md#14-the-server-tells-the-page-doesnt-ask)).

## What it is

Every page of a logged-in user connects to `/_/Live` (at the address of the app's pages, `Config:AppPath`) once it is loaded, and stays connected while it is open. The connection is [SignalR](https://learn.microsoft.com/aspnet/core/signalr/introduction), over a WebSocket wherever one can be had. Where a browser, proxy or firewall doesn't allow one, SignalR falls back to server-sent events, and then to long polling: the page is still told rather than asking, only the way the messages travel is slower. The scripts don't notice the difference.

- On the server it is `LiveHub` (`src/Notes/Features/Live`), which only keeps track of the connections (`LiveConnections`). What is sent is up to the features.
- In the page it is `live.ts`, in the head of every layout (`_Head.cshtml`) after SignalR's client (`wwwroot/lib/signalr`, LibMan). It gives the other scripts `live.on`.
- Pages of users who aren't logged in don't connect (the head has no address for them), and `live.on` does nothing there.

A lost connection is made again by the page, waiting longer each time (up to half a minute) and never giving up. The server also closes connections on purpose: once the access token of the session runs out, so that connecting again checks the session (see [Sessions](../administration/sessions.md)), and all of them when the [kill switch](../administration/kill-switch.md) is pulled. What lists the pages (the open tabs, who else is here) keeps a page whose connection was lost, or closed by the server for the check, for 10 s more (`LiveConnections.Listed`, `ReconnectGrace`, by the app's clock), so that it doesn't show it go and come back while it connects again; one the page closed itself (it was left) goes at once. Who may connect, and what a connection may be told, is in the [security specification](security-specification.md#the-live-connection).

## Telling the pages something

A message has a name, and data that is sent as JSON (camelCase, like the answers of the actions). A feature that tells the pages about something:

1. Sends it to each connection whose user may know of it, decided as for a request of that user: `LiveConnections.Open` has every connection with its `User`, and the access checks run inside `PasswordLocks.WithUnlocks(connection.Unlocks)`, so that what the browser has unlocked counts. Then `LiveConnections.SendAsync(connection, "name", data)`. Never one message to everyone. A page that doesn't take a message within 10 s (`LiveConnections.SendTimeout`: a tab that hangs, a connection whose way back is stuck) is closed, and the send throws a `TimeoutException`: the page connects again and is told what is current, and whoever sent (who may hold the gate of a file edited live meanwhile) isn't held up longer.
2. Sends what is current to a page as soon as it connects (`LiveConnections.Connected`), so that the page needs no request of its own to start with. A page that connects again is a new connection, which gets it again.
3. Sends again when it changes, and only then: what was sent to each connection is compared with what would be sent now. Something that changes all the time (how far work got) is sent at most every so often, by the app's clock (`TimeProvider`), so that tests move a fake clock instead of waiting.
4. Gets a row in the [security specification](security-specification.md#operations) that says who gets the message and what it holds.

`LiveUpdates` (`Features/Live`) does 1 to 3: a feature derives from it (a hosted service) and says the message's name, what one connection is told (`DataFor`, run with its browser's unlocks), what wakes it (`ListenToChanges`, events of the feature) and whether something moves on by itself (`IsMoving`: then it is told again every `LiveUpdates.ProgressEvery`, a second). Telling a page that something ended needs an event once it has: a feature whose work is a storage operation can listen to `StorageOperations.Changed`, unless what the page is told is only there after the operation ended (an archive made to be downloaded: `PreparedArchives.JobsChanged`).

The messages there are:

| Message | Told | Listened to by |
|---|---|---|
| `operations` | The storage operations that run (`OperationsLiveUpdates`), each with the entries of the page's directory it works on | `_Operations.ts`, `_EntriesInWork.ts` (their marks in the listing) |
| `operationsSwitch` | Whether [storage operations are switched on](storage-operations.md#switching-them-off) (`OperationsSwitchLiveUpdates`): `{ "on": true }` | `_Operations.ts` |
| `selection` | The user's selection, as `GET ?selection` answers (`SelectionLiveUpdates`) | `_SelectionBar.ts` |
| `openTabs` | The open tabs the user may see (`OpenTabsLiveUpdates`, see [Open tabs](#open-tabs)) | `_OpenTabs.ts` |
| `archives` | The archives being made for the user, and those made lately (`ArchiveLiveUpdates`) | `_ArchiveModal.ts` |
| `archivedFolders` | The archived folders being unzipped or zipped (`ArchivedFolderLiveUpdates`) | `_Unzipping.ts` |
| `uploadUnzips` | The uploaded archives being unzipped, and those unzipped lately (`UploadUnzipLiveUpdates`) | `_UnzipMark.ts` |
| `operationEvent` | Storage operations began or ended (done, stopped, failed) at the page's entry, inside it or above it (`OperationNotifications`), several done in one go as one: sent once as it happens, not as state. What is said, and what isn't told at all, is in [Storage operations](storage-operations.md#toasts). | `_Operations.ts` (a toast) |
| `problems` | The archived directories that need attention (`ProblemLiveUpdates`): address, link, which problem, and whether it can't be opened | `_Operations.ts` |
| `problemFound` | One of them was found at the page's entry, inside it or above it (`ProblemNotifications`): sent once as it happens, not as state | `_Operations.ts` (a toast) |
| `recentlyOpened` | To the page of a directory: the paths of what its user opened last further down in it (`RecentlyOpenedLiveUpdates`, see [Recently opened](#recently-opened)) | `_RecentlyOpened.ts` |

How far something got is told the same way in each of them, as `status` (`WorkStatus`): the step, how many there are, the fraction of the step, and what it waits for. See [Storage operations](storage-operations.md#steps-and-bars).

**Lists are rendered by the server.** The rows of the operations, the open tabs and what was recently opened are [fragments](components.md#fragments). The message changes in place what only moves (how far an operation got); where rows came or went, the page fetches the list again (only while its dialog is open).

What only says how something ended, once, may still be asked of the server once when a page learns that it ended (no longer in the list): the mark an archived folder ended as (`?zipping`), whether one was unzipped (`?unzip`). That is one request for what the user waits for, not asking again and again.

### What the page has open

The page also says which entry it has open when it connects (`&path=`, its virtual path; none on the app's own pages), as `LiveConnection.EntryPath`. It is the page's own word: it only picks, among what the user may know anyway, what concerns that page. A message that is for the pages of an entry (`operationEvent`) goes to the connections whose entry is the one concerned, inside it or above it, and whose user may see it. (An operation that [went on without its page](storage-operations.md#going-on-without-the-page) is told to all pages of who started it.)

A storage operation says how it ended (`RunningOperation.EndAs` with an `OperationEnd`: done, stopped or failed, why, and what came of it; done unless said otherwise, stopped if it was cancelled), and what else it works on besides its own path (`alsoAt`: what a move or delete takes), for the pages that have that open.

### The tab of the page

The page also names the tab it is in by a random id (`&tab=`, `LiveConnection.TabId`), which goes from page to page in the same tab. A page takes it out of the tab's storage (`sessionStorage`, `notes.tab`) when it loads and puts it back when it is left. The browser copies that storage to a tab that is duplicated or opened by a script, which finds no id in it and gets one of its own. Where the browser keeps nothing (blocked storage), each page counts as a tab of its own.

### Work that is kept while the page is open

The page names itself with a random id when it connects (`live.pageId`, the same for all its connections). A request for work that should go on only while the page waits for it sends that id along (`live.pageHeaders()`, the header `X-Notes-Page`), and the work counts as wanted while a connection of the same user has it (`LiveConnection.PageId`). An archive being made is the one so far: without it, it would have to be asked about to be kept.

### Work the page shows while it waits

A request that starts a storage operation and is answered once that is done (a copy, a move, a delete, a rename) names it by a new id (`live.newId()`, sent with `live.operationHeaders(id)` as the header `X-Notes-Operation`). The page finds it by that id in the message `operations`, shows its step in the cover (`cover.follow(id)` of `whileBusy`) and can cancel it there. If the operation [goes on without the page](storage-operations.md#going-on-without-the-page) (202), the cover goes, and the marks of the listing and a toast tell the rest. The id only names the operation: who may see and cancel it is decided as for any other.

The script of the page listens by the name:

```ts
live.on('operations', function (data) {
    operations = data as RunningOperation[];
    show();
});
```

The storage operations that run (`OperationsLiveUpdates`, `_Operations.ts`) are a complete example: a background service that wakes when one begins, ends or is told to stop, and every second while any run.

## Editing live

With auto-save on (the button `#autosave-button`, `fa-arrows-spin`, Ctrl+Alt+S; for logged-in users who may change the file), the page of a text file edits it live: `LiveDocuments` on the server, `live-editing.ts` on the page. Save is hidden then, and Ctrl+S makes sure the file is written as the page shows it (below). The page calls the hub (`live.invoke`):

| Method | Does | Answers |
|---|---|---|
| `JoinDocument(since)` | Starts editing the file the page has open (`EntryPath`). `since` is the version the page last got, after its connection was lost. | `{ ok, version, lastSeq, text, hash }`, or with `since` (if the server still knows what came after it) `{ ok, version, lastSeq, edits }`; `{ ok: false, text }` where it can't (no write access, gone, zipped meanwhile, not a text). |
| `EditDocument(seq, baseVersion, steps)` | A change of the page, its `seq`-th, made on the text of `baseVersion`. | `{ ok }`; `reason: "rejoin"` (not joined, too old, doesn't fit the text) or `"refused"` with a `text`. |
| `SaveDocumentNow()` | Ctrl+S: writes the whole text now. | `{ ok, version, hash }` of what it wrote. |
| `MoveCursor(version, places)` | Where the page's cursors are: anchor and head of each selection after each other (at most 20 selections), in the text of `version`. | — |
| `LeaveDocument()` | Auto-save turned off. | — |

And it is told:

| Message | Told |
|---|---|
| `documentEdit` | Every applied change, to every page that edits the file, the one that made it too (which confirms it): `{ version, ops, page, seq, hash }` |
| `documentClosed` | It can no longer be edited live (its file was renamed, moved or deleted): `{ text }` |
| `documentRejoin` | Its file was changed outside the app (below): the page shows `{ text }` and joins again. |
| `documentCursor` | Another page's cursors moved: `{ version, page, cursors }`, in the text of that version. |
| `documentEditors` | To every page of the file (also those without auto-save), whenever a page starts or stops editing it live: `[ { page, userId, name } ]` (`DocumentEditorsLiveUpdates`). Only to users who may read the file; an empty list on every other page. |

The answer of `JoinDocument` also has `cursors`: `[ { page, cursors } ]`, the others' as of its version.

**A change** is a walk through the whole text (`TextOperation`, the same in `text-operation.ts`): a positive number keeps that many characters (UTF-16 units, as the browser counts them), a negative one deletes, a string is inserted (as ot.js writes them). The server applies the changes in the order they come and numbers the versions. One made on an older version is first moved behind the changes since (`Transform`); the page does the same with what comes in while its own changes are on their way. Each page has one change on its way at a time; what is typed meanwhile waits and goes as one when that is confirmed. Every page ends with the same text, which the `hash` (FNV-1a of the UTF-16 units) checks: a page whose text differs joins again and takes the server's. Working it out goes through the whole text, so a change only has one where the server goes through it anyway (it added or removed lines, see below); otherwise it is null. Joining and Ctrl+S always have one.

**Nothing is lost when the connection is.** Each change of a page has a number (`seq`, per page id, which stays when it connects again), and the server applies each number once. When the page connects again it joins with the version it last got, is told what it missed (the server keeps the last 1000 changes), and sends again what wasn't confirmed. If the server doesn't know that version any more (or the document was let go of), it gets the whole text, and the page merges what it changed with it, as when it first joins: what it changed since it last saved (or loaded) is moved behind what changed on the server and sent.

**The text lives in memory** while pages edit it, with line breaks as LF (a file with Windows line breaks gets them back when it is written), by line (`LiveText`: line number → line), so that a change within lines only rewrites the lines it touches, not the whole text. A change that adds or removes lines isn't made in place (every line after it would get another number): the text is made anew from the whole of it, and written right away. Otherwise it is written 1 s after the last change, at least every 5 s while changes go on (`WriteAfter`, `WriteAtLeastEvery`), when the last page leaves, on `SaveDocumentNow`, and when the app stops; a crash loses at most those seconds. It is written as a save is (`FileContentsWriter`: under the lock of the file, `EntryLocks`, in one step), with everyone who changed it since the last write as authors in the history. A write may wait for that lock (an operation on a folder above it), so nothing else waits for a write: each document has a gate for its text, taken only for a moment, and a lock of its own for writing (`Writing`), always taken before the gate and never while the gate is held. A write takes what to write under the gate and lets it go before it writes; changes, joins and loads go on meanwhile, and a page that joins or loads doesn't wait for a write under way to look for a change made outside the app (the write does that itself). A save now (`SaveDocumentNow`) waits for the write before it, and only holds up the page that asked (SignalR runs one call of a page at a time). It is let go of a minute after the last page left. While it is edited it holds a use of the archived folders it is in, so none is zipped meanwhile. A save of the file from a page without auto-save (`POST`, see below) made on the text as it is live is taken as a change of it (the pages get it) instead of being written past it; one made on an older text is refused. A page of the file that is loaded while it is edited live shows the text as it is live, not the file, which may be up to a few seconds behind.

**A change made outside the app wins.** The document remembers the version of the file as it last read or wrote it, and its time and size. Before each write (under the lock of the file, with the write), and when a page joins, loads or saves the file, a file whose time or size differs is read, and if its version differs too, it was changed outside the app (another program, a sync, a restore). Merging that in would be guesswork, so the file wins:

- If the document had changes that weren't written yet, its text is kept in the temporary files of the file's location (`_/temp/live-kept/<time>-<name>`, never deleted by the app) and a warning is logged with where; otherwise only an info is logged (nothing is lost).
- The document is let go of, and its pages are told (`documentRejoin`, a warning toast). Each joins again and gets the file as it is now, with only its own changes that weren't confirmed yet merged in, as after a lost connection. Others' changes that weren't written yet (at most a few seconds) are only in the kept text.

An outside change is only noticed then: a page that nobody types in keeps showing the old text until someone changes something, loads or saves the file.

Two tabs of the same user are two pages: each has its own changes, merged as anyone's.

### Others editing at the same time

**The card.** Every page of the file is told which pages edit it live (`documentEditors`), and shows the others in a card in the stack at the bottom: each user once, with how many pages they have open if more than one (two tabs of the same user show as "name (2)"), with a dot in their color. A page without auto-save is told once, when others start (an info toast), that a Save would overwrite their changes, and that turning auto-save on lets it edit with them. Its draft stays private; a Save made on an older version than theirs is refused as any other (above).

**Cursors.** A page that edits live sends where its cursors and selections are (`MoveCursor`, at most every 50 ms). It sends them only with none of its own changes on their way, so the places are in the server's text; places taken while changes were on their way are moved along with what comes in meanwhile and sent once they are confirmed. The server moves them behind the changes since that version, keeps them (moved along with every change, for pages that join later) and passes them on, in order with the changes. A page moves the others' places behind what it has on its way itself, and draws them in the editor that is shown: a thin line where each cursor is and the selections shaded, in the user's color (`user-colors.ts`). In the code editor (`remote-cursors.ts`) they are Monaco's decorations and widgets; in the simple editor (`remote-cursors-simple.ts`) they are in layers over and under the text, never in it, as a change of the text's elements would disturb a phone's keyboard while a word is being written. What is drawn moves with the text until the page sends its next places; a page that stops editing is taken away. When the user switches between the editors, or the code editor has loaded (the simple one has the text until then), the one shown next takes the places from the other: someone who doesn't move their cursor wouldn't send it again. For the same reason, cursors that come before the page was told whose they are (`documentEditors`) are kept until it is.

**Colors** are of full saturation and value; the hue is worked out from the user's id (its FNV hash, modulo 360), so a user always has the same one, on every page. The name shows over a cursor while it is hovered (in the code editor over a selection too, as Monaco's hover), in the simple editor also after a tap on it, and while Right Ctrl is held (shortcuts.ts marks the page with `key-hints-shown` then); it is written in black or white, whichever can be read on the color.

### On or off

Auto-save is **on by default**. It is the option `autoSave` (see [The options](../preferences/options.md)): turning it off with the button is kept in the browser as a local preference, for every file, and `?autosave=true` or `false` in the address chooses for that page only (see [URL parameters](url-parameters.md#options)), in the order of the options: forced option > URL parameter > local preference > user preference > option > inferred > default. Where a forced option or the address sets it, the button is disabled and says so, unless it would only start what is set to on anyway (after a restored draft).

The button is green only while the page is connected and edits the file live, so that green always means that changes are saved. It is yellow while it connects: when auto-save is turned on, after the connection was lost, and when the server hasn't answered a change for 5 s (SignalR itself takes up to 30 s to notice a connection that is gone without a word; until then, a page where nothing is typed still shows green). After 5 s of connecting it is red, and stays so until it is connected; it goes on trying. Its tooltip says the same. What is typed meanwhile is kept as a draft, and sent once the page is connected.

### Saving by hand

With auto-save off, what is typed is a **private draft**: nothing of it goes to the server, and nobody else sees it, until Save. That is for changes one isn't sure of yet.

Save names the **version** of the text it was made on: the header `X-Notes-Version`, the FNV-1a hash (`TextHash`) of the text as the page got it, with line breaks as LF (`FileVersions`). The page gets it with its options (`FileEditorOptions.Version`), and works out the next one itself from what it saved. The server compares it with the file under the lock of the file, right before it writes (or with the text in memory, while the file is edited live), and if they differ, someone else saved it meanwhile (another tab, another user, auto-save): it is refused with **412** and nothing is written. The page then shows a toast that stays until it is clicked: "Unable to save as that would overwrite changes made in another tab or by another user", with the link "Open current state in new tab" (the same address with `autosave=true`, or with `draft=false` where a forced option or the address turns auto-save off). The draft stays as it is. A save that names no version (a script, a page from before the check) is written as before, and logged (information).

Later, with the collaboration, a page whose file someone else edits live will say so at once (an info toast), and Save will still be refused as above.

A 32-bit hash can take two texts for the same version, about once in four billion changed files: then a save overwrites. That is the trade for a version the page can work out itself.

### Drafts in the browser

What isn't saved yet is kept in the browser, per file (`localStorage`, `notes.draft:<path>`): the text the changes were made on (and its version), and the text with them. Without auto-save that is whatever differs from what was last saved; with it, whatever the server hasn't confirmed yet. It is written a moment after each change (300 ms) and when the page is left, and removed once all is saved. So leaving or reloading the page loses nothing, and the browser's "leave this page?" prompt is gone; it only comes back where the browser can't keep the draft (storage full or blocked) or doesn't (`?autosave=true`, `?draft=false`).

When the file is opened again, a draft is restored, as made on its own text, and stays **private**: the page starts with auto-save off, whatever the option `autoSave` says (which stays as it is). From there either:

- **Save** names that text's version, so it is refused if the file changed since;
- turning **auto-save on** by hand merges the draft with the file as it is now, as after a lost connection, and sends it;
- **Discard**, the button of the toast that says the draft was restored, throws the draft away and loads the page again, so it shows the file as it is now (with auto-save as the option says).

The toast stays until it is clicked, or the draft is edited, saved or sent (then discarding it is no longer the question). Even what auto-save hadn't sent yet when the page was left (offline) comes back so, as a private draft: only that page's own resending after a lost connection sends it on its own. A page opened with `?autosave=true` or `?draft=false` (the ways to the current state) leaves the draft alone: it neither shows nor changes it. Every tab of the file shares the one draft, so two tabs with unsaved changes of the same file keep only the last one written. A file renamed or moved leaves its draft under the old path.

## The live preview

The preview of a markdown file follows the file while it is open, for logged-in users and the file as it is now (not an earlier state): `LivePreviews` on the server, `markdown-live.ts` on the page. Each block at the top of the preview comes after a marker, `<!--block-->` (`MarkdownAssets.BlockMarker`; the text can't make one itself, as raw HTML is shown as text), and `MarkdownRenderer` gives the HTML of each block (`RenderedMarkdown.Blocks`).

| Method | Does | Answers |
|---|---|---|
| `WatchPreview(version)` | The page shows the preview of the file it has open (`EntryPath`), as `version` (`RenderedMarkdown.Version`, on the page as `data-version`; that of what is shown, not of the text, as files put in place and references change without it). Called each time it is connected (again). | `{ ok }`, and if it is another by now (changed before the page connected, or while its connection was lost) also `{ blocks, version }`: all of it, which the page puts in place of what it has. `{ ok: false }` for no markdown file, or one it may not read. |

| Message | Told |
|---|---|
| `previewChange` | The blocks that changed since what the page was sent last: `{ from, remove, insert, shift, version }`. The blocks from `from` on, `remove` of them, make way for the HTML of `insert`; the lines (`data-source-line`) of the blocks after them move by `shift`, which only changed lines (`PreviewChange`). |

The file is rendered again when it changes while edited live (`LiveDocuments.TextChanged`) and when it is written (`FileContentsWriter.Written`: a save, or a write of a file edited live): at once if it wasn't for `UpdateEvery` (500 ms, the app's clock), otherwise once that has passed, with whatever changed meanwhile. A change that only moves blocks to other lines (lines added above them) doesn't send them again. Each page is sent what changed since what it was sent last, which the server keeps per page; who may no longer read the file (checked with the browser's unlocks on each send) is sent nothing more. A change made outside the app isn't noticed here (as with editing live). What comes in is rendered by `markdown.ts` as the rest is (math, diagrams, abbreviations), which loads KaTeX and mermaid when the page didn't have them yet.

## Open tabs

The button in the navbar (every logged-in user's page) opens the list of open tabs (`?fragment=open-tabs`, `_OpenTabsModal.cshtml`), which is fetched again whenever the server tells that it changed (`OpenTabsLiveUpdates`, message `openTabs`; `_OpenTabs.ts`). A tab is a page of an entry with its id (`LiveConnection.PageId`), however many connections it had; the app's own pages (login, errors, …) aren't listed, so their addresses and IP aren't sent anywhere: an admin sees every user's tabs, a group per user that can be collapsed, their own first; anyone else only their own, without the group. Each card says:

- the entry the tab has open (`&path=`, as above), as a link, with a pencil while the tab edits it live (auto-save on: it joined the file, `LiveDocuments.EditingPages`);
- when it was loaded (`&opened=`, milliseconds since 1970, the same for all its connections; never later than now), the page's own word;
- when it last changed something: a live edit or a save made from it (the save names the page with `X-Notes-Page`), kept by `OpenTabs.RecordChange` in memory for a day, and told at most every 5 s (`OpenTabs.TellChangesEvery`) rather than on every key;
- its IP address (as the proxy in front of the app says, Program.cs), shown once clicked or while Right Ctrl is held. Where it is (from the address) is still to do.
- × to close it, also on the tab the list is open in ("This tab": to go on in another tab without auto-save).

The button shows how many tabs the list has instead of its icon while Right Ctrl is held, and for a moment when the number changes (smaller with more digits, so the button keeps its size).

An admin sees **Lock** (or **Unlock**) at the group of each user who isn't an admin, and a "locked" mark at a locked one (`isLocked`): the hub's `SetUserLocked(userId, locked)`, which answers `{ ok, kept }` (`kept` false: Keycloak didn't take it, it holds until a restart). See [Locked users](../administration/locked-users.md). The list is told again at once, and so are the user's own pages, which mark them next to their name and offer to load again.

**Closing a tab** (the hub's `CloseTab(userId, page)`) is allowed to its own user and to admins; the tab is looked up under the user named, so naming oneself closes nothing of anyone else. Every connection of the tab is told (`tabClosed`), and cut off 2 s later (`OpenTabs.ClosedAfter`) if the page hasn't stopped it itself: closing at once could cut off the message, and the page would connect again. The page stops its connection for good (`live.stop()`) and is covered by "Closed by another session" with **Reload**, a GET of its address, which loads it as a new tab; its title becomes "(closed)". A closed tab that connects again (it missed the message) is told again; that it was closed is kept a day. Closing is no logging out: the user's other tabs and their session stay.

### Who else has an entry open

Each page of an entry is told who else has it open, and the page of a directory also which of its entries other users have open (`EntryViewersLiveUpdates`, message `entryViewers`): `{ here: [ user ], entries: [ { entry, users: [ user ] } ] }`, each user `{ userId, name, displayName, color, editing }` (`displayName` and `color` from their [profile](../preferences/layers.md#a-users-preferences), shown in place of the name, which is then the tooltip; the color also marks their cursor in a file edited live), an entry by its name. `here` is shown in a card at the bottom of the page: "Also here:" with those who look at it, and "Editing here:" with those who edit it live, except in the editor of a file, whose own card ("Also editing:") has them. A folder counts a tab on anything inside it too, and `editing` says that one of the user's tabs there edits its file live. The listing shows up to three names after the entry's name (a pencil at those who edit, the rest as "+n", all of them in the tooltip), in the table and in the media grid; not in a view of an earlier state. It is sent again when a page opens or closes and when one starts or stops editing; the page of a file gets no `entries`.

A tab counts only where both may see it: its own user may open what it says it has open (so a page can't claim to be where its user couldn't be), and so may the page's user, with every entry from the directory down to it listed for them. The page's own user isn't told of their own tabs (the list of open tabs has those).

## Recently opened

What a user opened last (specified in [The listing](../preferences/listing.md#recently-opened)) is known from the live connections, in `src/Notes/Features/RecentlyOpened`:

- `TabSessions` keeps the last entry of each [tab](#the-tab-of-the-page) of a user, open or closed, in memory, the last 100 tabs per user. A page that connects is where its tab is now. It was opened when it connected first, by the clock of the app; only what a page that was open before the app started says itself (`&opened=`) counts, so that a restart keeps the order.
- `RecentlyOpenedLiveUpdates` tells the page of each directory (message `recentlyOpened`) the paths of what belongs there, the latest first, at most 50. Whether the user may open and find each entry is checked each time.
- The section is an [extra](components.md#extras) (`?fragment=recently-opened&max=&tab=`), which the page only has if there may be something to show (`RecentlyOpenedEntries.MayHaveSome`). It is fetched once the page is there, and again when the message has other paths than it shows.
- It shows as many of them as the option says (`max`, `data-max-entries`): the option may come from the page's address, which the connection doesn't know.

The page says which tab it is in when it fetches the list (`tab`), and the entry that tab showed before is left out: the server may not know yet that the tab went on to this page. A [peek](components.md#the-peek) is a tab of its own.

## What the page does with requests

Whatever the user does is still a request to the page of the entry (`POST ?operations=cancel`), with its antiforgery token and the checks of its action. The page doesn't wait for that request to tell it the outcome when the server tells it anyway: the list of operations shows a cancelled one as the next message has it.

## Testing

`LiveClient` (`tests/Notes.Tests.Common`) connects as one of the test users, as a page does, and keeps the last message of each name; `WaitForAsync` waits until one holds what the test expects, moving the app's clock meanwhile where the message only comes with time. `LiveConnectionTests` covers who may connect, `OpenTabsTests` the list of open tabs and closing them, `EntryViewersTests` who else has the entries of a directory open, `RecentlyOpenedTests` what was recently opened (`RecentlyOpenedUiTests` the id of the tab), `LockedUsersTests` locking users (with `TestUserLocks` in place of Keycloak), `LiveConnectionsTests` (unit) the timeout of a send. `LivePreviewTests` covers the live preview (`PreviewChangeTests`, unit, what is sent of a change; `LivePreviewUiTests` the page).
