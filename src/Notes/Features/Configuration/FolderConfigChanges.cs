using System.Security.Claims;
using Notes.Features.Configuration.Migrations;
using Notes.Features.History;

namespace Notes.Features.Configuration;

/// <summary>
/// Changes a part of a folder's configuration for a user, and leaves the rest of its text as it is. Whether the user may do it, and whether the
/// text is valid, is checked by whoever changes it, who also holds the lock.
/// </summary>
public sealed class FolderConfigChanges(FolderConfigStore store, ConfigMigrator migrator, HistoryService history)
{
    /// <summary>The text of the configuration of the folder (physical); for one without any, what its editor would begin with.</summary>
    public string TextOf(string folder)
        => store.ReadText(folder) ?? ConfigText.Default(FolderConfigStore.FileNamesOf(folder), migrator.Current, store.IsLeftOutOfHistory(folder),
            store.LeavesArchiveToAbove(folder));

    /// <summary>Writes the folder's configuration file, which the history sees as a save of it.</summary>
    public void Write(ClaimsPrincipal user, string folder, string text)
    {
        string path = store.ConfigPathOf(folder);
        history.BeforeChange(user, [path], text);
        store.WriteText(folder, text);
        history.AfterChange(user, [path], HistoryChangeKind.Save);
    }
}
