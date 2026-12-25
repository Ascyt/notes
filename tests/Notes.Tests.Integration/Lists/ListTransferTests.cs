using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.ZippedFolders;
using Notes.Tests.Integration.Archives;

namespace Notes.Tests.Integration.Lists;

/// <summary>What the definition of a list goes along with (docs/administration/lists.md, What it applies to): its directory, whoever does it.</summary>
public sealed class ListTransferTests() : ArchiveTest(new NotesAppFactory()), IAsyncDisposable
{
    private const string File = ListDefinitions.FileName;
    private static readonly string Definition = ListDefinitions.Of("\"born\": \"line\"");

    public async ValueTask DisposeAsync() => await App.DisposeAsync();

    /// <summary>
    /// Zips the archived folder, as it isn't used for a while. (The last request into it may end only after its answer was read, and counts
    /// as use of it until then, so it may take another while.)
    /// </summary>
    private async Task ZipAsync(string directory)
    {
        ArchivedFolders archives = App.Services.GetRequiredService<ArchivedFolders>();
        TimeSpan untilZipped = TimeSpan.FromMinutes(App.Services.GetRequiredService<Config>().Archives.ZipAfterMinutes) + TimeSpan.FromSeconds(1);
        for (int attempt = 0; attempt < 10 && !archives.IsZipped(Tree.Physical(directory)); attempt++)
        {
            App.Time.Advance(untilZipped);
            using IServiceScope scope = App.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ZipIdleArchivesJob>().RunAsync();
        }
    }

    private async Task IsListAsync(string directory)
    {
        Assert.Equal(Definition, Tree.Read(directory + "/" + File));
        // (The app knows of it, too)
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/" + directory + "?listdef"));
    }

    [Fact]
    public async Task Copying_moving_and_renaming_take_it_along()
    {
        _ = Tree.File("docs/" + File, Definition);
        _ = Tree.File("docs/nested/" + File, Definition);

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "copy", "team", "docs"));
        await IsListAsync("team/docs");
        await IsListAsync("team/docs/nested");

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "move", "team/sub", "team/docs"));
        await IsListAsync("team/sub/docs");
        await IsListAsync("team/sub/docs/nested");
        Assert.False(Tree.Exists("team/docs"));

        HttpResponseMessage renamed = await Client.PostAsync(Users.Alice, "/team/sub/docs?rename=people");
        Assert.True((int)renamed.StatusCode < 400);
        await IsListAsync("team/sub/people");
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Admin, "/team/sub/docs?listdef"));
    }

    [Fact]
    public async Task A_move_that_leaves_something_behind_leaves_it_there_too()
    {
        // What alice doesn't know of stays where it is
        _ = Tree.File("docs/nested/unknown.md", "unknown");
        Tree.Config("docs/nested", Cfg.Folder(Cfg.Perms(), ("unknown.md", Cfg.Perms(rwDeny: ["g:team"], listedDeny: ["g:team"]))));
        _ = Tree.File("docs/nested/" + File, Definition);

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "move", "team", "docs/nested"));

        await IsListAsync("team/nested");
        await IsListAsync("docs/nested");
        Assert.Equal("unknown", Tree.Read("docs/nested/unknown.md"));
        Assert.False(Tree.Exists("docs/nested/b.md"));
    }

    [Fact]
    public async Task A_download_has_it()
    {
        _ = Tree.File("docs/nested/" + File, Definition);

        foreach (TestUser user in new[] { Users.Bob, Users.Admin })
            Assert.Contains("nested/" + File, await ZipNamesAsync(await Client.GetAsync(user, "/docs?download")));
        (_, byte[] bytes) = await PrepareAndDownloadAsync(Users.Alice, "/docs", "directory", "zip");
        Assert.Equal(Definition, ZipContents(bytes)["nested/" + File]);
    }

    [Fact]
    public async Task An_archived_folder_has_it_next_to_its_archive()
    {
        _ = Tree.File("docs/vault/note.md", "inside");
        _ = Tree.File("docs/vault/" + File, Definition);
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/vault?config",
            $$"""{ "version": "{{Cfg.Version}}", "gitignore": false, "archive": { "enabled": true }, "files": [] }"""));
        await IsListAsync("docs/vault");

        // Zipped, too, and unzipped again on the way
        await ZipAsync("docs/vault");
        Assert.True(Tree.IsFile("docs/vault/_.7z"));
        await IsListAsync("docs/vault");
        Assert.Contains(File, await ZipNamesAsync(await Client.GetAsync(Users.Alice, "/docs/vault?download")));

        // Changed and deleted there, while it is unzipped
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/vault?listdef", ListDefinitions.Of("")));
        Assert.Equal(ListDefinitions.Of(""), Tree.Read("docs/vault/" + File));
        await AssertStatus(HttpStatusCode.NoContent, await Client.DeleteAsync(Users.Admin, "/docs/vault?listdef"));
        Assert.False(Tree.Exists("docs/vault/" + File));
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/docs/vault?listdef"));
    }
}
