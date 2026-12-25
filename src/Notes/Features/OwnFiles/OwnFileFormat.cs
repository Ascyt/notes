using Notes.Features.Configuration.Migrations;

namespace Notes.Features.OwnFiles;

/// <summary>
/// The format of a kind of file besides those with settings, registered by its feature (<see cref="OwnFileServices.AddOwnFileFormat"/>), so that
/// files of an older version are brought up to date on disk when the app starts (<see cref="Configuration.FolderConfigStore.MigrateAll"/>).
/// </summary>
public sealed record OwnFileFormat(OwnFile File, ConfigMigrator Migrator);
