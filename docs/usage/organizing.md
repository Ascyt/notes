# Organizing

Everything here needs to be logged in, and permission for it (see [Permissions](../administration/permissions.md)), and nothing it touches may be [locked](../preferences/locks.md). A control that can't be used is grayed out, and hovering it says why.

## Creating

The plus below the subdirectories creates a subdirectory (`n`), the one below the files a file (Shift+N). Where a directory has no subdirectories or no files, that group has no header, only its plus with **Create directory** or **Create file** next to it; for whoever can't create anything there, the empty group is left out. A new entry is named after the current date and time, for example `2026-11-09_14-30` or `2026-11-09_14-30.md` (another format can be set, see [Names of new entries](../preferences/listing.md#names-of-new-entries)); a new file opens in the editor right away. In a [list](lists.md#a-new-item), it has the fields of the list already. A name that is a [redirect](../preferences/redirects.md#redirects-and-names) of the directory can't be given to an entry. It can be renamed whenever.

An address can do the same, for a bookmark: `/docs?new-file` makes a file in `docs` as soon as it is opened, `/docs?new-directory` a directory, and `/docs?new-directory&new-file&edit` a directory with a file in it, opened in the editor (see [URL parameters](../development/url-parameters.md#creating-by-an-address)).

## Uploading

The upload icon (or Alt+PageUp) opens a dialog that asks what to upload into the directory: files (`u`) or a [whole directory](#uploading-directories) (`d`). Dropping files or directories onto the page opens it too, with those in it. A list of the files shows first, and more can be added to it; how far the upload is shows below it, and stays in view while the list scrolls. Files of any size can be uploaded: they are sent in parts, up to three files at once. If the connection is lost for a moment, it goes on by itself where it stopped; after about a minute without one, it stops and says so, and Upload goes on from there. While it runs, only Cancel can be used (not Escape): it stops the upload, keeps what was uploaded and discards the file that was being sent. Closing the tab asks first.

A file that is there already, the same, is not uploaded again: each is compared with the file of its name first, piece by piece (by their SHA-256, which the browser can only make on a page served over https, or from localhost; elsewhere every file is uploaded). If a name is taken by another file (also in another case: `Plan.md` is the same name as `plan.md`), the uploaded file gets a number: `plan.md` becomes `plan (1).md`. If a file can't be uploaded, it stays in the list with the reason, to be tried again, and the others go on (after 20 of them, nothing more is begun). If the connection is gone, all stop.

**An upload that didn't finish** (the tab was closed, the connection lost) is offered again on the next page that opens in this browser: Continue goes to its directory and asks for the files again, as they can't be saved in the browser; those that are there are skipped, and one that was half sent goes on where it stopped (if that was less than an hour ago). Discard removes the offer and the file that was half sent; those that are there stay. A file is found again by its name and size.

**Archives** (`.zip`, `.7z`) each have a box in the list, **Unzip**, ticked at first; the box above the list ticks or unticks all of them (a dash: some are). A ticked one is uploaded as a file like any other, then unzipped on the server into a new folder named after it, which takes its place: `photos.zip` becomes the folder `photos` (or `photos (1)` if that is taken). One folder around everything in it is left out: `photos.zip` holding only `photos/` becomes `photos`, not `photos/photos`. While it is unzipped, the archive has a bar after its name in the listing, and nobody has to wait for it: the page is loaded again once it is done (and says what was left out, if anything). What can't be an entry here is left out: configurations (`.config.json`), the archives of archived directories (`_.7z`, `_.zip`) and the app's data (`_`), as a download by an admin may hold them. One that can't be unzipped (encrypted, damaged, too large, a name in it that can't be one here) stays a file, with a red mark whose tooltip says why; encrypted ones are unzipped by whoever has their password, who then uploads what is in them. An unticked one stays a file. An uploaded archive is never made an archived directory: that is set up in the [configuration](../administration/archived-directories.md) afterwards. That it is to be unzipped, or why it couldn't be, is in its entry of the directory's [configuration](../administration/configuration.md), so a restart of the app loses nothing: it goes on once the directory is opened.

### Uploading directories

A directory is uploaded with everything in it, into a directory of the same name, and is one line in the list, with how many files it has. The browser asks whether it may read all of them. (Browsers that can't pick directories, such as older ones on phones, don't have the button.)

- **If the name is taken by a directory**, the files go into that one: what is there already, the same, is skipped, and a file whose name is taken by another one gets a number. So a directory that was uploaded in part, or got new files since, is completed by uploading it again. If the name is taken by a file, nothing of it can be uploaded.
- **Archives in it stay files.** Only those picked or dropped by themselves can be unzipped.
- **Left out** are the files the app keeps in directories for itself (`.config.json`, `.perms.json`, `.keywords.json`, `.listdef.json`), the archives of archived directories (`_.7z`, `_.zip`) and the app's data (`_`), as for archives that are unzipped. The list says how many.
- **Empty directories** aren't uploaded: browsers don't tell of those in a picked one.
- **Below a directory that archives only the lowest ones** ([Archived directories](../administration/archived-directories.md#only-the-lowest-directories)), the lowest directories in it are archived, whatever else is in the ones above.

## Renaming

The name at the end of the breadcrumb is a text field (F2 goes there). A changed name is confirmed with Enter or the check mark, and reset with Escape; the view stays the same (a file being edited stays in the editor). A file with unsaved changes has to be saved first. While it is renamed (a directory with much in it may take a moment), the page is covered and can't be left.

## Deleting

Files and directories are deleted through the selection (see below): selected in their own directory, the card offers Delete (`Delete`), which asks for confirmation first. A directory is deleted with everything in it, and only if everything in it may be deleted; otherwise nothing is.

## Selecting, copying and moving

The boxes in front of the entries select them, also several at once:

- clicking a row anywhere but on its link, or dragging over several rows: everything from where it started to where it is gets selected (or unselected, if the first one was selected). Of media, the picture is the row: clicking it selects, and only the name below it opens the file. On a phone, a tap on a picture selects it, and holding a finger on a tile for a moment starts dragging. Near the top or bottom of the window the page scrolls by itself while dragging,
- Ctrl and the number of an entry (Ctrl+Shift for files),
- the box above the directories (`a`) or above the files (Shift+A) for all of them. If some of them are selected already (the box shows a dash), it unselects them instead,
- on the page of a file (an image or video too), the box at the right of the toolbar (`x`), which is in the color of the links while the file is selected, as the boxes of the listing.

A file that isn't listed in its directory (see [Permissions](../administration/permissions.md#what-they-mean)), selected on its page, is listed for whoever selected it, with the crossed-out link after its name, as long as it stays selected.

A card at the bottom says how many entries are selected. The selection is kept while going to other directories (for half an hour); a directory with something selected inside it (at any depth) shows a dash in its box. As with the box above a group, using a box with a dash (or pressing on its row) unselects everything inside the directory; using it again then selects the directory. In another directory, the card offers to copy (`v`) or move (Shift+V) the selected entries there; in their own directory, it offers to delete them. Everywhere it offers to download them (Alt+Shift+PageDown): one selected file as it is, anything else as an archive, which a dialog asks how to make (see [Downloading](viewing-and-editing.md#downloading)). While a copy, move or delete runs, the card shows how far it is and the page is covered and can't be left. Escape clears the selection.

| Desktop | Phone |
|---|---|
| ![Two selected entries](../screenshots/selection-desktop.png) | ![Two selected entries on a phone](../screenshots/selection-phone.png) |

**What the selected entries need first** comes first on the card, in color:

- What a password locks can be selected too (its own box, like the others). The card then says how many of them there are first ("2 password-protected elements selected (+3 others)"), and offers only **Unlock...** (one password) or **Unlock all...**, which asks for each password in turn (closing the dialog stops there); nothing else can be done with the selection until then. A copy, move or delete started some other way asks for the password first, too.
- Otherwise, archived directories that are zipped now have **Unzip** (or **Unzip all**), which unzips them right away, so that using them takes no time; the other buttons still work.
- Archived directories that are unzipped have **Zip** (or **Zip all**), and entries whose password is unlocked **Lock** (or **Lock all**).

The page is loaded again afterwards, with the selection as it was.

Before anything is copied, moved or deleted, everything is checked; if something isn't allowed, nothing happens and the message says what is in the way. Copying leaves out what may not be read.

**What takes longer goes on by itself.** The page can be used again after a moment, and closed too:

1. The entries that are worked on have a bar after their name. What is on its way into the directory is listed above its entries.
2. Only those are locked: they can be opened, but not changed. Everything else in the same directories works as always.
3. The selection is empty again, so that something else can be selected. If it fails or is cancelled (in the list of operations, in the navbar), what was selected is selected again, unless something else is by then.
4. You are told when it is done, or why it failed, on whichever page you are. A listing it changed is loaded again.

## The settings of an entry

The next sections are about the buttons in the toolbar that lead to what is set for a file or directory: its permissions, its configuration, its keywords, its preferences, and the definition of a list. Each is green if anything is set there, and has the color of text otherwise:

1. Only what is set for the entry itself counts, not what it has from a directory above, nor what a directory's files have set. Those have buttons of their own.
2. What the app writes into these files by itself sets nothing: a `.config.json` or `.perms.json` as it is made for a new directory leaves the buttons as they are. `gitignore` counts where it is something else than what the directories above say.
3. Preferences count if the user set them for this entry, in their account or in the browser.
4. A file with settings that isn't valid counts as something that is set, as there is something to look at.

## Permissions

Admins have an icon of a user with a shield (or Shift+C) in the toolbar, which opens the permissions of the file or directory in an editor. How they are written is in [Permissions](../administration/permissions.md).

## Configuration

The gear icon (or `c`) next to it opens the configuration of the file or directory (its options, a password, whether it is in the history). Admins have it everywhere, others where the permissions let them open the configuration. How it is written is in [Configuration](../administration/configuration.md).

The clipboard of a directory opens the [definition](../administration/lists.md) that makes it a list.

![The configuration of a directory](../screenshots/configuration-desktop.png)

## Keywords

The hash next to it (or `k`) opens the [keywords](../administration/keywords.md#the-keywords-button) of the file or directory: the names that other files can mention it by. For a directory, it also has what its keywords have in common, and whose keywords its files can use. It is there for whoever the permissions let see the keywords.
