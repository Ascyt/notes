using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Configuration;

namespace Notes.Tests.Integration.Requests;

/// <summary>
/// A request looks at no configuration on disk that the app knows already (principles.md, 22): which folders have one is in the index, and
/// what each says is read when the app starts or finds it (the rescan), and once more after the app changed it, however many checks ask about it.
/// </summary>
public sealed class RequestDiskReadsTests(NotesAppFactory app) : IntegrationTest(app)
{
    private FolderConfigStore Configs => App.Services.GetRequiredService<FolderConfigStore>();

    private async Task<long> ConfigReadsOf(TestUser user, string address)
    {
        long before = Configs.DiskReads;
        await AssertStatus(System.Net.HttpStatusCode.OK, await Client.GetAsync(user, address));
        return Configs.DiskReads - before;
    }

    [Fact]
    public async Task A_file_five_directories_down_reads_only_the_configurations_that_changed()
    {
        Tree.File("a/b/c/d/e/note.md", "deep");
        foreach (string folder in new[] { "a", "a/b", "a/b/c", "a/b/c/d", "a/b/c/d/e" })
            Tree.Config(folder, Cfg.Folder());

        // Found by the rescan, which read them; keywords, which are made of all configurations, need no other either
        Assert.Equal(0, await ConfigReadsOf(Users.Alice, "/a/b/c/d/e/note.md"));

        Configs.WriteText(Tree.Physical("a/b"), Configs.ReadText(Tree.Physical("a/b"))!);
        Assert.Equal(1, await ConfigReadsOf(Users.Alice, "/a/b/c/d/e/note.md"));
        Assert.Equal(0, await ConfigReadsOf(Users.Alice, "/a/b/c/d/e/note.md"));
        Assert.Equal(0, await ConfigReadsOf(Users.Admin, "/a/b/c/d/e/note.md"));
    }

    [Fact]
    public async Task A_directory_reads_only_those_that_changed_of_the_directories_it_lists()
    {
        foreach (string folder in new[] { "a/b/x", "a/b/y", "a/b/z" })
        {
            Tree.File(folder + "/one.md", "x");
            Tree.Config(folder, Cfg.Folder());
        }
        // One without a configuration of its own is never looked at
        Tree.File("a/b/plain/one.md", "p");

        Assert.Equal(0, await ConfigReadsOf(Users.Alice, "/a/b"));

        // Moved by the app: what is in it is read again where it is now
        Directory.Move(Tree.Physical("a/b/x"), Tree.Physical("a/b/w"));
        Configs.TreeMoved(Tree.Physical("a/b/x"), Tree.Physical("a/b/w"));
        Assert.Equal(1, await ConfigReadsOf(Users.Alice, "/a/b"));
        Assert.Equal(0, await ConfigReadsOf(Users.Alice, "/a/b"));
        Assert.Equal(0, await ConfigReadsOf(Users.Admin, "/a/b"));
    }
}
