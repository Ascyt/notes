# Editing preferences

> **Order:** forced option > URL parameter > local preference > user preference > option > inferred > default

## The preferences of an entry

The sliders button in the toolbar of every directory and file (P) opens the preferences of that entry (`?preferences`), for everyone, logged in or not. It isn't there in earlier states. The page has two editors side by side (one above the other on a phone):

- **Left: what the user set for this entry** (Enter focuses it). Logged in, a switch above it chooses between their **user** preferences (shown first) and the **local** preferences, saved in this browser; without logging in, only local ones. It shows the block of this path, `{}` where nothing is set: its `options`, and `inherit` where it is set. Save checks it completely and saves it; Reset puts `{}` into the editor (nothing changes until Save). **JSON description** below it (Alt+1) lists the options with their types; those that can't be set locally aren't in it while the local preferences are shown. Local preferences may only have the options that may be set locally (see [The options](options.md#where-each-can-be-set)); saving refuses the others, with the reason.
- **Right: what applies** (Shift+Enter focuses it). Read-only, every option there is, with the value that applies to this entry, as the server and the browser together work it out (see [Where options are set](layers.md)). Each option has a comment above it that says what it does, and one next to its value with the values it takes, as in [The options](options.md). While the app doesn't apply an option yet (see [Not implemented yet](../development/not-implemented.md)), its comment starts with "(Not implemented yet)". Of the redirects, only admins see those of the configuration that aren't listed (see [What a redirect tells](redirects.md#what-a-redirect-tells)).

For a directory, the options that are about it alone (*entry only*: its title, whether it is pinned) apply to the directory itself, and the others to it and what is in it. The page says which.

### Where a value comes from

In the right editor, each value is colored by the layer it comes from, and hovering it says which. The layers are called, in the order they come:

1. **Forced configuration**: `forcedOptions` of a configuration.
2. **Address parameter**: where the preferences page was opened with [URL parameters](layers.md#url-parameters), which it then shows like any other page would.
3. **Saved in this browser**: the local preferences.
4. **Your preferences**: the user's own, on the server.
5. **Configuration**: `options` of a configuration.
6. **Inferred from environment**: where nothing sets the value, or the layer that decides sets it to `null`, and it can be inferred: the system's theme for `theme`, the simple editor for `editor` on a phone (a touch screen narrower than 768 pixels) and the code editor elsewhere, the Markdown title for the `title` of a `.md` file. Hovering it also says which layer set it to automatic, where one did.
7. **Default**: the option's own default, where the same holds and nothing can be inferred.

The colors are the same in every theme, apart from their brightness. The **View legend** button above the editor opens a dialog that explains them: each layer with its color and what it is, from the top down, that the first layer that sets an option decides and those below it don't count, how a value set for a directory counts for what is in it (unless `inherit` is `false`), and what `null` (automatic) means.

For admins, a value from the configuration also says which configuration it is (`/work`, or the entry of a file), and links to its editor. Nobody else is told which directory's configuration it is: that is about how the site is set up (see [principle 4](../development/principles.md#4-nothing-about-how-the-site-is-run-is-shown-to-users)), so they only learn that the configuration sets it.

## The account page

Clicking the user name in the navbar (Alt+U) opens the account page (`/_/Account`), for logged-in users only. It has:

- **Enable preferences** (Shift+P): a switch, on by default, that says whether the user's preferences count (see [Disabling preferences](#disabling-preferences)). It works at once, without Save.
- **Edit preferences...** (P): opens the user's whole preferences on a page of their own (below).
- **Reset local preferences**: deletes the preferences saved in this browser, including those saved without the preferences page (the theme, the editor, the zoom, the choice of the download dialog), after asking first.
- **Log out** (Alt+Shift+L), which is only here.

| Desktop, light | Phone, dark |
|---|---|
| ![The account page with preferences disabled](../screenshots/account-desktop.png) | ![The account page with preferences disabled, on a phone](../screenshots/account-phone.png) |

### All preferences

`/_/Account?preferences` is a page below the account page, with an arrow back to it (Backspace). It has the user's whole `preferences.json` (see [A user's preferences](layers.md#a-users-preferences)), their profile and the options of every path, in an editor, as admins edit a configuration. Save checks it completely first; Reset puts an empty file in the editor (nothing changes until Save). **JSON description** below it (Alt+1) lists every property with its type. This is where an entry that the user hid with their own lock is shown again, and where paths that no longer exist are tidied up.

| Desktop, light | Phone, dark |
|---|---|
| ![The editor of all preferences](../screenshots/all-preferences-desktop.png) | ![The editor of all preferences on a phone](../screenshots/all-preferences-phone.png) |

## Disabling preferences

With **Enable preferences** switched off, everything is shown to the user as if they had set no preferences at all, neither on the server nor in the browser, with one exception: the theme. It is for seeing the app as it is for others, and for finding out whether something is due to a preference. Nothing that was set is lost: it all counts again once preferences are enabled.

- **What still counts** is everything that is no preference: the configuration, the address, what is inferred and the defaults. Of the preferences, only `theme` does, from the server and from the browser, and it can be chosen as always. The user's profile isn't affected either, as it is about what others see.
- **It is saved with the account** (`enabled` in the [preferences](layers.md#a-users-preferences)), so it holds in every browser the user logs in from. Without logging in there is no such switch, and the preferences of the browser count.
- **The navbar says so** on every page, with a yellow **Preferences disabled** that leads to the account page (on a phone only its icon).
- **What would save a preference** without having an effect can't be used, and says why: pinning **For me**, and making, copying or moving a redirect **only for me**. The same for everyone still works.
- **Switches on a page** (the editor, auto-save, the zoom, the format and compression in the download dialog) work, but for that page only: nothing is kept.
- **The editors** of the preferences still show and save what is set, with a note that it has no effect until preferences are enabled. What applies, next to them, is shown without it.
- **A name that is a short name** of one of the user's own redirects still can't be given to a new entry, as the two would be in each other's way later (see [Redirects and names](redirects.md#redirects-and-names)).

A page that is open stays as it was made, as after any other change of the preferences.

While the saved preferences aren't valid, none of them count anyway, and the switch can't be used until they are fixed.

## The editors of these pages

The preferences of an entry, [all preferences](#all-preferences) and the [configuration](../administration/configuration.md#editing) all open in the code editor (Monaco), whatever the `editor` option says, as only it can show the colors, comments and tooltips of what applies. The phone icon of the toolbar switches each editor to the simple editor, which works on phones; a message says that it can't show the colors, highlighting and tooltips. The keyboard icon switches back. The choice is for that page only: these pages open in the code editor again next time. They share the zoom with the editors of files.
