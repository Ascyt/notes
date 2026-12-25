using Notes.Features.Auth;

namespace Notes.Tests.Unit.Permissions;

/// <summary>Who may see and change the keywords of an entry: <c>keywordsAllow</c>, <c>keywordsReadonly</c>, <c>keywordsDeny</c>.</summary>
public sealed class KeywordsAccessTests : IDisposable
{
    private readonly TempNotes _notes = new();

    public void Dispose() => _notes.Dispose();

    private KeywordsAccess Of(TestUser user, string path) => _notes.Tree.GetKeywordsAccess(user.ToPrincipal(), _notes.P(path));

    [Fact]
    public void It_is_independent_of_the_configuration()
    {
        _notes.Files.Config("", Cfg.Folder(Cfg.Perms(inherit: false, rwAllow: ["l"], rwReadOnly: ["a"], configAllow: ["u:alice"], keywordsAllow: ["u:bob"])));

        Assert.Equal(KeywordsAccess.ReadAndWrite, Of(Users.Admin, ""));
        Assert.Equal(KeywordsAccess.None, Of(Users.Alice, ""));
        Assert.Equal(KeywordsAccess.ReadAndWrite, Of(Users.Bob, ""));
        Assert.Equal(KeywordsAccess.None, Of(Users.Anonymous, ""));
        Assert.Equal(ConfigAccess.None, _notes.Tree.GetConfigAccess(Users.Bob.ToPrincipal(), _notes.Root));
    }

    [Fact]
    public void It_is_inherited_and_a_list_further_down_decides()
    {
        _notes.Files.Config("", Cfg.Folder(Cfg.Perms(inherit: false, rwReadOnly: ["a"], keywordsAllow: ["u:alice"], keywordsReadonly: ["a"])));
        _notes.Files.Config("dir", Cfg.Folder(Cfg.Perms(keywordsReadonly: ["u:alice"], keywordsDeny: ["u:bob"]),
            ("own.md", Cfg.Perms(keywordsAllow: ["u:bob"]))));
        _notes.Files.Config("cut", Cfg.Folder(Cfg.Perms(inherit: false, rwAllow: ["l"])));

        Assert.Equal(KeywordsAccess.ReadAndWrite, Of(Users.Alice, "x.md"));
        Assert.Equal(KeywordsAccess.Read, Of(Users.Anonymous, "x.md"));
        Assert.Equal(KeywordsAccess.Read, Of(Users.Alice, "dir/x.md"));
        Assert.Equal(KeywordsAccess.None, Of(Users.Bob, "dir/x.md"));
        Assert.Equal(KeywordsAccess.ReadAndWrite, Of(Users.Bob, "dir/own.md"));
        Assert.Equal(KeywordsAccess.None, Of(Users.Alice, "cut"));
    }

    [Fact]
    public void Without_read_access_there_is_none()
    {
        _notes.Files.Config("", Cfg.Folder(Cfg.Perms(inherit: false, rwAllow: ["l"], keywordsAllow: ["l"])));
        _notes.Files.Config("closed", Cfg.Folder(Cfg.Perms(rwDeny: ["u:alice"])));
        _notes.Files.Dir("closed/inner");

        Assert.Equal(KeywordsAccess.None, Of(Users.Alice, "closed"));
        Assert.Equal(KeywordsAccess.None, Of(Users.Alice, "closed/inner"));
        Assert.Equal(KeywordsAccess.ReadAndWrite, Of(Users.Bob, "closed"));
    }

    [Fact]
    public void Permissions_of_an_older_version_give_what_they_gave_with_the_configuration()
    {
        _notes.Files.Config("", Cfg.Folder(Cfg.Perms(inherit: false, rwAllow: ["l"])));
        _notes.Files.Perms("dir", """
            { "version": "1.0.0", "perms": { "inherit": true, "configAllow": ["u:alice"], "configReadonly": ["l"] },
              "files": [{ "name": "a.md", "perms": { "inherit": true, "configDeny": ["u:alice"] } }] }
            """);

        foreach (TestUser user in new[] { Users.Alice, Users.Bob, Users.Anonymous })
            foreach (string path in new[] { "dir", "dir/a.md", "dir/b.md" })
                Assert.Equal((int)_notes.Tree.GetConfigAccess(user.ToPrincipal(), _notes.P(path)), (int)Of(user, path));
        Assert.Equal(KeywordsAccess.ReadAndWrite, Of(Users.Alice, "dir/b.md"));
        Assert.Equal(KeywordsAccess.None, Of(Users.Alice, "dir/a.md"));
    }
}
