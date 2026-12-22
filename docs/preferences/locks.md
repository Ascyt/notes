# Locks

> **Order:** forced option > URL parameter > local preference > user preference > option > inferred > default

`lock` freezes an entry and everything in it, so that nothing is changed, moved or deleted by accident. It is a lock on top of the permissions, not a permission: it can only take away what the permissions allow, never give, and it applies to admins too. The entry's configuration stays editable (for admins, as always), so a lock can always be lifted where it was set.

| `lock` | The entry, and everything in it |
|---|---|
| `null` | Not locked (the default). |
| `"readonly"` | Can be opened, read, downloaded, selected and copied, but not changed: not saved or edited live, not renamed, moved or deleted, and nothing can be created, uploaded, copied or moved into it. |
| `"locked"` | As `readonly`, and it can't be opened either: it is listed with a lock, and can't be read, downloaded, selected or copied, nor its earlier states seen. |
| `"hidden"` | As `locked`, and not listed: as if it didn't exist. Its address answers like a missing one. |

`lock` is passed on: set on a directory, it applies to everything in it, unless something in it sets otherwise in a layer that comes first.

## Where it is set

As every option (see [Where options are set](layers.md)), in this order:

- **`forcedOptions`** of a configuration: for everyone, and nobody can set otherwise. A lock meant to hold goes here.
- **The address** (`?lock=readonly`): for that page only. A link that opens something read-only, so that whoever gets it doesn't change it by accident; they can take the parameter away, so it is no protection (see [URL parameters](layers.md#url-parameters)).
- **A user's preferences**: for that user only. This is how a user hides what they don't want to see (`"lock": "hidden"`) or freezes what they don't want to touch by accident. They lift it on the preferences page (see [Editing preferences](editing.md)).
- **`options`** of a configuration: for everyone who doesn't set otherwise. A user can lift it for themselves with `"lock": null` in their preferences (or `?lock=null` for one page), so this is a default, not a protection.

Local preferences can't set `lock`: it is decided by the server.

## What it does to operations

Everything that decides by the permissions decides by the lock too, after them (`IEntryAccess.GetAccess` applies it, as it applies password locks):

- `readonly` takes away `Write` and every `Create` level from the entry and everything in it.
- `locked` takes away `Read` too (and with it `History`, which needs `Read`).
- `hidden` also makes the entry not listed.

So a locked entry is treated as an entry the user may not read, and a hidden one as one that is neither readable nor listed, which the [security specification](../development/security-specification.md#known-openable-hidden) calls hidden. On top of that, unlike an entry the permissions close:

- **A tree with a locked entry in it is all or nothing.** Copying, moving, renaming or deleting a directory that holds a `readonly`, `locked` or `hidden` entry at any depth fails (copying only for `locked` and `hidden`: a `readonly` entry may be copied), and nothing is done. The message names the entry in the way, as the user may know of it (see below).
- **A download leaves out what is `locked` or `hidden`**, as it leaves out what may not be read, and says so.
- **The configuration stays editable**: for admins, `?config` of an entry that a lock hides still opens, as the entry is known to them but for the lock; so does `?preferences` for whoever would know the entry but for the lock. Changing the configuration itself is never locked, so turning archiving on or off, setting a password or editing permissions works as always.
- **Zipping and unzipping an archived directory** change nothing of the entries, and stay allowed in a locked directory (for who may otherwise do them).
- **Earlier states** are locked as the entry is now: the lock is an option of today, not of the time that is shown.

A copy of a `readonly` entry is not locked: it has the options of where it goes, as it has its permissions. (A directory an admin copies takes its `.config.json` along, and with it a lock in its `forcedOptions`.)

## Who sees it, and how

Locks apply to admins as to anyone. Admins see every entry hidden by a lock with the toolbar's crossed-out link (`?showUnlisted`, see [Permissions](../administration/permissions.md#what-they-mean)), marked; its link leads to its configuration, as it can't be opened.

### What is told about a lock

The permissions are decided first. A lock is only ever mentioned to a user who, without it, would be allowed what it takes away: someone who may not change a file anyway is told that they may not, as now, whether it is `readonly` or not; someone who may not read a directory doesn't learn that something in it is hidden. To everyone else, a lock says so:

- **`readonly`**: what can't be used is disabled, and its reason says that the entry is read-only, and whether the configuration or the user's own preferences say so.
- **`locked`**: the entry is listed with a lock that tells it apart from a lock of the permissions, and its tooltip says why. Opening it says the same.
- **`hidden`**: the listing of its directory says, in low emphasis below the listing, how many entries a lock hides there ("2 hidden entries"), counting only those the user would see listed without it.

Which directory's configuration sets a lock is only said to admins (see [Editing preferences](editing.md#where-a-value-comes-from)). A message about an operation that a lock refuses names the entry if the user would know it but for the lock, and never otherwise.

## Locks, passwords, locked users

They are three different things, and apply together:

- A [password](../administration/passwords.md) asks for itself and opens with it; a lock doesn't open, it is lifted in the configuration or the preferences.
- A [locked user](../administration/locked-users.md) may change nothing anywhere; a lock is about entries, for everyone it applies to.
