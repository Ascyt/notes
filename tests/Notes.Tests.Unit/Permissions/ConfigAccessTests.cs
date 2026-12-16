using Notes.Features.Auth;

namespace Notes.Tests.Unit.Permissions;

/// <summary>Who may open and change the configuration of an entry: <c>configAllow</c>, <c>configReadonly</c>, <c>configDeny</c>.</summary>
public sealed class ConfigAccessTests : IDisposable
{
    private readonly TempNotes _notes = new();

    public void Dispose() => _notes.Dispose();

    private ConfigAccess Of(TestUser user, string path) => _notes.Tree.GetConfigAccess(user.ToPrincipal(), _notes.P(path));

    [Fact]
    public void Nobody_but_admins_has_it_unless_a_list_says_so()
    {
        _notes.Files.Config("", Cfg.Folder(Cfg.Perms(inherit: false, rwAllow: ["l"], rwReadOnly: ["a"])));

        Assert.Equal(ConfigAccess.ReadAndWrite, Of(Users.Admin, ""));
        Assert.Equal(ConfigAccess.None, Of(Users.Alice, ""));
        Assert.Equal(ConfigAccess.None, Of(Users.Anonymous, ""));
    }

    [Fact]
    public void It_is_inherited_and_a_list_further_down_decides()
    {
        _notes.Files.Config("", Cfg.Folder(Cfg.Perms(inherit: false, rwReadOnly: ["a"], configAllow: ["u:alice"], configReadonly: ["a"])));
        _notes.Files.Config("dir", Cfg.Folder(Cfg.Perms(configReadonly: ["u:alice"], configDeny: ["u:bob"]),
            ("own.md", Cfg.Perms(configAllow: ["u:bob"]))));
        _notes.Files.Config("cut", Cfg.Folder(Cfg.Perms(inherit: false, rwAllow: ["l"])));

        Assert.Equal(ConfigAccess.ReadAndWrite, Of(Users.Alice, ""));
        Assert.Equal(ConfigAccess.ReadAndWrite, Of(Users.Alice, "x.md"));
        Assert.Equal(ConfigAccess.Read, Of(Users.Anonymous, "x.md"));
        Assert.Equal(ConfigAccess.Read, Of(Users.Alice, "dir/x.md"));
        Assert.Equal(ConfigAccess.None, Of(Users.Bob, "dir/x.md"));
        Assert.Equal(ConfigAccess.ReadAndWrite, Of(Users.Bob, "dir/own.md"));
        Assert.Equal(ConfigAccess.None, Of(Users.Alice, "cut"));
    }

    [Fact]
    public void Without_read_access_there_is_none()
    {
        _notes.Files.Config("", Cfg.Folder(Cfg.Perms(inherit: false, rwAllow: ["l"], configAllow: ["l"])));
        _notes.Files.Config("closed", Cfg.Folder(Cfg.Perms(rwDeny: ["u:alice"])));
        _notes.Files.Dir("closed/inner");

        Assert.Equal(ConfigAccess.None, Of(Users.Alice, "closed"));
        Assert.Equal(ConfigAccess.None, Of(Users.Alice, "closed/inner"));
        Assert.Equal(ConfigAccess.ReadAndWrite, Of(Users.Bob, "closed"));
    }
}
