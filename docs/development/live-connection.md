# Live connection

How the server tells the pages what happens while they are open, so that no page has to ask again and again ([principle 14](principles.md#14-the-server-tells-the-page-doesnt-ask)).

## What it is

Every page of a logged-in user connects to `/_/Live` (at the address of the app's pages, `Config:AppPath`) once it is loaded, and stays connected while it is open. The connection is [SignalR](https://learn.microsoft.com/aspnet/core/signalr/introduction), over a WebSocket wherever one can be had. Where a browser, proxy or firewall doesn't allow one, SignalR falls back to server-sent events, and then to long polling: the page is still told rather than asking, only the way the messages travel is slower. The scripts don't notice the difference.

- On the server it is `LiveHub` (`src/Notes/Features/Live`), which only keeps track of the connections (`LiveConnections`). What is sent is up to the features.
- In the page it is `live.ts`, in the head of every layout (`_Head.cshtml`) after SignalR's client (`wwwroot/lib/signalr`, LibMan). It gives the other scripts `live.on`.
- Pages of users who aren't logged in don't connect (the head has no address for them), and `live.on` does nothing there.

A lost connection is made again by the page, waiting longer each time (up to half a minute) and never giving up. The server also closes connections on purpose: once the access token of the session runs out, so that connecting again checks the session (see [Sessions](../administration/sessions.md)), and all of them when the [kill switch](../administration/kill-switch.md) is pulled. Who may connect, and what a connection may be told, is in the [security specification](security-specification.md#the-live-connection).

## Telling the pages something

A message has a name, and data that is sent as JSON (camelCase, like the answers of the actions). A feature that tells the pages about something:

1. Sends it to each connection whose user may know of it, decided as for a request of that user: `LiveConnections.Open` has every connection with its `User`, and the access checks run inside `PasswordLocks.WithUnlocks(connection.Unlocks)`, so that what the browser has unlocked counts. Then `LiveConnections.SendAsync(connection, "name", data)`. Never one message to everyone.
2. Sends what is current to a page as soon as it connects (`LiveConnections.Connected`), so that the page needs no request of its own to start with. A page that connects again is a new connection, which gets it again.
3. Sends again when it changes, and only then: what was sent to each connection is compared with what would be sent now. Something that changes all the time (how far work got) is sent at most every so often, by the app's clock (`TimeProvider`), so that tests move a fake clock instead of waiting.
4. Gets a row in the [security specification](security-specification.md#operations) that says who gets the message and what it holds.

`LiveUpdates` (`Features/Live`) does 1 to 3: a feature derives from it (a hosted service) and says the message's name, what one connection is told (`DataFor`, run with its browser's unlocks), what wakes it (`ListenToChanges`, events of the feature) and whether something moves on by itself (`IsMoving`: then it is told again every `LiveUpdates.ProgressEvery`, a second). Telling a page that something ended needs an event once it has: a feature whose work is a storage operation can listen to `StorageOperations.Changed`, unless what the page is told is only there after the operation ended (an archive made to be downloaded: `PreparedArchives.JobsChanged`).

The messages there are:

| Message | Told | Listened to by |
|---|---|---|
| `operations` | The storage operations that run (`OperationsLiveUpdates`) | `_Operations.ts` |
| `selection` | The user's selection, as `GET ?selection` answers (`SelectionLiveUpdates`) | `_SelectionBar.ts` |
| `archives` | The archives being made for the user, and those made lately (`ArchiveLiveUpdates`) | `_ArchiveModal.ts` |
| `archivedFolders` | The archived folders being unzipped or zipped (`ArchivedFolderLiveUpdates`) | `_Unzipping.ts` |
| `uploadUnzips` | The uploaded archives being unzipped, and those unzipped lately (`UploadUnzipLiveUpdates`) | `_UnzipMark.ts` |
| `operationEvent` | A storage operation began or ended (done, stopped, failed) at the page's entry, inside it or above it (`OperationNotifications`): sent once as it happens, not as state | `_Operations.ts` (a toast) |

What only says how something ended, once, may still be asked of the server once when a page learns that it ended (no longer in the list): the mark an archived folder ended as (`?zipping`), whether one was unzipped (`?unzip`). That is one request for what the user waits for, not asking again and again.

### What the page has open

The page also says which entry it has open when it connects (`&path=`, its virtual path; none on the app's own pages), as `LiveConnection.EntryPath`. It is the page's own word: it only picks, among what the user may know anyway, what concerns that page. A message that is for the pages of an entry (`operationEvent`) goes to the connections whose entry is the one concerned, inside it or above it, and whose user may see it.

A storage operation says how it ended (`RunningOperation.EndAs`: done, stopped, failed; done unless said otherwise, stopped if it was cancelled), and what else it works on besides its own path (`alsoAt`: what a move or delete takes), for the pages that have that open.

### Work that is kept while the page is open

The page names itself with a random id when it connects (`live.pageId`, the same for all its connections). A request for work that should go on only while the page waits for it sends that id along (`live.pageHeaders()`, the header `X-Notes-Page`), and the work counts as wanted while a connection of the same user has it (`LiveConnection.PageId`). An archive being made is the one so far: without it, it would have to be asked about to be kept.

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
| `LeaveDocument()` | Auto-save turned off. | — |

And it is told:

| Message | Told |
|---|---|
| `documentEdit` | Every applied change, to every page that edits the file, the one that made it too (which confirms it): `{ version, ops, page, seq, hash }` |
| `documentClosed` | It can no longer be edited live (its file was renamed, moved or deleted): `{ text }` |

**A change** is a walk through the whole text (`TextOperation`, the same in `text-operation.ts`): a positive number keeps that many characters (UTF-16 units, as the browser counts them), a negative one deletes, a string is inserted (as ot.js writes them). The server applies the changes in the order they come and numbers the versions. One made on an older version is first moved behind the changes since (`Transform`); the page does the same with what comes in while its own changes are on their way. Each page has one change on its way at a time; what is typed meanwhile waits and goes as one when that is confirmed. Every page ends with the same text, which the `hash` (FNV-1a of the UTF-16 units) checks: a page whose text differs joins again and takes the server's. Working it out goes through the whole text, so a change only has one where the server goes through it anyway (it added or removed lines, see below); otherwise it is null. Joining and Ctrl+S always have one.

**Nothing is lost when the connection is.** Each change of a page has a number (`seq`, per page id, which stays when it connects again), and the server applies each number once. When the page connects again it joins with the version it last got, is told what it missed (the server keeps the last 1000 changes), and sends again what wasn't confirmed. If the server doesn't know that version any more (or the document was let go of), it gets the whole text, and the page merges what it changed with it, as when it first joins: what it changed since it last saved (or loaded) is moved behind what changed on the server and sent.

**The text lives in memory** while pages edit it, with line breaks as LF (a file with Windows line breaks gets them back when it is written), by line (`LiveText`: line number → line), so that a change within lines only rewrites the lines it touches, not the whole text. A change that adds or removes lines isn't made in place (every line after it would get another number): the text is made anew from the whole of it, and written right away. Otherwise it is written 1 s after the last change, at least every 5 s while changes go on (`WriteAfter`, `WriteAtLeastEvery`), when the last page leaves, on `SaveDocumentNow`, and when the app stops; a crash loses at most those seconds. It is written as a save is (`FileContentsWriter`: under the structure lock, in one step), with everyone who changed it since the last write as authors in the history. It is let go of a minute after the last page left. While it is edited it holds a use of the archived folders it is in, so none is zipped meanwhile. A save of the file from a page without auto-save (`POST`, see below) made on the text as it is live is taken as a change of it (the pages get it) instead of being written past it; one made on an older text is refused. A page of the file that is loaded while it is edited live shows the text as it is live, not the file, which may be up to a few seconds behind.

Two tabs of the same user are two pages: each has its own changes, merged as anyone's.

### On or off

Auto-save is **on by default**. Turning it off is kept in the browser (`localStorage`, `notes.autoSave` = `false`), for every file. `?autosave=true` or `false` in the address chooses for that page only (see [URL parameters](url-parameters.md)).

### Saving by hand

With auto-save off, what is typed is a **private draft**: nothing of it goes to the server, and nobody else sees it, until Save. That is for changes one isn't sure of yet.

Save names the **version** of the text it was made on: the header `X-Notes-Version`, the FNV-1a hash (`TextHash`) of the text as the page got it, with line breaks as LF (`FileVersions`). The page gets it with its options (`FileEditorOptions.Version`), and works out the next one itself from what it saved. The server compares it with the file under the structure lock, right before it writes (or with the text in memory, while the file is edited live), and if they differ, someone else saved it meanwhile (another tab, another user, auto-save): it is refused with **412** and nothing is written. The page then shows a toast that stays until it is clicked: "Unable to save as that would overwrite changes made in another tab or by another user", with the link "Open current state in new tab" (the same address with `autosave=true`). The draft stays as it is. A save that names no version (a script, a page from before the check) is written as before, and logged (information).

Later, with the collaboration, a page whose file someone else edits live will say so at once (an info toast), and Save will still be refused as above.

A 32-bit hash can take two texts for the same version, about once in four billion changed files: then a save overwrites. That is the trade for a version the page can work out itself.

### Drafts in the browser

What isn't saved yet is kept in the browser, per file (`localStorage`, `notes.draft:<path>`): the text the changes were made on (and its version), and the text with them. Without auto-save that is whatever differs from what was last saved; with it, whatever the server hasn't confirmed yet. It is written a moment after each change (300 ms) and when the page is left, and removed once all is saved. So leaving or reloading the page loses nothing, and the browser's "leave this page?" prompt is gone; it only comes back where the browser can't keep the draft (storage full or blocked) or doesn't (`?autosave=true`).

When the file is opened again, a draft is restored (with a toast that says so), as made on its own text: without auto-save, Save then names that text's version, so it is refused if the file changed since; with auto-save, the draft is merged with the file as it is now, as after a lost connection, and sent. A page opened with `?autosave=true` (the way to the current state) leaves the draft alone: it neither shows nor changes it. Every tab of the file shares the one draft, so two tabs with unsaved changes of the same file keep only the last one written. A file renamed or moved leaves its draft under the old path.

## What the page does with requests

Whatever the user does is still a request to the page of the entry (`POST ?operations=cancel`), with its antiforgery token and the checks of its action. The page doesn't wait for that request to tell it the outcome when the server tells it anyway: the list of operations shows a cancelled one as the next message has it.

## Testing

`LiveClient` (`tests/Notes.Tests.Common`) connects as one of the test users, as a page does, and keeps the last message of each name; `WaitForAsync` waits until one holds what the test expects, moving the app's clock meanwhile where the message only comes with time. `LiveConnectionTests` covers who may connect.
