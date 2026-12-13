# Redirects

> **Order:** forced option > URL parameter > local preference > user preference > option > inferred > default

A redirect is a short address that leads somewhere else: a keyword in a directory, with the address it stands for. With `"cats": "/catPictures"` in the redirects of the root, `/cats` opens `/catPictures`, and `/cats/2026/tabby.jpg` opens `/catPictures/2026/tabby.jpg`. The target can also be outside the notes: `"funny-video": "https://youtube.com/watch?v=…"` in `/links` makes `/links/funny-video` open the video.

A redirect only replaces an address with another, and the browser always ends up at the address it leads to. What is there is decided as for any address, by the permissions of the target. The redirect itself is decided before any permission is looked at: whoever opens its address is led on.

## Where they are set

`redirects` is an option of a directory, and applies to what is in it (*contents only*): its keywords are names in that directory. A file's block can't have it.

```jsonc
// In the configuration of /links, or in a user's preferences for the path /links
"options": {
  "redirects": {
    // Not listed: only its address leads to it.
    "cats": "/catPictures",
    // Listed in the listing of /links, under "Redirects".
    "funny-video": { "to": "https://youtube.com/watch?v=…", "listed": true }
  }
}
```

A redirect is either the target alone, or `{ "to": target, "listed": true|false }` (`listed` is `false` where it isn't written).

Like every option, redirects can be set in the configuration (`options` and `forcedOptions`, for everyone) and in a user's preferences (for that user only: shortcuts of their own), not locally or in the address. They are decided keyword by keyword: for each keyword, the first layer that has it decides (see [Where options are set](layers.md)), and `"keyword": null` takes away a redirect of that keyword that a layer below has. A user's `"cats": "/dogs"` leads them to `/dogs`; another user still gets `/catPictures`, unless the configuration's redirect is in `forcedOptions`.

## Keywords and targets

- **A keyword** is one name, with the rules of a [name of a new entry](../development/user-input.md#names-of-new-entries) (no `/`). Keywords are compared ignoring case, as names are: one block may not have the same keyword twice, in any case (`"Cats"` and `"cats"`). Several keywords may lead to the same target.
- **A target** is one of:
  - **a path from the root**, starting with `/`: `/catPictures/2026`;
  - **a path from the directory** the keyword is in, without a `/` at the start: `longB`, `../other` (`..` goes up, never above the root);
  - **an address of another site**: `http://…`, `https://…` or `mailto:…`, at most 2048 characters, without spaces or control characters. Nothing else (`javascript:`, `data:`, …) is a target.

  A path is a path of names, each one that could be looked up at all (see [Paths](../development/user-input.md#paths)), and at most `Config:Limits:MaxPathBytes` long; it has no query and need not exist. A path that leads to the app's own addresses (`/_/…`) isn't one.

Saving refuses a keyword that is the name of an entry that is in the directory now, and a target that isn't one of the above, with the reason. A target that leads above the root or to the app's own addresses all the same (in a configuration edited by hand) is left out where an address is followed: the name is looked up as an entry, as if it were no keyword.

## How an address is followed

An address is followed one name at a time, from the root, as the app finds every entry (see [Paths](../development/user-input.md#paths)). At each directory on the way, before the next name is looked up as an entry, it is looked up among the redirects of that directory:

- If it is a keyword there, the address so far, with that name, is replaced by the target, and what is left of the address is followed from the target on.
- If it isn't, the name is looked up as an entry, as always.

A redirect replaces one name, and what follows is followed as usual, redirects included. The target itself is not looked up among redirects again: redirects chain from one name to the next, never at the same name.

| Redirects | Address | Leads to |
|---|---|---|
| Root: `"a": "/longA"` | `/a/x.md` | `/longA/x.md` |
| Root: `"a": "/longA"`; `/longA`: `"b": "longB"` | `/a/b/x.md` | `/longA/longB/x.md` |
| Root: `"a": "/x/y"`; `/x`: `"y": "/z"` | `/a` | `/x/y` (the target isn't followed again) |
| Root: `"cats": "/catPictures"`, `"kittens": "/catPictures"` | `/kittens` | `/catPictures` |
| `/links`: `"funny-video": "https://youtube.com/watch?v=…"` | `/links/funny-video` | The video |
| `/links`: `"docs": "https://example.com/manual"` | `/links/docs/install` | `https://example.com/manual/install` |

As every step takes a name of the address away, following always ends, and needs no limit.

- **What is left after a target of another site** is put at the end of its path, before its query: `/links/docs/install` with `"docs": "https://example.com/manual?lang=en"` leads to `https://example.com/manual/install?lang=en`. A `mailto:` target takes nothing after it: an address that goes on after its keyword answers like a missing path.
- **The query** of the address goes along to a target in the notes (`/cats?edit`, `/cats?before=…`). It doesn't go to another site, as it is the app's.
- **The app's own addresses** (`/_/…`) come first, and are never followed as redirects.
- **Only what the site shows**: redirects are looked at in the directories the site exposes (`Config:Exposed`, see [Using the notes in a site](../library.md)), never in one it doesn't show.
- **Archived directories**: the redirects of an archived directory are in its configuration, next to its archive, so they count while it is zipped. Those of directories inside it count once it is unzipped; the address unzips it as any address does, only for who may open it (see [Archived directories](../administration/archived-directories.md)).
- **Earlier states** (`?before=`, `?commit=`) are followed with the redirects as they are now, and the time goes along to the target.

## What the browser gets

The address the browser ends up showing is always the target's, without anything of the redirect left in it:

- **A page of the notes** (an entry shown, `?edit`, `?config`, `?preferences`, `?before=`, …): the server answers the request at once as it would answer the target's address, so no second request is made. The page carries the target's address; its script puts it in the address bar in place of the one that was opened (`history.replaceState`, keeping the part after `#`), and a message says where the address was led from ("Redirected from /cats"). The answer is the target's in every way: its status, its password prompt, its "not found".
- **Anything else of the notes** (`?raw`, `?download`, `?thumbnail`, and every other request a script makes): an HTTP redirect (302) to the target's address, with the query.
- **Another site**: an HTTP redirect (302) to its address. The browser goes there in place of the page.

Only `GET` (and `HEAD`) requests are followed. A `POST` or `DELETE` to an address with a redirect in it is answered as its address is, never sent on: a page always sends its requests to the address it shows, which is the target's.

## In the listing

A redirect with `"listed": true` is listed in the listing of its directory, under **Redirects**, after the other sections, by its keyword, with its target in the tooltip and an icon that says whether it leads into the notes or to another site. Its link leads to the target itself, not through the keyword: into the notes in the same tab, to another site in a new one (with `rel="noopener noreferrer"`).

It is listed for whoever sees the listing of the directory, and only there: the runner doesn't match keywords, and they aren't selected, copied, moved, renamed or deleted (they are no entries). A user's own listed redirects are listed for them only.

## Redirects and names

A redirect comes before an entry of the same name, so the two are kept apart where the app can:

- **Saving refuses** a keyword that names an entry in the directory (see above).
- **A new entry can't take a keyword's name:** creating, uploading, renaming, copying or moving an entry to a name that is a keyword in its directory, in the configuration or in the user's own preferences, is refused (400, with the reason). The keyword is no secret to them: opening the address would show it.

Where it still happens (a file put on the server by hand, a configuration edited by hand, or another user giving an entry the name of a user's own keyword, which nobody but that user knows of), the entry is still listed, and opening it leads to the target, with the message that says where it was led from. That is the hint to change the redirect or the name.

## What a redirect tells

A redirect is answered before any permission is looked at, for everyone, anonymous users included, and also where the directory it is in may not be read or a password locks it. So whoever opens its address learns where it leads, and that its directory is there. **A redirect is public to everyone who tries its address**: what it leads to stays as closed as its permissions make it, but a redirect in a hidden directory tells of that directory. A user's own redirects are for them alone, and tell nobody else anything.
