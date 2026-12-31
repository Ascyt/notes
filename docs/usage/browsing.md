# Browsing

## Directories

A directory shows its subdirectories first, then its files, each in reverse order of their names: new entries are named after the date and time they were made (see [Organizing](organizing.md#creating)), so the newest come first. Another order, entries pinned at the top, titles and listed redirects are [options](../preferences/listing.md) of the directory. Every entry has a number, which is also its [shortcut](keyboard.md). The numbers of a group have leading zeroes up to the digits of its largest one (`01` to `12`), so that the names start at the same place.

An entry that was given a [title](../preferences/listing.md#titles) is shown by it. Otherwise a Markdown file is shown in the listing by its title, the text of its first `# Heading` (with what [references](references.md) in it show); one without such a heading by its file name. The titles are read when the app starts and kept up to date as files are saved, uploaded, renamed or copied; one changed on the server by hand shows its new title once a [background job](../administration/jobs.md) looked (every 10 minutes). The order and the address stay those of the file name, which hovering the title shows, and holding Right Ctrl shows in place of the titles (and the short names of listed [redirects](../preferences/redirects.md#in-the-listing) in place of their titles). Pointing at the name of an entry shows [a card](references.md#elsewhere-in-the-app) with what is in it, unless the option [`showInCard`](../preferences/options.md) switches that off. The breadcrumb of the file's page and earlier states always show the file name. Clicking a Markdown file with Alt held opens it in the editor (`?edit`) rather than rendered; with Ctrl too, or with the middle button, in a new tab. The title of the browser's tab is the file's title (or the entry's name), the directory it is in and the title of the site: `File • docs/notes • Notes`. Where the entry isn't shown in its usual view (a directory's listing, a Markdown file rendered, any other file as it opens), the title starts with how it is shown: `Editing: File • docs/notes • Notes`, `Source:` (a Markdown file's source, read-only), `Configuration:`, `Locked:` (the password is asked for), and for an earlier state its time in the browser's time zone (`Changes` before it for the changes of a commit).

Images, videos and audio files are listed apart from the other files, under **Media**, as a grid of tiles in the same order: a small picture of each image, the first frame of each video (marked with a play icon), and the icon of its kind for audio. Until a picture has loaded, its tile shows the icon of its kind too, as does the breadcrumb of a media file. The grid is only there if the directory has any. The name below a picture opens it, as does Alt with the number; clicking the picture (or the box in its corner, or Alt+Shift with the number) selects it. PDFs stay with the files. A picture that can't be made (a file that isn't the image its name says, or one too large) shows an icon instead.

| Desktop, light | Phone, dark |
|---|---|
| ![The media of a directory](../screenshots/media-desktop.png) | ![The media of a directory on a phone](../screenshots/media-phone.png) |

At the bottom of the listing, **Recently opened** has what the user opened last further down in the directory, the latest first, to go on with it on another device or after its tab was closed: the last entry of each tab, open or closed (see [Recently opened](../preferences/listing.md#recently-opened)). How many there are is the option `recentlyOpened`.

Above the listing is the path of the directory (the *breadcrumb*): each part of it leads to that directory, the house icon to the root. The name at its end is a text field, which renames the directory (see [Organizing](organizing.md#renaming)). The breadcrumb is always one line: where the path doesn't fit, the name at the end keeps its room, and the directories above become dots (their name shows when hovered), the outermost ones a single "…" that leads to them. Pointing at a directory in it shows its [card](references.md#elsewhere-in-the-app). Below it is the toolbar: icons for what can be done with the directory, such as downloading it. The first one, an arrow up, leads to the directory above (Alt+ArrowUp or Backspace). Each icon says what it does when hovered. The toolbar is always one line too: where the icons don't fit, such as on a phone, it scrolls sideways. The bar at the top, the breadcrumb and the toolbar stay at the top of the screen while the page scrolls.

| Desktop, light | Phone, dark |
|---|---|
| ![A directory on a desktop](../screenshots/directory-desktop.png) | ![A directory on a phone](../screenshots/directory-phone.png) |

An uploaded archive that is being unzipped has a bar after its name; the page is loaded again once it became a folder. One that couldn't be unzipped has a red mark, whose tooltip says why (see [Organizing](organizing.md#uploading)).

Every bar of these (zipping, unzipping, making an archive to download, unzipping an upload, uploading) says next to it or under it what is being done, and how much of it: "Writing the archive: 12 of 340 files, 1.2 MiB of 40.0 MiB (35%)". The steps of zipping are counting what there is, writing (and encrypting) the archive, checking the new archive, putting it in place, and deleting (overwriting, for an encrypted one) the unzipped copy; of unzipping, unzipping its entries and putting them in place. Waiting for its turn, or for what uses the directory, says so too. An archived directory's own history goes into its archive, so zipping counts more files than are listed.

A directory with a zipper after its name is kept in an archive (see [Archived directories](../administration/archived-directories.md)): it is used like any other. A solid blue zipper means it is zipped now, and going into it takes a moment, which the page shows with a bar; a gray outline means it is unzipped. A bar after the outline means it is being zipped; going into it then stops that, and takes no longer than usual. An encrypted one has a shield instead: whole and yellow while it is zipped, halved and gray while it is unzipped, with a yellow bar while it is being zipped (also while its password is locked again, as the lock button zips it); its lock, if it has a password of its own, comes before it, as for any entry with a password. The zipper (or shield) is also in the breadcrumb. While one is unzipped, a blue zipper next to the account (Alt+L, when there is nothing to lock) zips them at once.

An entry with a lock can be seen but not opened: its name is visible, but what is in it isn't, for lack of permission. Hovering it says so. An entry closed by the option `lock` has a lock of its own, which says so too (see [Locks](../preferences/locks.md)).

## Peek

Clicking an entry with Shift held, or holding a finger on it for half a second, opens it in a *peek* over the page, without leaving the directory. It works on every link to an entry, also while a file is open: the directories of the breadcrumb, the arrow up, the redirects of the listing that lead into the app, the arrows between images and videos, and the links in a Markdown file. So do the permissions, configuration and preferences icons of the toolbar, and those that switch between a Markdown file and its editor: Shift and a click on **Preview** while editing shows how the file looks, with what isn't saved yet, and closing it goes on at the same place in the editor. The pencil next to a part of a Markdown file opens the editor at that part in it too (see [Viewing and editing](viewing-and-editing.md#links-and-large-files)). On a phone, hold the name of an image or video, as holding its picture selects it.

Everything works in the peek as on the page itself: its toolbar, editing, saving, and going to other entries. At the bottom is the address of what it shows, and an icon that opens that as the page (full screen, Shift+F12). The keyboard shortcuts are those of the peek while it is open. Messages of the page behind it, such as who else is editing, stay behind it. Escape closes it, unless it does something in the peek (it leaves a field or closes a dialog first), and so does the × at the top. If something in it isn't saved, closing it asks first.

## The runner

Space, on the page of a directory or a file, opens a field at the top left of the page: the *runner*, which goes to another entry by typing a part of each name instead of clicking through the directories. There is no button for it; holding Right Ctrl says so at the top of the page. While a query is typed, the field lists under it what its last part matches, best first, below the folder they are in (each part before it taking its best match); a Markdown file shows its title, with its file name next to it. The first is chosen; the arrow keys choose another. Enter (or a click) goes to the chosen one, Tab puts its path in the field to go on typing from there, with a `/` after a directory, which lists what is in it at once (`doc` becomes `/docs/`; not after one a password locks), Escape (or clicking elsewhere) closes the runner, and a query that leads nowhere says so under the field. At most 100 are listed.

The chosen one has its [card](references.md#the-card) at its right, which shows what is in it: going through the results with the arrow keys looks into one after the other. The results never wait for it. Where there is no room next to them, as on a phone, there is no card.

![The runner with the card of the chosen entry](../screenshots/runner-desktop.png)

A query is read like a path in a shell, from the directory of the page (for a file, its folder):

- The parts between the `/` are matched one by one: `doc/us/view` from the root goes to `docs/usage/viewing-and-editing.md`.
- `..` goes up a directory (not above the root), `.` stays, and a query that starts with `/` starts at the root.
- A query that ends with `/` lists everything in the directory it reached, in the order of the listing (`docs/` lists what is in `docs`; Enter goes to the first of it). `/` alone is the root itself.
- Each part takes the first entry that matches by the first of these rules that matches anything, case ignored: the whole name; the start of the name the listing shows (a Markdown file's title, otherwise its name); the start of the file name; the shown name containing it; the file name containing it. Within a rule, directories come before [lists](lists.md), lists before files and files before media, each in the order of the listing (so `d` takes `drop` before `docs`). Before the last part, only directories count.
- The whole short name of a [redirect](../preferences/redirects.md#in-the-runner) (case ignored) comes before everything else: typed as the last part, it is chosen, with where it leads next to it and what else matches below it; before the last part, the query goes on in the directory it leads to.
- Only what the listing shows counts. The last part may also be an entry a password locks (going there asks for its password); nothing in a zipped archived directory is matched, as what is in it isn't there until it is unzipped.

The runner isn't there in earlier states.

## Running storage operations

While anything long runs on the storage that a logged-in user may see (in what they may read; admins see everything), a gray hard drive is in the navbar, next to the account (Alt+O). It opens the list of them, the most recent first: what is done (zipping or unzipping an archived directory, preparing a download, unzipping an uploaded archive, copying, moving or deleting selected entries, and, for admins only, deleting what zipping or unzipping left when the app stopped, which runs behind the start), the directory it runs in, who started it ("the app" for what no user started, like zipping idle directories), a bar of how far it got, and what it does now in one line. Whoever started one, and admins, can cancel it (admins only what the app started):

- Zipping stops (the directory stays unzipped, as before); past the point where the new archive took the old one's place, it finishes.
- Unzipping stops: nothing is unzipped, and what was waiting for it says so.
- A download being prepared is discarded.
- Unzipping an uploaded archive stops: the archive stays a file, without a mark.
- A copy or move stops while it copies, and nothing is changed (everything is first copied aside, and only then put in place in one quick step, which isn't stopped). A delete stops only before it begins: it is one quick step.

What waits to begin (for its turn, or for what uses an archived directory) has an hourglass in place of its bar, here and wherever else its bar would be; its tooltip says what it waits for, where that is known.

## Earlier states

Where the permissions allow it, the toolbar has a calendar icon (Alt+H). It opens a dialog to choose a date and time, which lists the times at which the directory or file can be seen as it was; **View** then shows it as it was at that time, read-only, and everything reached from there stays at that time. The address says so with `?before=` and the time, and a card at the bottom of the page says which time is shown; its × (Escape) goes back to now. Files and directories that were deleted, moved or renamed since can be seen as they were too, where the permissions allow it.

| Desktop, light | Phone, dark |
|---|---|
| ![A directory as it was, with the card that says when](../screenshots/history-desktop.png) | ![A directory as it was, on a phone](../screenshots/history-phone.png) |
| ![The dialog to choose a time](../screenshots/history-dialog-desktop.png) | ![The dialog to choose a time, on a phone](../screenshots/history-dialog-phone.png) |

Left of the calendar is the git icon (H), which lists the changes of the directory or file at the left of the page (on a phone, instead of the page): the commits that changed it (or what is in it), the newest first, each with when and by whom. The arrow keys go through them (up and down) and through the pages (left and right); holding Right Ctrl shows where each one leads. Enter (or a click) shows the entry as that change left it: the address says so with `?commit=`, the card says when the change was made, why and by whom, and the list stays next to it, to go on to the next one. There H moves the focus into the list and back, and the list's × goes back to now. In an earlier state, the list starts at the state that is shown; **Show newer…** at its top adds the newer changes. Elsewhere pressing H again brings the focus back to the list, and once more hides it. Only the changes of what can be seen as it was are listed.

| Desktop, light | Phone, dark |
|---|---|
| ![The list of changes, with the directory as one of them left it](../screenshots/history-changes-desktop.png) | ![The list of changes, on a phone](../screenshots/history-changes-phone.png) |

Next to each change in the list is the compare icon (shown on the line that is pointed at or has the focus, and on the one that is shown; Shift+Enter on a line): it shows what that change did, instead of the state it left (`&changes`, next to `?commit=`). In a directory, only what it changed is listed, marked green (added), yellow (changed) or red (deleted, struck through); a file shows what it was before next to what it became, in the code editor's diff view (inline on a phone), or, for an image or another binary file, the two next to each other. The compare icon in the toolbar (Shift+H) goes from the state a change left to what it changed, and back. As everywhere in the history, only what can be seen as it was is shown: a side of a file that can't be seen says so.

| Desktop, light | Phone, dark |
|---|---|
| ![What a change did to a file, in the diff view](../screenshots/history-commit-changes-desktop.png) | ![What a change did to a file, inline on a phone](../screenshots/history-commit-changes-phone.png) |

Whether an earlier state can be seen is up to the permissions now and at that time (see [Permissions](../administration/permissions.md#what-they-mean)). In a listing of an earlier state, an entry whose history can't be seen has a crossed-out calendar instead of the lock, and so has such a directory in the breadcrumb; an address that can't be shown goes to the entry as it is now, and says why. Changes are committed to the history every few minutes, so the latest may not be in it yet (see [History](../administration/history.md#when-it-commits)).

## Addresses

Every file and directory has an address that is its path, for example `/projects/plan.md`. Such an address can be shared: whoever opens it sees the entry if they may. An address that leads nowhere, and one that leads to something the user may not know about, both show the same "not found" page.

Different views of the same file share its address and only add to it: `?edit` for the editor, `?raw` for a media file on its own, `?thumbnail` for the small picture of an image, `?download` to download it. The pages of the app that aren't entries start with `/_/`, for example `/_/About`.

An address can also be a [redirect](../preferences/redirects.md): a short name that leads to the address of another entry, or to another site. The address bar then shows where it led, and a message says from where.

![The page for an address that leads nowhere](../screenshots/error-desktop.png)

## Passwords

A directory or file can be protected by a password (see [Passwords](../administration/passwords.md)): it is listed like any other entry with a yellow lock after its name, and opening it (or anything in it) asks for the password. It then stays unlocked, with a gray unlocked padlock in its place (also in the breadcrumb, after the entry that has the password), in this browser for 10 minutes after it was last used; typing in it counts, saved or not. If it runs out while a file is being edited, saving asks for the password again and nothing typed is lost. The yellow lock next to the account (Alt+L) locks everything again at once, and goes to the folder above what was unlocked. The yellow lock leftmost in the toolbar of an unlocked entry locks only that one. Likewise, an archived directory that is unzipped has a zip button leftmost in its toolbar, which zips only it. After five wrong passwords, each further one has to wait a while, which the dialog counts down.

## Logging in

Without logging in, only what is open to everyone can be seen, and nothing can be changed. A note at the top of the page says so, with the link to log in (Alt+Shift+L; logging out, on the account page, has the same shortcut).

![A directory without logging in](../screenshots/not-logged-in-desktop.png)

Once logged in, the user name in the navbar (Alt+U) opens the account page, with the user's [preferences](../preferences/editing.md#the-account-page), which can be disabled there, and logging out. While they are disabled, the navbar says so.

Logging in happens on the login page of the site (Keycloak). With "Remember me" ticked there, the session lasts for days and survives closing the browser; without it, it ends with the browser or after half an hour without use (see [Sessions](../administration/sessions.md)). When a session ends while the app is open, the next page says so.

## Themes

The app follows the theme of the system, light or dark. The theme button at the top (Alt+Shift+A), whose icon is that of the theme shown, opens a menu with the themes to choose from:

- **Light**
- **Dark**
- **Midnight**: as dark, but on a black background (`#000000`). An AMOLED screen turns its black pixels off, which saves power. It is never chosen by the system's theme.

The choice is kept in the browser, as a local preference. The theme is an option like any other (`theme`, see [The options](../preferences/options.md)): a user's preferences can set it too, for every browser they log in from.

## Preferences

The sliders icon in the toolbar (P) opens the preferences of the directory or file: what was set for it, and every option with the value that applies (see [Preferences](../preferences.md)). Where an option is set in several places, the first of these decides:

> forced option > URL parameter > local preference > user preference > option > inferred > default

So a link can set some options for the page it opens, such as `?lock=readonly` to open a file read-only, or `?theme=light`.
