# Administration

Setting up and running a site of the app, and what admins can do in it. Admins are the users with the `admin` realm role in Keycloak: they may do everything with the entries, edit their permissions, and see the pages of the app that are for admins only.

- [Deployment](administration/deployment.md): what the stack is made of, setting it up on a server, backups.
- [Sessions](administration/sessions.md): logging in, how long a session lasts, "Remember me".
- [Configuration](administration/configuration.md): the `.config.json` of each directory, its editor, and how its format is kept up to date.
- [Permissions](administration/permissions.md): who may see and change what, and the `.perms.json` of each directory, in which it is written down.
- [Preferences](preferences.md): the options of a directory or file in its configuration (`options`, `forcedOptions`), which users may set for themselves too, locks and redirects among them.
- [Keywords](administration/keywords.md): names that Markdown files can mention a directory or file by, and which of them the files of a directory can use. They are in the `.keywords.json` of each directory.
- [The definition of a list](administration/lists.md): the `.listdef.json` that makes a directory a list, with the fields of its files and their types.
- [Passwords](administration/passwords.md): a password on a directory or file, which everyone (admins too) needs to open it.
- [Archived directories](administration/archived-directories.md): a directory kept in an archive, unzipped while it is used.
- [History](administration/history.md): the git repository that keeps every change to the entries, and when it commits.
- [Bridges](administration/bridges.md): directories of the app kept in folders of their own (another folder, another drive).
- [Locked users](administration/locked-users.md): letting a user read but change nothing, from the list of open tabs or Keycloak.
- [Kill switch](administration/kill-switch.md): shutting the whole site down at once, and bringing it back; switching off only the storage operations.
- [Limits](administration/limits.md): how large uploads, texts, paths and converted images may be.
- [Background jobs](administration/jobs.md): what runs by itself, and when.
