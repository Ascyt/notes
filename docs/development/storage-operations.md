# Storage operations

Long work on the storage (zipping, unzipping, copying, moving, deleting, making a download), how it is shown, how it is cancelled, and what happens when the disk is not as it was left. How zipping itself never loses anything is in [Zipped folders](zipped-folders.md); what admins set is in [Archived directories](../administration/archived-directories.md). What of this page isn't built yet is listed in [Not implemented yet](not-implemented.md#storage-operations).

Three rules stand behind all of it:

1. **Nothing is announced that doesn't happen.** An operation exists from when its work begins, not from when something looked whether there is any.
2. **What can't be explained isn't touched.** The disk can be changed outside of the app (by hand, by a sync tool, by `git checkout`). Where that leaves more than one meaning, nothing is moved, replaced or deleted: the directory [needs attention](#directories-that-need-attention), which is shown where it is, not only in the log.
3. **Whatever runs can be cancelled,** at every step up to the one that can't be undone, and says which step it is in.

## When an operation begins

An operation is in the list (`StorageOperations`, the hard drive button) from when its work begins:

- **Asked for by a user** (a move, the zip button, a download): at once, also while it waits. The user waits for it, and it says what it waits for.
- **Started by the app** (the idle job, leftovers at the start): once everything is checked that could keep it from being done, and nothing is waited for any more. For zipping: the directory is still unzipped, it and those unzipped inside it are idle, its lock is free, its password is in memory if it needs one, and it has no [problem](#directories-that-need-attention) that stops it. What doesn't pass is left for the next run, without an operation.

**Work that is part of another operation** (the zipping that a move needs, a directory unzipped for a copy) belongs to that operation (`StorageOperation.PartOf`, passed along as `OperationContext`). In the list it is shown under it. It has no toast of its own, and is cancelled with it, unless something else waits for the same work by then (a page that opened the directory).

## Toasts

A toast says that an operation began, and another how it ended, to the pages at the entry, inside it or above it, whose user may see the operation ([Live connection](live-connection.md)). That includes the operations of other users and of the app: what uses the disk is worth knowing.

- **Began:** what, where and by whom ("Zipping /docs/vault: started by the app"). It is told once there is work to do (`RunningOperation.Announce`), not while the operation is only checked or waits (unless its page is [answered before it ends](#going-on-without-the-page)). What ends before that has no toast at all: a move that is refused is only answered, a directory that is unzipped already isn't unzipped again.
- **A rename** isn't told: it is done at once, also of what holds unzipped archived directories.
- **Who started it** is told how it ended on all their pages if the page that asked for it was [answered before](#going-on-without-the-page), then also why it failed.
- **Ended:** how, and what came of it: the size before and after for zipping and unzipping ("Zipping /docs/vault: done, 1.2 GiB to 310 MiB"), the size of a download, the number of entries for the others.
- **Stopped** says why: cancelled (by whom), opened meanwhile, in use, or its password isn't in memory.
- **Failed** says why, as far as the user may know ([principle 4](principles.md#4-nothing-about-how-the-site-is-run-is-shown-to-users)), and leads to the directory. Only admins are told that the disk is full, or that the log says why.
- **Several directories in one go are one toast** (`OperationBatch`). A run of the idle job, the archive button and the lock button each tell once that they began and once how it ended ("Zipping 12 directories: started by the app", "Zipping 12 directories: 11 done, 1 failed"). Only those the user may see are counted; a single one is named.
- **The same failure is told once.** What the idle job tries again every minute is told again only when it fails for another reason, or worked in between. Until then the directory shows it (see [below](#directories-that-need-attention)).

## Steps and bars

Every operation is a row of steps, known when it begins. The bar is how far **the current step** is, from 0 to 100 %, and starts again with each step; which step it is stands before it:

> Step 3 of 5: Checking the new archive: 120 of 340 files (35%)

There is no bar for the whole operation: how long one step takes compared to another depends on the files and the disk, and can't be told beforehand.

| Operation | Steps |
|---|---|
| Zipping a directory | Counting, writing (and encrypting), checking, replacing the old archive, deleting (or overwriting) the unzipped copy |
| Unzipping a directory | Unzipping, putting in place |
| Copying | Unzipping the archived directories in it (if any), checking, copying, putting in place |
| Moving within a location | Checking, zipping what is unzipped in it (only if it [can't go along](#what-is-unzipped-goes-along)), renaming |
| Moving to another location | Checking, zipping what is unzipped in it (if anything), copying, putting in place, deleting the originals |
| Deleting, renaming | Checking, deleting or renaming |
| Making a download | Unzipping the archived directories in it (if any), zipping what goes in as it is kept (if anything), counting, writing |
| Downloading as it is kept | Zipping (if it is unzipped), copying the archive |
| Unzipping an upload | Counting, unzipping, putting in place |
| Deleting leftovers | Counting, overwriting and deleting |
| Changing the items of a list | Checking the items (and writing the changed ones), putting them in place |
| Turning archiving off | Zipping the archived directories unzipped in it (if any), unzipping (if it is zipped), putting in place, moving the entries back |

- **The number of steps never changes while it runs.** It is that of the kind of operation: a step that has nothing to do ("if any") is passed at once.
- **What a step counts** is bytes where their number is known (writing, unzipping, copying), so that one big file moves the bar too, otherwise files. A step that can't be counted (renames) shows a spinner in place of the bar.
- **A step that is work of its own** (zipping within a move) is one step of the outer operation; its own steps are shown under it in the list.
- **Waiting is no step.** It shows the hourglass in place of the bar, and what it waits for: the title of the operation that holds what it needs, or that the directory is in use.
- Where there is little room (the mark in the listing), the step is written short ("3/5") next to the bar.

`WorkStatus` has the step's number and the number of steps, and its fraction is that of the step (null where it can't be told). Nothing else tells how far something got: no code works out a share of a bar. In the code, all of an operation goes through one `WorkProgress`, made with its steps (`WorkSteps`): the code that does the work says which step begins and how much of it there is, and adds what is done.

## Cancelling

Cancel is in the list of operations and, where the page is covered while it waits, in the cover itself, as nothing under the cover can be reached.

- **It works while it waits too**, for a lock, for a directory in use, for its turn. (A request that goes away still cancels nothing: an operation is carried out unless someone says otherwise.)
- **It works within a step**, also in the middle of a file, and for everything that is part of the operation.
- **No step is begun after it.** Nothing is zipped again for an operation that was cancelled: a directory that was unzipped for it stays so until it is idle.
- **Past the step that can't be undone it finishes.** That is from when the new archive takes the old one's place, the copies are put in place, or the originals are taken away. Cancel is disabled then, and says why ("Almost done: it can't be cancelled any more").
- Cancelled, everything is as it was before, except that a directory that was unzipped for it stays unzipped.

The request of a page that waits for its answer names the operation it starts by a new id (the header `X-Notes-Operation`, a UUID), so that the page can show and cancel it before it is answered. An id that a running operation has already isn't taken: the operation gets another. The page is told of it like of any other (the live message `operations`), and may cancel it by the same rule. A cancelled one is answered with 409 and says that it was cancelled.

In the code, `WorkProgress` is also what stops the work: waits (`EntryLocks.EnterAsync`, the gate and the uses of an archived directory) end with its token, the work asks it between files and within them, and `WorkProgress.Finish` is the point from which it can't be cancelled. Either the cancelling or that point comes first, never both.

## Going on without the page

A big copy, a move to another location, deleting many files, [turning archiving off](#turning-archiving-off) and [changing the items of a list](#changing-the-items-of-a-list) can take long. The page that asks for one isn't held up by that:

- **The answer comes when it is done, or a second after its work began**, whichever is first (202 then, with `{ "operation": <id> }`; for a configuration or a definition, its text). What is small so is done when the page has its answer. It also comes after a second if the operation waits for another one.
- **What is refused is in the answer**, however long finding out takes: the page stays covered while it is checked, as it may have to ask for a password.
- **Only who asks for it is answered early** (`Prefer: respond-async`, as for a download). A program that doesn't is answered once it is done.
- **From then on it doesn't belong to the request.** It goes on if the page is closed, with the user, the permissions and the unlocked passwords of the request.
- **Who started it is told how it ended on every page they have open**, also elsewhere, and why if it failed, as the answer would have said it.
- **The selection** is let go of and emptied with the early answer, so that something else can be selected. If the transfer then fails or is cancelled, what it was is selected again, unless something else is by then.
- **A configuration that turns archiving off** is saved with the early answer. If turning it off then fails or is cancelled, it is put back, as it would have been before the answer. Nobody can have changed it meanwhile, as its directory is locked.
- **When the app stops,** what can still be cancelled is, and it waits for what is past that (as long as the host lets it). What a crash leaves is as for any other.

In the code, `OngoingWork.RunAsync` runs the work and decides when to answer.

### What is locked meanwhile

Only what it works on (`EntryLocks`):

| Operation | Locked from beginning to end | Only while entries are put in place or taken away |
|---|---|---|
| Copying | What is copied, and the names it gets | The settings of the target directory |
| Moving | What is moved, and the names it gets | The settings of the target directory and of those it was in |
| Deleting | What is deleted | The settings of the directories it was in |
| Turning archiving off | The directory | |
| Changing the items of a list | The directory | |

- **Everything else goes on**, also in the same directories: creating, uploading and saving, other copies into the same directory. What is locked can be opened and read, but not changed. (A zipped directory whose archiving is turned off can only be opened once that is done: until then its page shows how far it got.)
- **With [redirects](../usage/organizing.md#selecting-redirects)** for everyone among what is moved or deleted, all settings that change are locked from beginning to end, those of the directories of the redirects too. Taking those at the end could wait for an operation that waits for this one. Redirects alone are no storage operation: it locks the settings, writes them and is done.
- **A new entry** locks its name and the settings of its directory, not the directory. (Below `onLowestLevel` it locks the directory, as that may become archived with its first file.) A name that something is being copied to counts as taken: an entry the app names itself gets the next number.
- **The settings of a directory** decide for all that is in it, so they can't be changed while something is copied into it.
- **What is asked for and needs something locked waits 5 s**, and is then refused (409), naming the operation that has to end first. That is so for creating, saving a file and saving settings. An operation (a rename, another transfer) waits as long as it takes, as it can be cancelled.
- **Taking the settings at the end** goes ahead of what waits for the whole directory: that waits for this operation, so waiting behind it would never end. What holds settings waits for nothing else.

### Where it is shown

In the listing of a directory, each entry an operation works on has the bar of that operation after its name. What is on its way into the directory is listed above the entries, with its bar. Only entries the user may know of are told (for one on its way: where it comes from). Once the operation is done, the listing is loaded again, with the selection as it is. While a dialog is open, something is uploaded or a name is being typed, it is loaded again after that.

In the code, `StorageOperation.Entries` are what it works on, `OperationsForPages` picks those of the page, and `_EntriesInWork.ts` shows them.

## Switching them off

An admin can [switch off](../administration/kill-switch.md#the-switch-for-storage-operations) all storage operations. The kill switch does so too.

- **What runs** is cancelled, as by Cancel, with everything that is part of it. What is past the step that can't be undone finishes, with its parts. If it falls back to a way that can be cancelled again (a rename that turns into a copy), it stops there.
- **What is begun while they are off** is cancelled before it does anything, and isn't announced. That holds for every operation, as it is done where they begin, so a new kind can't be forgotten.
- **What is asked for** is refused before that, with 409 and the reason, and nothing is taken or changed: the selection stays, the configuration isn't saved. That is so for a copy, a move, a delete, a rename, a download, the zip buttons, solving a problem, changing the items of a list (its definition alone can be saved), and saving a configuration that changes whether or how a directory is archived.
- **Stopped by the switch isn't cancelled by a user.** Who cancels something doesn't want it; the switch only puts off what the app does by itself. An uploaded archive so stays marked as to be unzipped, and turning archiving off is tried again as if it had not been cancelled. The toast says "stopped, as storage operations were switched off".
- **What is on the disk isn't brought in line with the configurations** while they are off: no directory becomes archived or an ordinary one, which would be moving it. Only what a crash left half done is put right at the start, as always, as nothing could be read otherwise.
- **Switched on,** uploaded archives that waited are unzipped. If any directory was left as it was, all of them are looked at again, under the locks of all locations, as by the soft restart.

In the code, `StorageOperationsSwitch` holds the state, and `StorageOperations.Begin` asks it. `StorageOperationsResumer` does what is left once it is on.

## Moving, renaming and deleting without unzipping

What is in an archived directory is checked as for any directory: every entry in it, by its permissions, passwords and locks ([Security specification](security-specification.md#archived-directories)). For a move, a rename or a delete nothing of it is unzipped. The checks need only the names and the configurations, which are read from the archive, in memory:

- The names are in the archive's index. The `.config.json` files are unpacked in memory, never written to the disk. Only they are unpacked. (A 7z of another program may pack its files together: such a one is read up to the last of them.)
- An encrypted one needs its password. If it isn't in memory, it is asked for before anything begins, as for opening it.
- **An archived directory inside it** is an archive within the archive. That one alone is unpacked into the app's data (`_/temp/zipping/checking`), read in the same way and deleted, overwritten first if one around it is encrypted. (Encrypted only by itself, it is as unreadable there as it was.)
- What can't be read (damaged, another password) fails the check; nothing is moved. So does one inside another that [needs attention](#directories-that-need-attention), for what that problem forbids.
- What is read is kept only for the operation. The gate of the directory is held from the check until it is done, so the archive can't change in between.

In the code, `ZippedContentsReader` reads the archives, and what it read (`ZippedContents`) is shown on the flow of the check as if it were unzipped (`EntryLocations.Show`). The planner, the permissions and the password locks so run the same code for a zipped directory as for any other.

A directory that **is unzipped** is checked in its copy. A **copy** does unzip it, as what is in it becomes an ordinary directory.

### What is unzipped goes along

A rename, a delete and a move within a location zip nothing. The unzipped copies of what they take go along, so they are done at once, however large the directories are, and need no password. All the copies of an entry are in one directory (`_/temp/unzipped/<its path>`, those inside another copy in that), so taking them along is one rename.

1. A zipping that only saves space (the idle job, the archive button) is stopped, as by opening the directory. The gates of all archived directories at or in the entry are held, also those of where it goes, and what uses them is waited for (30 s at most, then it fails as in use).
2. A marker in `_/temp/zipping/moving` names where the entry is and where it goes. The histories of the copies are committed and closed.
3. The copies are renamed to where they go. If one can't be (a file in it is open), nothing has changed.
4. The entry itself is moved. Then **the copies follow the entry**: if it didn't move after all, they are renamed back.
5. They are mounted where they are now, and the marker is deleted.

After a crash, the start does the same: the copies go to wherever the entry is.

- **Deleting:** the copies are put next to the marker instead. Once the entry is gone they are deleted, those of an encrypted directory overwritten first, behind the answer (as [leftovers](#steps-and-bars)). As long as the entry is there, they go back.
- **The passwords in memory** that encrypted directories are zipped with go along, and so does what the browser unlocked inside them.
- **Zipped first**, as an archive goes from one place to another whole, is still what moves **to another location**, and what is moved without something in it (entries the user doesn't know of).

In the code, `UnzippedCopyMover.WhileCarriedAsync` does this around the rename or the transfer, `FolderZipper.WhileZippedAsync` what is zipped first.

## Turning archiving off

[Turning archiving off](../administration/archived-directories.md#turning-it-off) unzips the archive if the directory is zipped, which takes long for a big one. Each directory that is turned off is an operation of its own ("Turning off archiving of /docs/vault"), with the steps above.

- **Saved by a user:** the save waits for it for a second, with the editor covered, and it then [goes on by itself](#going-on-without-the-page). For the directory of the configuration itself, the cover shows its operation, with Cancel. Cancelled or failed, the configuration isn't saved (409, saying why; put back if it was answered already), and the directory stays archived.
- **Several in one go** (`onLowestLevel` turned off, or `{ "enabled": false }` above the directories it archived): one toast tells them all (`OperationBatch`), and the save waits for them as for a single one. Each is cancelled on its own, in the list of operations. The configuration stays saved, whatever becomes of them:
  - **Cancelled:** that directory stays archived, and is turned off at the next start or soft restart (not by the job before, which would undo the cancelling).
  - **Failed** (a file of it open on the server, a name taken next to it): it stays archived, and is tried again, by the job every minute while it is unzipped, at the next start if it is zipped. The toast says how many were done and how many not ("Turning off archiving of 12 directories: 11 done, 1 failed").
- **By the app** (at the start, the soft restart, the job, after a configuration was changed by hand): once everything is checked that could keep it from being done ([above](#when-an-operation-begins)); several in one go are one toast.
- **What is refused before anything begins** (a [problem](#directories-that-need-attention) that forbids it, a name taken next to the archive) has no toast: the editor says so.
- **Waiting:** for the gate of the directory (a zipping or unzipping), then for what uses it (30 s at most, then it fails as in use). Those unzipped inside it are zipped first, as parts of it: their copies are in its `_/temp`, which doesn't go along.
- **The step that can't be undone** is putting its contents in place: once they are next to the marker that names the directory, they count, and what is left is finished, also after a crash. If an entry can't be moved back then, all of them are put back into its unzipped copy, and it stays archived (unzipped).

In the code, `ArchivingSwitch.TurnOffAsync` does it, with the operation's `WorkProgress`; `ArchivingReconciler.ReconcileAsync` begins the operations (and their batch) for what it turns off.

## Changing the items of a list

The items of a list [follow a change of its definition](../administration/lists.md#changing-the-items-too) in one operation ("Changing the items of /people"), with the steps above. Saving a definition without that is none.

1. **The definition that is saved now is compared with the new one** (`ListDefinitionChange`): which fields were renamed, are new or were removed. The dialog and the operation work this out in the same way, each from what is there at that time. If the definition was changed by someone else since the dialog was opened, nothing is saved (412).
2. **Every item is checked**, also those of the lists that [take their fields](../administration/lists.md#the-fields-of-another-list) from this one, under the locks of all of these directories, which are taken together. (If another list began to use the definition just then, nothing is saved, and it can be tried again.) It is checked: whether the user may open and change it, whether it follows the definition, and what its text becomes (`ItemMigration`). The new text is read again: if its fields aren't exactly those that were meant (a lone `::` further down in it that would end a field that is new, say), the item stays as it is.
3. **What it becomes is written** into the app's data (`_/temp/items`, on the disk the item is on), each item right after it was checked. Until all are, it can be cancelled, and nothing has changed.
4. **They are put in place**, then the definition. If one can't be (it is open on the server, or was changed there since it was checked), those that were are put back, and nothing has changed. A crash in between leaves items that are changed and a definition that isn't. The items as they were are in `_/temp/items` then, and in the history if there is one.

- **An item that is edited live** is changed in the editors that have it open, as by one more editor, after everything else is in place. If someone types in it just then, it is worked out again.
- **Everything else in the files** stays as it is, byte by byte: the line breaks, a byte order mark, the spaces.
- **It goes on without the page** like turning archiving off: the definition counts as saved with the early answer, and isn't if the operation then fails or is cancelled, which a toast says.

## On which disk

The root and every [bridge](../administration/bridges.md) may be on a disk of its own. Work on entries stays on the disk they are on, in the `_/temp` of their location: zipping, unzipping, overwriting, what a copy or an upload is put together in, what a delete takes away. So putting something in place is always a rename, which happens or doesn't, and a slow disk doesn't hold up another one.

**A move within one location is a rename.** Nothing is copied, whatever the size:

- Each entry is renamed from where it is to where it goes. At every moment it is whole, in one place or the other, also after a crash.
- If one can't be renamed (a file in it is open), those that were are renamed back, and nothing has changed.
- A directory that holds something that doesn't go along (entries the user doesn't know of, configurations they may not take) is copied, as between locations.
- A location that is itself spread over several disks (something else is mounted inside it) refuses such a rename. A file is copied then; moving a directory there fails, and nothing has changed. Make the other disk a [bridge](../administration/bridges.md) instead.

**A move from one location to another copies** into the target's `_/temp`. Before anything is put in place, every copy is written through to the disk, and its size compared with the original's. Only once all copies are in place and that is written through too are the originals taken away. A power cut at any moment leaves the originals or complete copies, never neither.

Only what was copied is deleted with the originals:

- If a file was changed on the server (not through the app, which holds its lock) after it was copied, nothing is moved, and the message names it.
- What came into a moved directory meanwhile, and what the app doesn't show as an entry (files next to an archive, a folder named `_`), stays where it is, in its directory.

What a crash interrupts is left in `_/temp/transfer` of both locations: unfinished copies, or originals whose copies are in place. If the directory held entries the user doesn't know of, they can be among the latter, so nothing there is deleted by itself.

## Uploads

A file is sent in parts, each a request of its own ([User input](user-input.md)), as neither the server nor a proxy takes a large one at once. The connection can be cut at any of them, and a proxy gives up on a request that takes too long (Cloudflare after 100 s) while the server still works on it. So nothing about an upload depends on whether an answer arrives:

- **The parts are collected on the disk the file goes to**: in `_/temp/user/<user>` of the root or of the bridge its directory is in. (Not in the unzipped copy of an archived directory, which goes away when that is zipped, but in the location around it, which is the same disk.) Putting the finished file in place is a rename, whatever its size. Only if the target is on another disk by then (the bridges were changed meanwhile) is it copied over first, before any lock is taken.
- **How far it got, the server says** (`?upload=<id>&state`). After anything that went wrong, and before an upload is continued, the page asks for it and goes on from there. It doesn't send again what is there already, also of a part that was cut off.
- **A part sent again replaces the one before it.** A request that was cut off on the way can look unfinished to the server for a long time. The new one ends it, and doesn't wait for it to time out.
- **A part never shortens what is there.** The parts of one upload are those of one file, so writing one again changes nothing. One that arrives late does no harm.
- **It only counts as whole at its full size.** The last part says how large the file is (`size`). If less is there, the upload isn't finished, and the answer says how much there is.
- **Putting it in place doesn't belong to a request.** Once the last part is there, it goes on by itself, also if the page is closed, with the permissions and unlocked passwords of the request that sent the last part, checked under the lock. No part is written any more from then on. The answer waits for it up to 15 s, and then says that it isn't done yet (202); the page asks again until it is.
- **How it ended is remembered** for an hour: the path the file got, or why it was refused. The last part sent again, or asking for the state, gets that. The file is never put in place twice.
- **Nothing that is whole is cleared as stale** while it waits to be put in place, however long that takes.
- **After a restart**, what was sent is still there, and the page goes on. Only how the finished ones ended is forgotten: the page then starts that file over, which begins with comparing it with the one that is there, and skips it.
- **What fails on the server** (an error on the disk) while it is put in place leaves the parts where they are, and is tried again with the next last part. What is refused is discarded.

**Whole directories, and several files at once.** The page sends each file on its own, with the directories it goes into (`folder`), which the server makes. Three are sent at once, as most of the time of a small file is waiting for answers.

- **The deepest first**, for `onLowestLevel`: a file waits until a file somewhere below its directory is in place (then something there is archived, and its directory never is), unless none is left to wait for. An archive that is to be unzipped counts as below its directory.
- **If the directory it goes into is archived and zipped**, it is unzipped first, as if the request were for that directory (`ArchiveGate`).
- **A file that is refused** doesn't stop the others. What fails otherwise (after trying again) does: nothing more is begun.
- **Whether a file is there already** is asked for each, but not in a directory that wasn't there when the upload began.
- **What is kept in the browser to go on with** is written once a second at most, as it can be thousands of files.

The page tries again by itself for about a minute, longer between each time, and says so. Then it stops with the reason, and keeps what was sent for **Upload** or for continuing later. It starts counting anew whenever the upload got further.

In the code, `UploadService` takes the parts, `UploadInProgress` is what is known of one upload in memory, `UploadPlacer` puts it in place, `upload-chunks.ts` sends one file, `upload-queue.ts` all of them in their order, `upload-files.ts` finds the files of what was picked or dropped, and `_Upload.ts` is the dialog, with its list (`upload-list.ts`).

## Passwords and existing archives

An archive can be there before the directory is turned on: put there from an as-is download or a backup, or left when the configuration was lost.

- **`_.7z` and `_.zip` are never entries of a configuration.** Saving the configuration of a directory that has one works as for any other.
- **The archive is tried when the configuration is saved.** With `"encrypted": true` and a password, an archive that is there and encrypted is opened with the password typed (its index, or its smallest file where the index isn't encrypted).
  - It opens: it is taken as the directory's archive, as it is. Nothing is unzipped or zipped.
  - It doesn't: the configuration isn't saved (400), and the editor says that the archive is encrypted with another password, or damaged. A change from a password in memory to a new one is the exception: the archive is unzipped with the old one first, as before.
- **The same password typed again is no change.** If it is right for the hash the configuration has, the hash stays, and nothing is unzipped.
- **An encrypted archive with `"encrypted": false`** isn't saved either (400): the editor says that the archive is encrypted, and to set `encrypted` with its password. Turning encryption off goes from there as always.
- **With `onLowestLevel`**, the archives of the directories below are tried too. Those that don't open are listed.

Only those who may save the configuration can try a password this way, so wrong ones don't count against the wait of the dialog.

## Directories that need attention

What the app finds and can't explain is a **problem** of the directory. While it has one, the app changes nothing that the problem is about, by itself or for a user.

| Problem | Found when | Still works | Refused until it is solved | Ways out |
|---|---|---|---|---|
| **Files next to the archive** | An archived directory holds anything but its configuration and archive | Opening it, editing in it, zipping it again. The files next to it are shown in none of it, only named by the problem | Moving, renaming, deleting it (or what it is in), turning archiving off | Put them into the directory (a taken name gets a number); delete them |
| **Archive that isn't turned on** | The configuration certainly says it isn't archived, and it holds an archive **and** other entries, or putting back what is in the archive failed | Everything with the other entries | Moving, renaming, deleting it | Unzip it into the directory (a taken name gets a number); turn archiving on (the archive is taken, and the other entries are then files next to it); delete the archive |
| **Password doesn't open the archive** | Opening it with the password that is right for the directory fails | Its configuration | Opening, moving, renaming, deleting it | Type the password of the archive: it is encrypted with the directory's the next time it is zipped |
| **Archive can't be read** | Opening an archive that isn't encrypted fails | Its configuration | Opening, moving, renaming it | Try again (once it was put back from a backup); delete the directory |
| **Archive changed while unzipped** | Before its archive is replaced, it isn't the one that was unzipped (its name, size or time differ), or another one was put next to it | Opening it, editing in it (the copy counts) | Zipping, moving, renaming, deleting it | Keep the unzipped copy (it replaces the archive); keep the archive (the copy is deleted, with the archive it was unzipped from if that is there too) |
| **Unzipped copy is gone** | The directory is unzipped, and its copy isn't there, or is there without anything that was in it | Opening it: the archive counts again | Nothing | Confirm: what was changed since it was last zipped is lost |
| **Waits for its password** | It is unzipped and encrypted, is idle, and its password isn't in memory | Everything | Nothing; it stays readable on the disk | Unlock it |
| **Last operation failed** | Zipping failed (a file in use, no space left) | Everything | Nothing; the idle job tries again | Try again; solved by itself once it works |

- **A directory turned off in its file** that holds only its configuration and its archive is no problem: it is unzipped into place, as always. Every name is compared before anything is moved, and the archive is deleted last.
- **Files next to an encrypted archive** may be what it was to protect. They are never put into the history of the directory around it, and are overwritten before they are deleted.
- **Same contents:** for files next to the archive, the problem says which of them are in the directory with exactly the same contents. Deleting those loses nothing, and is still only done when asked for. The page compares up to 64 MiB by itself; more only with a button, as it reads all of them from the disk.
- **Archive changed:** the size and time of the archive as it was unzipped are kept with the copy (in its `_/temp`, which never goes into an archive), so that a restart doesn't forget them. A copy without that record isn't taken for the one that was unzipped: something was deleted in it on the server, and it never replaces the archive without asking.
- **Unzipped copy is gone:** a directory in its place that holds nothing but what the app makes anew there (its history) counts as gone too. That history is set aside like that of a directory that was turned off, and the archive is unzipped again. One that was emptied on the site still has its record, and is zipped empty.
- **A directory whose archive can't be read** is deleted by an admin without looking into it, also with the directory around it. Nobody else can delete it.
- **An archive that doesn't open isn't tried again** by everyone who comes by, only once it is another file, the password of the directory is another one, or an admin tries again.
- **No problem is shown for an archive that was deleted** while the directory was zipped: nothing tells that from a directory that was turned on while it was empty.

### When they are looked for

At the start and by the soft restart, by the job that looks for configurations changed by hand (every 10 minutes), when the directory is opened, and before every operation that takes it. What is found is kept in memory and looked at from there: the listing reads nothing more from the disk for it. A problem that is gone is taken away the next time it is looked for, whoever solved it.

### Where they are shown

- **In the listing and the breadcrumb:** a yellow triangle after the directory's name (red if it can't be opened), with the problem as its tooltip.
- **On the page of the directory:** a message above the listing that says what is wrong and, for admins, which files it is about, with a button for each way out. A directory that can't be opened shows only that.
- **In the list of operations:** a part "Needs attention" under what runs, with a link to each. The hard drive button is there while there is any, with a mark, also when nothing runs.
- **As a toast,** once, when it is found while pages of it are open.

### Who may do what

- **Who may read the directory** (as if no password locked it) is told that it needs attention and which problem it is, in general words. Names of files, sizes and times are told to admins only.
- **Solving is for admins** (403 otherwise), but for unlocking, which is for whoever knows the password.
- **A way out that deletes something says what** and asks first. It is refused (409) if what is on the disk is no longer what the page showed.
- Solving holds the lock of the directory and its gate from looking again until it is done, and is an operation like the others, with steps and Cancel.

## Order of building

1. Toasts and when an operation begins, existing archives and their passwords, comparing names before archiving is turned off. Each stands alone.
2. Steps and bars, then cancelling everywhere.
3. Directories that need attention.
4. Moving, renaming and deleting without unzipping. (Moving within a location by renaming, and writing copies through to the disk, was built ahead of its turn.)
5. Turning archiving off as an operation.
6. Slow operations going on without the page.
