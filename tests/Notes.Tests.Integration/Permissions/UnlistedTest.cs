using Notes.Tests.Integration.Archives;

namespace Notes.Tests.Integration.Permissions;

/// <summary>What the tests of entries that aren't listed share: the base tree with some of docs unlisted.</summary>
public abstract class UnlistedTest(NotesAppFactory app) : ArchiveTest(app)
{
    /// <summary>docs/a.md isn't listed for anyone (but admins who ask), docs/nested isn't listed for those logged in, b.md in it is.</summary>
    protected void UnlistSomeOfDocs()
    {
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(listedAllow: ["l"]), ("a.md", Cfg.Perms(listedDeny: ["l", "a"]))));
        Tree.Config("docs/nested", Cfg.Folder(Cfg.Perms(listedDeny: ["l"]), ("b.md", Cfg.Perms(listedAllow: ["l"]))));
    }
}
