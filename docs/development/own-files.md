# The app's own files

What the app keeps in a directory to say something about it: `.config.json` ([the configuration](../administration/configuration.md)), `.perms.json` ([the permissions](../administration/permissions.md)), `.keywords.json` ([the keywords](../administration/keywords.md)) and `.listdef.json` ([the definition of a list](../administration/lists.md)). The code calls them own files (`src/Notes/Features/OwnFiles`), and this page is about adding another kind.

## What every kind gets by itself

`OwnFile.All` lists the kinds. Whatever has to do with all of them goes by that list, so each one:

- is no entry: it is never listed, and nothing can be created, uploaded or renamed to its name;
- goes along when its directory is moved or renamed;
- lies next to the archive of an [archived directory](../administration/archived-directories.md), so that it can be read while that is zipped (it is not encrypted with the archive);
- is always kept in the [history](../administration/history.md), but isn't shown there;
- is in the index of which directory has which file, so that no request looks for it on the disk, and is found by the rescan if it was changed by hand;
- is brought up to date on disk when the app starts, if its format changed.

What differs is `IsSettings`:

| `IsSettings` | For | Copying the directory | Downloading it | Unzipping an uploaded archive |
|---|---|---|---|---|
| `true` | What decides who may do what, or what not everyone who may open the directory may know (the keywords, which have a permission of their own) | Only an admin's copy has it | Has what the user may see of it, unless it is unticked | Brings it in if that is chosen, by who may change it there, and checked as if it were saved |
| `false` | Anything else | Takes it along, whoever does it | Has it, unless it is unticked | Brings it in, unless it is unticked |

So a kind with `IsSettings: false` must not hold anything that whoever may open the directory may not know, or that gives access to anything. When in doubt, it is `true` ([principle 5](principles.md#5-when-in-doubt-deny)).

## Adding a kind

1. **The specification:** what it is for, and who may see and change it (in the [security specification](security-specification.md)).
2. **The kind:** a property in `OwnFile`, and its place in `OwnFile.All`. The permissions stay first and the configuration last.
3. **The format:** a migrator with a version of its own, registered with `AddOwnFileFormat` (see [Migrations of the configuration files](config-migrations.md)), and a class that reads and checks the text. `ConfigProblems` collects what is wrong with it.
4. **Reading it:** a class that derives from `OwnFileStates<TState>`. It only says what a text means (`Parse`), and what counts where there is no file or it can't be read. The base class reads each file once and keeps it until something changes. (The permissions and the keywords are read together with the configuration instead, by `FolderConfigStore`, as an old configuration still has them in it.)
5. **Changing it:** an [action](../development.md#adding-an-action) that checks who may do it, then saves with `SettingsSaving.SaveAsync` and `OwnFileChanges.Save`, and deletes with `OwnFileChanges.DeleteAsync`. These take care of the locks, the history and the index.
6. **Downloading and unzipping:** what a user gets of it (`DownloadedOwnFiles`), who may bring it in, and what is checked then (`IncomingOwnFiles`), with the name of its box in `OwnFileTexts`.
7. **The page:** a view model, its place in `Index.cshtml` and `Index.cshtml.cs`, and a button in the toolbar. Its parameter goes into `EntryViews`, so that it can't be combined with another view or an earlier state. The page can use the configuration editor, as that of a list does.

The definition of a list (`src/Notes/Features/Lists`, `src/Notes/Pages/ListDefinitionEditor`) is the example to go by. The permissions and the configuration are read together, as an old configuration can have the permissions in it, so they have a class of their own (`FolderConfigStore`).
