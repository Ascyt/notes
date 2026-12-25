# Migrations of the configuration files

How the format of `.config.json` is changed without breaking the files of existing installations. What versions mean for the files, and when they are migrated, is in [Configuration](../administration/configuration.md#versions-and-migrations).

`.perms.json` works the same, with a version and migrations of its own: `PermsVersions.Current` and `PermsMigrations.All` in place of `ConfigVersions.Current` and `ConfigMigrations.All`. So does `.listdef.json`, with `ListDefinitionVersions.Current` and the migrations given to `ListDefinitionMigrator`, and so does any other of [the app's own files](own-files.md). Only the first two can be from before there were versions: any other file without a version is invalid, and isn't changed.

A migration that moves something out of `.config.json` into `.perms.json` implements `ISplittingConfigMigration` (`MovePermsToOwnFile` is the one there is): `SplitOffPerms` gives the text of the `.perms.json`. The keywords move into `.keywords.json` in the same way. Wherever an old configuration is read (on disk, in an archive, in an earlier state of the history), what it splits off counts as the permissions next to it, until the two files are written.

## Adding a migration

1. The format is changed in the code (`ConfigParser`, `ConfigSchema`, `ConfigText.Default`, …) and in [Configuration](../administration/configuration.md), which also lists the migrations.
2. A class implements `IConfigMigration` (`src/Notes/Features/Configuration/Migrations`): `Version` (what a file is at afterwards), `Description`, and `Apply(JsonObject root)`, which changes the file's root object in place. It sees the format of the version before it, and does not set `version`. It throws an `InvalidOperationException` if the file isn't what it can work with: nothing is saved then. A migration that only adds something implements `ITextConfigMigration` too, whose `ApplyToText(string text)` makes the change in the text (with `ConfigText`), so that the file keeps its comments, and can add one of its own (`AddNoPassword` does). The migrator uses it as long as no step before it in the same run read the file into an object; after one did, it uses `Apply`, which makes the same change.
3. It is added to `ConfigMigrations.All`, and `ConfigVersions.Current` (`src/Notes/Features/Configuration/Migrations/ConfigVersions.cs`) is raised to its version (or higher; the app doesn't start if a migration leads past it, or if two lead to the same version). The version follows what changed: major only where the migration loses data, minor for everything else that changes the format (something new, something renamed), patch for a fix. (2.0.0, and 3.0.0 of the users' preferences, only renamed something; they were made before this rule.)
4. A test reads a file of the old format (`ConfigMigratorTests` shows how). The tests write their files with the current version (`Cfg.Version`) by themselves.

For example, a migration that moves `perms` into an object `access`:

```csharp
public sealed class MovePermsIntoAccess : IConfigMigration
{
    public SemVersion Version => new(1, 2, 0);
    public string Description => "perms moves into access.perms";

    public void Apply(JsonObject root)
    {
        JsonNode perms = root["perms"] ?? throw new InvalidOperationException("There is no perms.");
        _ = root.Remove("perms");
        root["access"] = new JsonObject { ["perms"] = perms };
    }
}
```

Migrations are never changed or removed once they were released: a file can be as old as the first version.
