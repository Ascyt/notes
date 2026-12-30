# Organizing

Everything here needs to be logged in, and permission for it (see [Permissions](../administration/permissions.md)), and nothing it touches may be [locked](../preferences/locks.md). A control that can't be used is grayed out, and hovering or tapping it says why.

## Creating

The plus below the subdirectories creates a subdirectory (`n`), the one below the files a file (Shift+N). Where a directory has no subdirectories or no files, that group has no header, only its plus with **Create directory** or **Create file** next to it; for whoever can't create anything there, the empty group is left out. A new entry is named after the current date and time, for example `2026-11-09_14-30` or `2026-11-09_14-30.md` (another format can be set, see [Names of new entries](../preferences/listing.md#names-of-new-entries)); a new file opens in the editor right away. In a [list](lists.md#a-new-item), it has the fields of the list already, and is made with **New item** above the table. A name that is a [redirect](../preferences/redirects.md#redirects-and-names) of the directory can't be given to an entry. It can be renamed whenever.

An address can do the same, for a bookmark: `/docs?new-file` makes a file in `docs` as soon as it is opened, `/docs?new-directory` a directory, and `/docs?new-directory&new-file&edit` a directory with a file in it, opened in the editor (see [URL parameters](../development/url-parameters.md#creating-by-an-address)).

### Creating something else

At the bottom of the listing, above what was recently opened, is **Create other...** (Alt+N), for everyone who is logged in, but not in earlier states. It opens a dialog that asks what to create. All of it is fetched when the dialog opens, so choosing something loads nothing more. What can't be created here is grayed out and says why.

1. **Redirect to...** (`r`) makes a [redirect](../preferences/redirects.md) in this directory, which is listed:
    - **Path or address**: where it leads, as in [Short names and targets](../preferences/redirects.md#short-names-and-targets).
    - **Name**: its short name, which is also its address in the directory.
    - **Only for me**: ticked, it goes into the user's own preferences, and only they have it. Otherwise it goes into the configuration of the directory, for everyone. Whoever may not change that configuration finds the box ticked, and it can't be unticked; the reason is next to it. While the user's preferences are [disabled](../preferences/editing.md#disabling-preferences), it is the other way around: the box can't be ticked, and who may not change the configuration can't make a redirect.
2. **List...** (`l`) makes a directory that is a [list](lists.md), named as any new directory:
    - **Take the fields from**: the path of another list. In a list it is `..` at first, which is that list, so that Enter makes a list with the same fields and goes to it. Whoever may not change the configuration there can't name another one. Elsewhere it is empty at first.
    - Left empty, the new directory has no definition yet, and its [definition](../administration/lists.md#editing) opens (`?listdef`), to write its fields. Saving that makes it a list.

Choosing one shows its fields in the same dialog, with the cursor in the first one. Enter creates it, **Back** (Alt+B) goes back to the choice, and Escape closes the dialog. If something is wrong, the dialog stays open and says what.

## Uploading

The upload icon (or Alt+PageUp) opens a dialog that asks what to upload into the directory: files (`u`) or a [whole directory](#uploading-directories) (`d`). Dropping files or directories onto the page opens it too, with those in it. A list of the files shows first, and more can be added to it; how far the upload is shows below it, and stays in view while the list scrolls. Files of any size can be uploaded: they are sent in parts, up to three files at once. If the connection is lost for a moment, it goes on by itself where it stopped; after about a minute without one, it stops and says so, and Upload goes on from there. While it runs, only Cancel can be used (not Escape): it stops the upload, keeps what was uploaded and discards the file that was being sent. Closing the tab asks first.

A file that is there already, the same, is not uploaded again: each is compared with the file of its name first, piece by piece (by their SHA-256, which the browser can only make on a page served over https, or from localhost; elsewhere every file is uploaded). If a name is taken by another file (also in another case: `Plan.md` is the same name as `plan.md`), the uploaded file gets a number: `plan.md` becomes `plan (1).md`. If a file can't be uploaded, it stays in the list with the reason, to be tried again, and the others go on (after 20 of them, nothing more is begun). If the connection is gone, all stop.

**An upload that didn't finish** (the tab was closed, the connection lost) is offered again on the next page that opens in this browser: Continue goes to its directory and asks for the files again, as they can't be saved in the browser; those that are there are skipped, and one that was half sent goes on where it stopped (if that was less than an hour ago). Discard removes the offer and the file that was half sent; those that are there stay. A file is found again by its name and size.

**Archives** (`.zip`, `.7z`) each have a box in the list, **Unzip**, ticked at first; the box above the list ticks or unticks all of them (a dash: some are). A ticked one is uploaded as a file like any other, then unzipped on the server into a new folder named after it, which takes its place: `photos.zip` becomes the folder `photos` (or `photos (1)` if that is taken). One folder around everything in it is left out: `photos.zip` holding only `photos/` becomes `photos`, not `photos/photos`. While it is unzipped, the archive has a bar after its name in the listing, and nobody has to wait for it: the page is loaded again once it is done (and says what was left out, if anything). What the archive says about its directories, such as their keywords, comes in as far as it is [chosen](#what-an-archive-says-about-its-directories). What can't be an entry here is left out: the archives of archived directories (`_.7z`, `_.zip`) and the app's data (`_`), as a download by an admin may hold them. One that can't be unzipped (encrypted, damaged, too large, a name in it that can't be one here) stays a file, with a red mark whose tooltip says why; encrypted ones are unzipped by whoever has their password, who then uploads what is in them. An unticked one stays a file. That it is to be unzipped, or why it couldn't be, is in its entry of the directory's [configuration](../administration/configuration.md), so a restart of the app loses nothing: it goes on once the directory is opened.

### What an archive says about its directories

An archive that was [downloaded](viewing-and-editing.md#downloading) here, or made by hand, can hold files that say something about the directories in it. The dialog looks into each archive that is to be unzipped, and only if there are any of them, it has a box for each kind that is there:

| Box | File | At first | Who may bring it in |
|---|---|---|---|
| **Keywords** | `.keywords.json` | Ticked | Who may change the [keywords](../administration/keywords.md) of the directory it is uploaded to |
| **Definitions of lists** | `.listdef.json` | Ticked | Who may upload there |
| **Configurations** | `.config.json`: passwords, options, redirects, what the history leaves out | Not ticked | Who may change the [configuration](../administration/configuration.md) of that directory |
| **Permissions** | `.perms.json` | Not ticked | Admins |

- A box that can't be used is greyed out, and says why. Then these files are left out, and everything else in the archive comes in.
- The boxes are for all archives that are unzipped. Configurations and permissions aren't ticked by themselves, as they decide who may do what: whoever unzips an archive from somewhere else has to say that they count.
- **What comes in is checked as if it were saved.** A configuration or permissions that aren't valid stop the unzipping: the archive stays a file, and its mark says which file is wrong, and why. Otherwise a directory could be there without the password or the permissions it was meant to have. Keywords that aren't valid, and a definition that takes its fields from a list that isn't there (or that you can't open), are only left out, and a message names them.
- Entries for files that aren't in the archive are left out of them, and files that have none get one, as everywhere.
- **Archiving doesn't come in.** What a configuration says about `archive` is left out, so an uploaded archive is never made an archived directory: that is set up in the [configuration](../administration/archived-directories.md) afterwards.
- A password that comes in counts at once, also for who uploaded it: it is asked for when the directory is opened.
- If a keyword comes in that another entry has already (the archive is of a directory that is still here, say), there are two of it: see [The same keyword twice](../administration/keywords.md#the-same-keyword-twice).

### Uploading directories

A directory is uploaded with everything in it, into a directory of the same name, and is one line in the list, with how many files it has. The browser asks whether it may read all of them. (Browsers that can't pick directories, such as older ones on phones, don't have the button.)

- **If the name is taken by a directory**, the files go into that one: what is there already, the same, is skipped, and a file whose name is taken by another one gets a number. So a directory that was uploaded in part, or got new files since, is completed by uploading it again. If the name is taken by a file, nothing of it can be uploaded.
- **Archives in it stay files.** Only those picked or dropped by themselves can be unzipped.
- **Left out** are the files the app keeps in directories for itself (`.config.json`, `.perms.json`, `.keywords.json`, `.listdef.json`), the archives of archived directories (`_.7z`, `_.zip`) and the app's data (`_`). The list says how many. To bring the first four in, upload the directory as an [archive](#what-an-archive-says-about-its-directories).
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
- on the page of a file (an image or video too) or a directory, the box at the right of the toolbar (`x`) for the file or the directory itself. It is in the color of the links while it is selected, as the boxes of the listing, and has a dash where only something inside of the directory is. The root can't be selected.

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

### Pinning

If everything that is selected is in the directory that is shown, the card also has **Pin...** (Shift+P), which lists the entries under [Pinned](../preferences/listing.md#pinned), at the top. If any of them is pinned already, it has **Unpin...** instead, which unpins those that are. The entries stay selected.

Both open a menu that asks for whom (Enter takes the first, the arrow keys lead to the other):

- **For me** saves it in the user's own preferences. Unpinning something that is pinned for everyone this way only takes it away from the top of one's own listing.
- **For everyone** saves it in the configuration of the entries. Whoever unpinned one of them only for themselves before still doesn't see it at the top.

Where only one of the two can be done, there is no menu: the button is **Pin for me** or **Unpin for me**. That is so if the configuration of any of the entries may not be changed (a file's is in its directory's, a directory has its own), and for unpinning also if none of them is pinned for everyone. An entry whose pin the configuration [forces](../preferences/layers.md#the-layers) can't be changed here, and the button says so. While the user's preferences are [disabled](../preferences/editing.md#disabling-preferences), nothing can be pinned or unpinned **For me**.

### Selecting redirects

The [redirects](../preferences/redirects.md) of a listing have boxes too, and are selected together with entries or alone. They have no numbers; the box above **Redirects** selects all of that section. As soon as one is selected, the card counts them first ("2 redirects selected (+3 others)"), whatever else is selected, and has no Download.

- **Deleting** takes the redirect away, not what it leads to.
- **Pinning** changes the redirect itself, so it counts for whoever has the redirect. The menu is only about the entries that are selected with it; without any, the button is just **Pin** or **Unpin**.
- **Copying and moving** ask who is to have the redirects in the new directory. **Copy here...** and **Move here...** open a menu with **Redirects for everyone** and **Redirects only for me**. Whoever may not change the configuration of the new directory has no menu: the button is **Copy here (redirects only for me)**. **Only for me** can't be used while the user's preferences are [disabled](../preferences/editing.md#disabling-preferences). Entries that are selected too are copied or moved as always.
- **They lead to the same place afterwards.** A target that is a path from the directory of the redirect (`../manual`) is written anew where that is needed.
- **If the name is taken** in the new directory, by an entry or another redirect, nothing is copied or moved, as for entries.
- **With its directory:** if the directory of a redirect is selected too, deleting it deletes the redirect, and an admin moves both together. Anyone else moves a directory without its configuration, so the redirect then goes into the new directory like any other.

A redirect that is for everyone can only be changed by who may change the configuration of its directory. If one that can't be changed is selected, Pin, Move and Delete are grayed out and say why. Copying still works.

### While it runs

**What takes longer goes on by itself.** The page can be used again after a moment, and closed too:

1. The entries that are worked on have a bar after their name. What is on its way into the directory is listed above its entries.
2. Only those are locked: they can be opened, but not changed. Everything else in the same directories works as always.
3. The selection is empty again, so that something else can be selected. If it fails or is cancelled (in the list of operations, in the navbar), what was selected is selected again, unless something else is by then.
4. You are told when it is done, or why it failed, on whichever page you are. A listing it changed is loaded again.

## The settings of an entry

The next sections are about the buttons in the toolbar that lead to what is set for a file or directory: its permissions, its configuration, its keywords, its preferences, and the definition of a list. Each is green if anything is set there, and has the color of text otherwise:

1. Only what is set for the entry itself counts, not what it has from a directory above, nor what a directory's files have set. Those have buttons of their own.
2. What the app writes into these files by itself sets nothing: a `.config.json` or `.perms.json` as it is made for a new directory leaves the buttons as they are. `gitignore` counts where it is something else than what the directories above say.
3. Preferences count if the user set them for this entry, in their account or in the browser. While they are [disabled](../preferences/editing.md#disabling-preferences), only a theme does, and `"inherit": false`, which the theme follows too.
4. A file with settings that isn't valid counts as something that is set, as there is something to look at.

## Permissions

Admins have an icon of a user with a shield (or Shift+C) in the toolbar, which opens the permissions of the file or directory in an editor. How they are written is in [Permissions](../administration/permissions.md).

## Configuration

The gear icon (or `c`) next to it opens the configuration of the file or directory (its options, a password, whether it is in the history). Admins have it everywhere, others where the permissions let them open the configuration. How it is written is in [Configuration](../administration/configuration.md).

The clipboard of a directory opens the [definition](../administration/lists.md) that makes it a list.

![The configuration of a directory](../screenshots/configuration-desktop.png)

## Keywords

The hash next to it (or `k`) opens the [keywords](../administration/keywords.md#the-keywords-button) of the file or directory: the names that other files can mention it by. For a directory, it also has what its keywords have in common, and whose keywords its files can use. The dialog leads on to [the file they are written in](../administration/keywords.md#the-file-as-text), as text. It is there for whoever the permissions let see the keywords.
