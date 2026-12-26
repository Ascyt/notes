using System.IO.Compression;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Helpers;
using Notes.Features.Operations;
using Notes.Features.ZippedFolders;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.ZippedFolders;

/// <summary>
/// Below an <c>onLowestLevel</c> folder, a folder that contains archived folders is never archived itself
/// (docs/administration/archived-directories.md, Only the lowest directories): not while uploads are unzipped into it, nor for the files put
/// into it later; and one that was archived around them is turned off again. In docs/media, which each test sets up.
/// </summary>
public sealed class ArchiveAroundArchivedTests() : PasswordTest(new NotesAppFactory()), IAsyncDisposable
{
    private const string Secret = "correct horse";

    public async ValueTask DisposeAsync() => await App.DisposeAsync();

    private T Service<T>() where T : notnull => App.Services.GetRequiredService<T>();

    private ArchivedFolders Archives => Service<ArchivedFolders>();
    private FolderZipper FolderZipper => Service<FolderZipper>();

    // (One in an unzipped folder is in the copy of that)
    private ArchiveState? StateOf(string folder) => Archives.ArchiveStateOf(
        Path.Combine(Archives.WhereItIsNow(Path.GetDirectoryName(Tree.Physical(folder))!), Path.GetFileName(folder)));

    private static string WithArchive(JsonObject? archive, string? password = null)
    {
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = archive;
        if (password is not null)
            config["password"] = password;
        return config.ToJsonString();
    }

    private async Task ArchiveLowestLevelAsync(bool encrypted = false)
        => await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/media?config", WithArchive(
            new JsonObject { ["enabled"] = true, ["onLowestLevel"] = true, ["encrypted"] = encrypted }, encrypted ? Secret : null)));

    private async Task RunJobAsync()
    {
        using IServiceScope scope = App.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ZipIdleArchivesJob>().RunAsync();
    }

    private async Task UploadAsync(string directory, string name, byte[] bytes, bool unzip = false)
    {
        string id = await BodyOf(await Client.PostAsync(Users.Alice, $"/{directory}?upload=start"));
        await AssertStatus(HttpStatusCode.OK,
            await Client.PostBytesAsync(Users.Alice, $"/{directory}?upload={id}&name={name}&offset=0&last{(unzip ? "&unzip" : "")}", bytes));
    }

    /// <summary>The page is that of the folder around, so the request itself doesn't lead into the archived one.</summary>
    [Fact]
    public async Task Uploading_into_a_zipped_folder_inside_unzips_it_first()
    {
        _ = Tree.File("docs/media/2026/beach/there.md", "x");
        await ArchiveLowestLevelAsync();
        Assert.True(await FolderZipper.ZipAsync(Tree.Physical("docs/media/2026/beach"), onlyIfIdle: false, stopsWhenOpened: false));

        string id = await BodyOf(await Client.PostAsync(Users.Alice, "/docs/media?upload=start&folder=2026/beach"));
        HttpResponseMessage last = await Client.PostBytesAsync(Users.Alice, $"/docs/media?upload={id}&name=new.md&offset=0&last&folder=2026/beach",
            "new"u8.ToArray());

        await AssertStatus(HttpStatusCode.OK, last);
        Assert.Equal("docs/media/2026/beach/new.md", await BodyOf(last));
        Assert.Equal(ArchiveState.Unzipped, StateOf("docs/media/2026/beach"));
        Assert.False(File.Exists(Path.Combine(Tree.Physical("docs/media/2026/beach"), "new.md"))); // (next to the archive)
        Assert.Equal("new", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/media/2026/beach/new.md?download")));
    }

    private static byte[] ZipWith(string name)
    {
        using MemoryStream bytes = new();
        using (ZipArchive zip = new(bytes, ZipArchiveMode.Create, leaveOpen: true))
        using (StreamWriter writer = new(zip.CreateEntry(name).Open()))
            writer.Write(name);
        return bytes.ToArray();
    }

    private static async Task Eventually(Func<bool> condition, string what)
    {
        DateTime end = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (!condition())
        {
            if (DateTime.UtcNow > end)
                Assert.Fail("Timed out waiting until " + what);
            await Task.Delay(20, Cancellation);
        }
    }

    private async Task<string> ContentsOf(string address)
    {
        HttpResponseMessage response = await Client.GetAsync(Users.Alice, address + "?download");
        await AssertStatus(HttpStatusCode.OK, response);
        return await BodyOf(response);
    }

    /// <summary>
    /// docs/media/2026 archived with docs/media/2026/a archived in it (zipped), and with loose.md and plain/p.md: a was moved into it.
    /// </summary>
    private async Task ArchivedAroundArchivedAsync()
    {
        Tree.File("docs/media/2025/a/x.md", "x");
        Tree.File("docs/media/2026/loose.md", "loose");
        Tree.File("docs/media/2026/plain/p.md", "p");
        await ArchiveLowestLevelAsync();
        Assert.Equal(ArchiveState.Unzipped, StateOf("docs/media/2026"));
        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "move", "docs/media/2026", "docs/media/2025/a"));
        // (The move itself leaves it to the job)
        Assert.NotNull(Archives.MountedAt(Tree.Physical("docs/media/2026")));
    }

    // ---- Uploads that are unzipped

    [Fact]
    public async Task Many_uploaded_archives_become_archived_folders_of_their_own_and_the_one_around_them_never()
    {
        _ = Directory.CreateDirectory(Tree.Physical("docs/media/2026"));
        await ArchiveLowestLevelAsync();
        // All of them are uploaded before the first one is unzipped, and the job runs meanwhile
        StorageOperations operations = Service<StorageOperations>();
        Notes.Features.Operations.Switching.StorageOperationsSwitch storageSwitch = Service<Notes.Features.Operations.Switching.StorageOperationsSwitch>();
        _ = storageSwitch.Set(on: false, "a test");
        await UploadAsync("docs/media/2026", "broken.zip", "not a zip"u8.ToArray(), unzip: true);
        foreach (string name in new[] { "a", "b", "c" })
            await UploadAsync("docs/media/2026", name + ".zip", ZipWith(name + ".md"), unzip: true);
        Assert.Null(StateOf("docs/media/2026"));

        _ = storageSwitch.Set(on: true, "a test");
        await Eventually(() => Directory.GetFiles(Tree.Physical("docs/media/2026"), "*.zip").Length == 1 && operations.Running.Count == 0,
            "all of them are unzipped, but for the broken one");
        await RunJobAsync();

        Assert.Null(StateOf("docs/media/2026"));
        foreach (string name in new[] { "a", "b", "c" })
        {
            Assert.Equal(ArchiveState.Unzipped, StateOf("docs/media/2026/" + name));
            Assert.Equal(name + ".md", await ContentsOf($"/docs/media/2026/{name}/{name}.md"));
        }
        Assert.True(Tree.Exists("docs/media/2026/broken.zip"));
    }

    [Fact]
    public async Task A_single_archive_is_unzipped_into_an_archived_folder_also_next_to_a_file_that_came_meanwhile()
    {
        _ = Directory.CreateDirectory(Tree.Physical("docs/media/2026"));
        await ArchiveLowestLevelAsync();
        Notes.Features.Operations.Switching.StorageOperationsSwitch storageSwitch = Service<Notes.Features.Operations.Switching.StorageOperationsSwitch>();
        _ = storageSwitch.Set(on: false, "a test");
        await UploadAsync("docs/media/2026", "a.zip", ZipWith("a.md"), unzip: true);
        // Unzipped, it waits for another operation to be put in place
        IDisposable held = await Task.Run(() => Service<EntryLocks>().EnterAsync(Tree.Physical("docs/media/2026/other")), Cancellation);
        _ = storageSwitch.Set(on: true, "a test");
        await Eventually(() => Service<StorageOperations>().Running.Any(operation => operation.Work.Status.IsWaiting), "it waits");
        Tree.File("docs/media/2026/loose.md", "loose");
        await RunJobAsync();
        held.Dispose();

        await Eventually(() => !Tree.Exists("docs/media/2026/a.zip"), "it is unzipped");
        await RunJobAsync();

        Assert.Equal(ArchiveState.Unzipped, StateOf("docs/media/2026/a"));
        Assert.Null(StateOf("docs/media/2026"));
        Assert.Equal("loose", Tree.Read("docs/media/2026/loose.md"));
    }

    [Fact]
    public async Task An_entry_left_of_an_upload_that_is_gone_doesnt_keep_its_folder_from_being_archived()
    {
        _ = Directory.CreateDirectory(Tree.Physical("docs/media"));
        await ArchiveLowestLevelAsync();
        Tree.File("docs/media/2026/x.md", "x");
        Assert.True(Service<Notes.Features.Configuration.FolderConfigStore>().UnzipPending(Tree.Physical("docs/media/2026"), "gone.zip"));

        await RunJobAsync();

        Assert.Equal(ArchiveState.Unzipped, StateOf("docs/media/2026"));
    }

    /// <summary>With an <c>archive</c> of its own, it would take what is in it out of what is archived.</summary>
    [Fact]
    public async Task A_configuration_the_app_or_the_editor_begins_leaves_archiving_to_the_folder_above()
    {
        _ = Directory.CreateDirectory(Tree.Physical("docs/media/2026"));
        _ = Directory.CreateDirectory(Tree.Physical("docs/media/2027"));
        await ArchiveLowestLevelAsync();

        _ = Service<Notes.Features.Configuration.FolderConfigStore>().UnzipPending(Tree.Physical("docs/media/2026"), "a.zip");
        Assert.Matches(@"""archive"":\s*null", Tree.ReadConfig("docs/media/2026"));

        string editor = WebUtility.HtmlDecode(await BodyOf(await Client.GetAsync(Users.Admin, "/docs/media/2027?config")));
        Assert.Matches(@"archive(\\u0022|\\?""):\s*null", editor);
        string elsewhere = WebUtility.HtmlDecode(await BodyOf(await Client.GetAsync(Users.Admin, "/docs/nested?config")));
        Assert.DoesNotMatch(@"archive(\\u0022|\\?""):\s*null", elsewhere);
    }

    // ---- Files next to archived folders

    [Fact]
    public async Task Files_next_to_archived_folders_stay_ordinary_ones_and_new_folders_are_still_archived()
    {
        Tree.File("docs/media/2026/a/x.md", "x");
        await ArchiveLowestLevelAsync();
        Assert.True(await FolderZipper.ZipAsync(Tree.Physical("docs/media/2026/a")));

        await UploadAsync("docs/media/2026", "loose.md", "loose"u8.ToArray());
        await RunJobAsync();
        Assert.Null(StateOf("docs/media/2026"));
        Assert.Equal("loose", Tree.Read("docs/media/2026/loose.md"));

        Tree.File("docs/media/2026/b/y.md", "y");
        await RunJobAsync();
        Assert.Equal(ArchiveState.Unzipped, StateOf("docs/media/2026/b"));
        Assert.Equal(ArchiveState.Zipped, StateOf("docs/media/2026/a"));
        Assert.Null(StateOf("docs/media/2026"));
    }

    [Fact]
    public async Task Who_can_change_something_is_told_that_files_next_to_encrypted_folders_arent_encrypted()
    {
        Tree.File("docs/media/2026/a/x.md", "x");
        await ArchiveLowestLevelAsync(encrypted: true);

        async Task<bool> WarnsAsync(TestUser user, string address)
        {
            HttpResponseMessage page = await GetWithPasswordAsync(user, address, Secret);
            await AssertStatus(HttpStatusCode.OK, page);
            return (await BodyOf(page)).Contains("id=\"unencrypted-files\"");
        }

        Assert.False(await WarnsAsync(Users.Alice, "/docs/media/2026"));
        Tree.File("docs/media/2026/loose.md", "loose");
        Assert.True(await WarnsAsync(Users.Alice, "/docs/media/2026"));
        // (Those in an archived folder are encrypted; and who only reads could do nothing about it)
        Assert.False(await WarnsAsync(Users.Alice, "/docs/media/2026/a"));
        Assert.False(await WarnsAsync(Users.Bob, "/docs/media/2026"));
    }

    [Fact]
    public async Task Without_encryption_there_is_nothing_to_warn_of()
    {
        Tree.File("docs/media/2026/a/x.md", "x");
        await ArchiveLowestLevelAsync();
        Tree.File("docs/media/2026/loose.md", "loose");

        Assert.DoesNotContain("id=\"unencrypted-files\"", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/media/2026")));
    }

    // ---- One that was archived around archived ones

    [Fact]
    public async Task One_archived_around_archived_folders_is_an_ordinary_one_again_and_what_is_in_it_is_archived_by_itself()
    {
        await ArchivedAroundArchivedAsync();

        await RunJobAsync();

        Assert.Null(StateOf("docs/media/2026"));
        Assert.Null(Archives.MountedAt(Tree.Physical("docs/media/2026")));
        Assert.Equal("loose", Tree.Read("docs/media/2026/loose.md"));
        Assert.Equal(ArchiveState.Zipped, StateOf("docs/media/2026/a"));
        Assert.Equal(ArchiveState.Unzipped, StateOf("docs/media/2026/plain"));
        Assert.Equal("x", await ContentsOf("/docs/media/2026/a/x.md"));
        Assert.Equal("p", await ContentsOf("/docs/media/2026/plain/p.md"));

        // It stays so
        await RunJobAsync();
        Assert.Null(StateOf("docs/media/2026"));
    }

    [Fact]
    public async Task It_waits_until_nothing_in_it_is_unzipped_and_isnt_zipped_as_a_whole_meanwhile()
    {
        await ArchivedAroundArchivedAsync();
        Assert.Equal("x", await ContentsOf("/docs/media/2026/a/x.md"));
        await RunJobAsync();
        Assert.Equal(ArchiveState.Unzipped, StateOf("docs/media/2026"));
        Assert.Equal(ArchiveState.Unzipped, StateOf("docs/media/2026/a"));

        // Both are idle now: only the one inside is zipped, and the next run turns the outer one off
        App.Time.Advance(TimeSpan.FromDays(1));
        await RunJobAsync();
        Assert.Equal(ArchiveState.Unzipped, StateOf("docs/media/2026"));
        Assert.Equal(ArchiveState.Zipped, StateOf("docs/media/2026/a"));

        await RunJobAsync();
        Assert.Null(StateOf("docs/media/2026"));
        Assert.Equal(ArchiveState.Zipped, StateOf("docs/media/2026/a"));
        Assert.Equal("loose", Tree.Read("docs/media/2026/loose.md"));
    }

    [Fact]
    public async Task One_that_is_zipped_is_left_until_it_is_opened()
    {
        await ArchivedAroundArchivedAsync();
        Assert.True(await FolderZipper.ZipAsync(Tree.Physical("docs/media/2026")));
        await RunJobAsync();
        Assert.Equal(ArchiveState.Zipped, StateOf("docs/media/2026"));

        Assert.Equal("loose", await ContentsOf("/docs/media/2026/loose.md"));
        await RunJobAsync();

        Assert.Null(StateOf("docs/media/2026"));
        Assert.Equal("x", await ContentsOf("/docs/media/2026/a/x.md"));
    }

    /// <summary>Otherwise, who may configure a folder in an encrypted one could have the outer one decrypted.</summary>
    [Fact]
    public async Task A_folder_archived_on_its_own_inside_doesnt_turn_off_the_one_around_it()
    {
        Tree.File("docs/media/2026/note.md", "n");
        Tree.File("docs/media/2026/sub/s.md", "s");
        await ArchiveLowestLevelAsync();
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/media/2026/sub?config",
            WithArchive(new JsonObject { ["enabled"] = true })));
        Assert.True(await FolderZipper.ZipAsync(Path.Combine(Archives.MountedAt(Tree.Physical("docs/media/2026"))!.PhysicalPath, "sub")));

        await RunJobAsync();

        Assert.Equal(ArchiveState.Unzipped, StateOf("docs/media/2026"));
    }
}
