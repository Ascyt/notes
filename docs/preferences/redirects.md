# Redirects

> **Order:** forced option > URL parameter > local preference > user preference > option > inferred > default

A redirect is a short address that leads somewhere else: a short name in a directory, with the address it stands for. With `"cats": "/catPictures"` in the redirects of the root, `/cats` opens `/catPictures`, and `/cats/2026/tabby.jpg` opens `/catPictures/2026/tabby.jpg`. The target can also be outside the app: `"funny-video": "https://youtube.com/watch?v=…"` in `/links` makes `/links/funny-video` open the video.

A redirect only replaces an address with another, and the browser always ends up at the address it leads to. What is there is decided as for any address, by the permissions of the target. The redirect itself is decided before any permission is looked at: whoever opens its address is led on.

## Where they are set

`redirects` is an option of a directory, and applies to what is in it (*contents only*): its short names are names in that directory. A file's block can't have it.

```jsonc
// In the configuration of /links, or in a user's preferences for the path /links
"options": {
  "redirects": {
    // Not listed: only its address leads to it.
    "cats": "/catPictures",
    // Listed in the listing of /links, under "Redirects", as "A funny video".
    "funny-video": { "to": "https://youtube.com/watch?v=…", "title": "A funny video", "listed": true }
  }
}
```

A redirect is either the target alone, or an object:

| Property | Value | Where it isn't written |
|---|---|---|
| `to` | The target | Needed |
| `title` | What the listing shows in place of the short name: a text, with the rules of an entry's [`title`](options.md#values), or `null` for the short name | `null` |
| `listed` | `true` or `false`: whether the listing of the directory [shows it](#in-the-listing) | `false` |
| `pinned` | `true` or `false`: whether the listing shows it under **Pinned**, at the top, instead of under **Redirects** | `false` |

`title` and `pinned` may be set for a redirect that isn't listed too. They change nothing then (pinning doesn't list it), and are kept for when it is listed.

Like every option, redirects can be set in the configuration (`options` and `forcedOptions`, for everyone) and in a user's preferences (for that user only: shortcuts of their own), not locally or in the address. They are decided name by name: for each short name, the first layer that has it decides (see [Where options are set](layers.md)), and `"shortName": null` takes away a redirect of that short name that a layer below has. A user's `"cats": "/dogs"` leads them to `/dogs`; another user still gets `/catPictures`, unless the configuration's redirect is in `forcedOptions`.

## Short names and targets

- **A short name** is one name, with the rules of a [name of a new entry](../development/user-input.md#names-of-new-entries) (no `/`). Short names are compared ignoring case, as names are: one block may not have the same short name twice, in any case (`"Cats"` and `"cats"`). Several short names may lead to the same target.
- **A target** is one of:
  - **a path from the root**, starting with `/`: `/catPictures/2026`;
  - **a path from the directory** the short name is in, without a `/` at the start: `longB`, `../other` (`..` goes up, never above the root);
  - **an address of another site**: `http://…`, `https://…` or `mailto:…`, at most 2048 characters, without spaces or control characters. Nothing else (`javascript:`, `data:`, …) is a target.

  A path is a path of names, each one that could be looked up at all (see [Paths](../development/user-input.md#paths)), and at most `Config:Limits:MaxPathBytes` long; it need not exist. A path that leads to the app's own addresses (`/_/…`) isn't one.

  A path may have **a query** after it, as in an address, to open the entry in a certain way: `/plan.md?edit`, `../other?ordering.by=modified`, `/photos?download` (see [URL parameters](../development/url-parameters.md)). It is at most 2048 characters, without spaces, control characters or `#` (written as in an address: `%20`, `%23`). What it says isn't checked where it is saved: the target is answered as its address would be. The first `?` always starts the query, so an entry with a `?` in its name (which only some file systems allow) can't be a target.

Saving refuses a short name that is the name of an entry that is in the directory now, and a target that isn't one of the above, with the reason. A target that leads above the root or to the app's own addresses all the same (in a configuration edited by hand) is left out where an address is followed: the name is looked up as an entry, as if it were no short name.

## How an address is followed

An address is followed one name at a time, from the root, as the app finds every entry (see [Paths](../development/user-input.md#paths)). At each directory on the way, before the next name is looked up as an entry, it is looked up among the redirects of that directory:

- If it is a short name there, the address so far, with that name, is replaced by the target, and what is left of the address is followed from the target on.
- If it isn't, the name is looked up as an entry, as always.

A redirect replaces one name, and what follows is followed as usual, redirects included. The target itself is not looked up among redirects again: redirects chain from one name to the next, never at the same name.

| Redirects | Address | Leads to |
|---|---|---|
| Root: `"a": "/longA"` | `/a/x.md` | `/longA/x.md` |
| Root: `"a": "/longA"`; `/longA`: `"b": "longB"` | `/a/b/x.md` | `/longA/longB/x.md` |
| Root: `"a": "/x/y"`; `/x`: `"y": "/z"` | `/a` | `/x/y` (the target isn't followed again) |
| Root: `"cats": "/catPictures"`, `"kittens": "/catPictures"` | `/kittens` | `/catPictures` |
| Root: `"plan": "/work/plan.md?edit"` | `/plan` | `/work/plan.md?edit` |
| Root: `"w": "/work?zoom=120"` | `/w/plan.md?edit&zoom=150` | `/work/plan.md?edit&zoom=150` |
| `/links`: `"funny-video": "https://youtube.com/watch?v=…"` | `/links/funny-video` | The video |
| `/links`: `"docs": "https://example.com/manual"` | `/links/docs/install` | `https://example.com/manual/install` |

As every step takes a name of the address away, following always ends, and needs no limit.

- **What is left after a target** is put at the end of its path, before its query, also for another site: `/links/docs/install` with `"docs": "https://example.com/manual?lang=en"` leads to `https://example.com/manual/install?lang=en`. A `mailto:` target takes nothing after it: an address that goes on after its short name answers like a missing path.
- **The query** of the address goes along to a target in the app (`/cats?edit`, `/cats?before=…`), together with the target's own. Where both have the same parameter (ignoring case), that of the address counts; where redirects chain, that of the later one. It doesn't go to another site, as it is the app's.
- **The app's own addresses** (`/_/…`) come first, and are never followed as redirects.
- **Only what the site shows**: redirects are looked at in the directories the site exposes (`Config:Exposed`, see [Using the app in a site](../library.md)), never in one it doesn't show.
- **Archived directories**: the redirects of an archived directory are in its configuration, next to its archive, so they count while it is zipped. Those of directories inside it count once it is unzipped; the address unzips it as any address does, only for who may open it (see [Archived directories](../administration/archived-directories.md)).
- **Earlier states** (`?before=`, `?commit=`) are followed with the redirects as they are now, and the time goes along to the target.

## What the browser gets

The address the browser ends up showing is always the target's, without anything of the redirect left in it:

- **A page of an entry** (an entry shown, `?edit`, `?config`, `?preferences`, `?before=`, …): the server answers the request at once as it would answer the target's address, so no second request is made. The page carries the target's address; its script puts it in the address bar in place of the one that was opened (`history.replaceState`, keeping the part after `#`), and a message says where the address was led from ("Redirected from /cats"). The answer is the target's in every way: its status, its password prompt, its "not found".
- **Anything else of an entry** (`?raw`, `?download`, `?thumbnail`, and every other request a script makes): an HTTP redirect (302) to the target's address, with the query.
- **Another site**: an HTTP redirect (302) to its address. The browser goes there in place of the page.

Only `GET` (and `HEAD`) requests are followed. A `POST` or `DELETE` to an address with a redirect in it is answered as its address is, never sent on: a page always sends its requests to the address it shows, which is the target's.

## In the listing

A redirect with `"listed": true` is listed in the listing of its directory, under **Redirects**, after the other sections (or with `"pinned": true` under [**Pinned**](listing.md#pinned), after the pinned entries), by its `title` or else its short name, with its target in the tooltip and an icon that says whether it leads into the app or to another site. Its link leads to the target itself, not through the short name: into the app in the same tab, to another site in a new one (with `rel="noopener noreferrer"`).

A title works as [that of an entry](listing.md#titles): holding Right Ctrl shows the short name in its place, the tooltip says the short name too, and the redirects stay in the order of their short names. It is shown in the listing only: the address, and the message "Redirected from …", have the short name.

It is listed for whoever sees the listing of the directory, and only there. A user's own listed redirects are listed for them only.

## Without writing JSON

A redirect is made with [**Create other...**](../usage/organizing.md#creating-something-else) below the listing, and a listed one can be [selected](../usage/organizing.md#selecting-redirects) to pin, copy, move or delete it. Everything else (its `title`, one that isn't listed, one in `forcedOptions`) is written in the configuration or the preferences.

- **A new one is listed**, as it could only be found by its address otherwise. It goes into `options` of the directory's configuration, or into the user's own preferences.
- **Its name must be free.** Beyond what [saving refuses](#short-names-and-targets), a short name that already leads somewhere in the directory for the user is refused, whichever layer it is from. Setting one's own redirect in place of one from the configuration is done in the preferences.
- **What is changed is the redirect that is listed**, in the layer it is from. If a user deletes their own `cats`, and the configuration has a `cats` too, that one is listed again.
- **A copy** has the `title`, `listed` and `pinned` of the original. It goes into `options` or the user's own preferences, also if the original is in `forcedOptions`.
- **A move** adds the redirect in the new directory and takes it away in the old one: both, or neither.
- **Changing one for everyone** is a change of the configuration, so it is in the [history](../administration/history.md) as such. A user's preferences have no history: one of their own that is deleted is gone.

## In the runner

In the [runner](../usage/browsing.md#the-runner), a part that is a short name of the directory it is looked up in (the whole short name, ignoring case) means the redirect, before any entry:

- **As the last part**, the redirect is the first result, so it is the one chosen. It shows its `title` or else its short name, and where it leads; the entries that match are listed below it as always. Choosing it goes to the target itself, as its link in the listing does, but always in the same tab.
- **Before the last part**, the query goes on in the target, if it is a directory the user may open (a query of the target is left out). `cats/2026` finds what `/catPictures` has of that name. Where the target is anything else, the part is matched among the entries as if it were no short name.

Only the whole short name counts, also for one that is listed or the user's own: a part of one, or of its title, finds nothing, so nobody finds out by typing which redirects there are. One that isn't listed is found too, as whoever knows it could open its address. Like everything in the runner, it is only looked for in directories the user may read.

## Redirects and names

A redirect comes before an entry of the same name, so the two are kept apart where the app can:

- **Saving refuses** a short name that names an entry in the directory (see above).
- **A new entry can't take a short name's name:** creating, uploading, renaming, copying or moving an entry to a name that is a short name in its directory, in the configuration or in the user's own preferences, is refused (400, with the reason). The short name is no secret to them: opening the address would show it. This also holds while the user's preferences are [disabled](editing.md#disabling-preferences), so that the two aren't in each other's way once they are enabled again.

Where it still happens (a file put on the server by hand, a configuration edited by hand, or another user giving an entry the name of a user's own short name, which nobody but that user knows of), the entry is still listed, and opening it leads to the target, with the message that says where it was led from. That is the hint to change the redirect or the name.

## What a redirect tells

A redirect is answered before any permission is looked at, for everyone, anonymous users included, and also where the directory it is in may not be read or a password locks it. So whoever opens its address learns where it leads, and that its directory is there. **A redirect is public to everyone who tries its address**: what it leads to stays as closed as its permissions make it, but a redirect in a hidden directory tells of that directory. A user's own redirects are for them alone, and tell nobody else anything.

But nobody is told which short names there are to try. What applies to a directory (`?preferences`, see [Editing preferences](editing.md#the-preferences-of-an-entry)) shows:

| Redirect | Shown to |
|---|---|
| Of the configuration, not listed | Admins |
| Of the configuration, `listed` | Who sees it in the listing: whoever may read the directory (and admins) |
| Of a user's own preferences | That user |

For everyone but admins, a comment there says that redirects that aren't listed are left out, always and whether there are any or not, so that it tells nothing about this directory. So an unlisted redirect is as good as an address that isn't linked anywhere: it can be guessed, so it is no protection for what it leads to (the permissions of the target are).
