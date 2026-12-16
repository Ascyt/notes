using Notes.Features.Auth;

namespace Notes.Tests.Unit.Permissions;

/// <summary>How the listed lists are resolved (docs/administration/permissions.md, "What they mean"): like the other kinds, on their own.</summary>
public sealed class EntryListedTests : IDisposable
{
    private readonly TempNotes _notes = new();

    public void Dispose() => _notes.Dispose();

    [Fact]
    public void What_no_layer_says_anything_about_is_listed()
    {
        _notes.Files.Config("", Cfg.Folder(Cfg.Perms(inherit: false, rwReadOnly: ["a"])));
        _ = _notes.Files.File("a/b.md");

        Assert.True(_notes.Get(Users.Alice, "a/b.md").Listed);
        Assert.True(_notes.Get(Users.Anonymous, "a").Listed);
    }

    [Fact]
    public void The_nearest_layer_that_mentions_the_user_decides_and_deny_beats_allow()
    {
        _notes.Files.Config("", Cfg.Folder(Cfg.Perms(inherit: false, rwReadOnly: ["a"], listedAllow: ["l"])));
        _notes.Files.Config("hidden", Cfg.Folder(Cfg.Perms(listedAllow: ["g:team"], listedDeny: ["l"]),
            ("shown.md", Cfg.Perms(listedAllow: ["l"]))));
        _ = _notes.Files.File("hidden/shown.md");
        _ = _notes.Files.File("hidden/other.md");
        _notes.Files.Config("hidden/sub", Cfg.Folder(Cfg.Perms(listedAllow: ["l"])));

        Assert.False(_notes.Get(Users.Alice, "hidden").Listed);
        Assert.True(_notes.Get(Users.Alice, "hidden/shown.md").Listed);
        // A file without a listed list of its own inherits the folder's; a subfolder with one of its own doesn't
        Assert.False(_notes.Get(Users.Alice, "hidden/other.md").Listed);
        Assert.True(_notes.Get(Users.Alice, "hidden/sub").Listed);
        // Anonymous users aren't "l": nothing says anything about them there
        Assert.True(_notes.Get(Users.Anonymous, "hidden").Listed);
        // Reading isn't touched
        Assert.True(_notes.Get(Users.Alice, "hidden/other.md").CanRead);
    }

    [Fact]
    public void Admins_are_listed_by_the_lists_too_but_may_still_do_everything()
    {
        _notes.Files.Config("", Cfg.Folder(Cfg.Perms(inherit: false, listedDeny: ["l"])));
        _ = _notes.Files.File("a.md");

        EntryAccessInfo access = _notes.Get(Users.Admin, "a.md");

        Assert.False(access.Listed);
        Assert.True(access.CanWrite && access.CanDelete);
    }
}
