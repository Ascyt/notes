# Preferences

How the app looks and behaves for an entry (how a directory is ordered, what a new file is called, which editor opens, whether an entry is frozen) is a set of *options*. Each option can be set in several places, and the first of these that sets it wins:

> **Order:** forced option > URL parameter > local preference > user preference > option > inferred > default

1. **Forced options**: `forcedOptions` in the configuration of a directory or file (`.config.json`), by admins, for everyone. Nothing can set them otherwise.
2. **URL parameters**: in the address, for that page only (`?lock=readonly`, `?theme=light`).
3. **Local preferences**: in the browser, for the few options that only the page applies, such as the theme; also what is chosen on a page, such as the zoom.
4. **User preferences**: saved on the server for each user, for every browser they log in from. A user can [disable](preferences/editing.md#disabling-preferences) these and the local ones on their account page.
5. **Options**: `options` in the configuration, by admins, for everyone who doesn't choose otherwise.
6. **Inferred**: what follows from the environment (a phone gets the simple editor, a Markdown file is shown by its title).
7. **Default**: the option's own default.

Preferences never give anyone more than the [permissions](administration/permissions.md) do. Permissions are decided first, and options can only take away from what they allow (a lock), never add to it.

Every page of an entry has the sliders button in its toolbar (P). It opens the preferences of that entry: what the user set for it, next to every option with the value that applies and where that value comes from.

- [Where options are set](preferences/layers.md): the layers, which one wins, `inherit`, which options an entry passes on to what is in it, and how each layer is stored.
- [The options](preferences/options.md): every option, with its values and default.
- [The listing](preferences/listing.md): titles, pinned entries, the order of a directory, and the names of new entries.
- [Locks](preferences/locks.md): freezing an entry (`readonly`), closing it (`locked`) or hiding it (`hidden`), also for admins.
- [Redirects](preferences/redirects.md): short addresses that lead somewhere else, inside the app or out of them.
- [Editing preferences](preferences/editing.md): the preferences page of an entry, and the account page.
