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

What only says how something ended, once, may still be asked of the server once when a page learns that it ended (no longer in the list): the mark an archived folder ended as (`?zipping`), whether one was unzipped (`?unzip`). That is one request for what the user waits for, not asking again and again.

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

## What the page does with requests

Whatever the user does is still a request to the page of the entry (`POST ?operations=cancel`), with its antiforgery token and the checks of its action. The page doesn't wait for that request to tell it the outcome when the server tells it anyway: the list of operations shows a cancelled one as the next message has it.

## Testing

`LiveClient` (`tests/Notes.Tests.Common`) connects as one of the test users, as a page does, and keeps the last message of each name; `WaitForAsync` waits until one holds what the test expects, moving the app's clock meanwhile where the message only comes with time. `LiveConnectionTests` covers who may connect.
