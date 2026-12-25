using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Auth;
using Notes.Features.Helpers;
using Notes.Features.KillSwitch;
using Notes.Features.Operations;
using Notes.Features.Operations.Switching;
using Notes.Features.ZippedFolders;

namespace Notes.Tests.Integration.Operations;

/// <summary>
/// Switching all storage operations off and on again (docs/development/storage-operations.md, Switching them off): who may, what is refused
/// meanwhile, what becomes of those that run, and what is caught up with. Each test has an app of its own.
/// </summary>
public sealed class OperationsSwitchTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public async ValueTask DisposeAsync() => await App.DisposeAsync();

    private T Service<T>() where T : notnull => App.Services.GetRequiredService<T>();

    private ArchivedFolders Archives => Service<ArchivedFolders>();
    private FolderZipper FolderZipper => Service<FolderZipper>();
    private StorageOperations Operations => Service<StorageOperations>();

    private Task<HttpResponseMessage> SwitchAsync(TestUser user, object body) => Client.PostJsonAsync(user, "/?operations=switch", body);

    private async Task SwitchAsync(bool on) => await AssertStatus(HttpStatusCode.OK, await SwitchAsync(Users.Admin, new { on }));

    private static string WithArchive(params (string Name, bool Value)[] archive)
    {
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = new JsonObject(archive.Select(setting => KeyValuePair.Create(setting.Name, (JsonNode?)setting.Value)));
        return config.ToJsonString();
    }

    private Task<HttpResponseMessage> SaveAsync(string folder, string config) => Client.PostAsync(Users.Admin, "/" + folder + "?config", config);

    /// <summary>The folder with note.md, archived, and unzipped. Its physical path.</summary>
    private async Task<string> ArchivedAsync(string folder)
    {
        Tree.File(folder + "/note.md", "inside");
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(folder, WithArchive(("enabled", true))));
        Assert.NotNull(Archives.MountedAt(Tree.Physical(folder)));
        return Tree.Physical(folder);
    }

    private static async Task Eventually(Func<bool> condition, string what)
    {
        DateTime end = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > end)
                Assert.Fail("Timed out waiting until " + what);
            await Task.Delay(20, Cancellation);
        }
    }

    private async Task AssertRefusedAsync(HttpResponseMessage response)
    {
        await AssertStatus(HttpStatusCode.Conflict, response);
        Assert.StartsWith(new OperationTexts().SwitchedOff, await BodyOf(response));
        Assert.Empty(Operations.Running);
    }

    /// <summary>A zip archive with a.md in it.</summary>
    private static byte[] Archive()
    {
        using MemoryStream bytes = new();
        using (System.IO.Compression.ZipArchive zip = new(bytes, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        using (StreamWriter writer = new(zip.CreateEntry("a.md").Open()))
            writer.Write("A");
        return bytes.ToArray();
    }

    private async Task UploadToUnzipAsync(string name)
    {
        string id = await BodyOf(await Client.PostAsync(Users.Alice, "/docs?upload=start"));
        await AssertStatus(HttpStatusCode.OK,
            await Client.PostBytesAsync(Users.Alice, $"/docs?upload={id}&name={name}&offset=0&last&unzip", Archive()));
    }

    // ---- Who may

    [Fact]
    public async Task Only_admins_switch_them()
    {
        await AssertStatus(HttpStatusCode.NotFound, await SwitchAsync(Users.Anonymous, new { on = false }));
        await AssertStatus(HttpStatusCode.Forbidden, await SwitchAsync(Users.Alice, new { on = false }));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.PostAsync(Users.Admin, "/?operations=switch", antiforgery: false));
        await AssertStatus(HttpStatusCode.BadRequest, await SwitchAsync(Users.Admin, new { }));
        await AssertStatus(HttpStatusCode.BadRequest, await SwitchAsync(Users.Admin, new { on = "no" }));
        Assert.True(Operations.AreSwitchedOn);
        Assert.False(File.Exists(App.StorageOperationsOffMarker));

        await SwitchAsync(on: false);
        Assert.False(Operations.AreSwitchedOn);
        Assert.True(File.Exists(App.StorageOperationsOffMarker));
        await AssertStatus(HttpStatusCode.Forbidden, await SwitchAsync(Users.Alice, new { on = true }));
        Assert.False(Operations.AreSwitchedOn);

        await SwitchAsync(on: true);
        Assert.True(Operations.AreSwitchedOn);
        Assert.False(File.Exists(App.StorageOperationsOffMarker));
    }

    [Fact]
    public async Task Every_page_is_told_and_the_dialogs_say_it()
    {
        await using LiveClient page = await LiveClient.ConnectAsync(App, Users.Alice, [OperationsSwitchLiveUpdates.MessageName], Cancellation);
        _ = await page.WaitForAsync(OperationsSwitchLiveUpdates.MessageName, told => told.GetProperty("on").GetBoolean(), Cancellation);

        await SwitchAsync(on: false);

        _ = await page.WaitForAsync(OperationsSwitchLiveUpdates.MessageName, told => !told.GetProperty("on").GetBoolean(), Cancellation);
        Assert.Contains("id=\"operations-switched-off\"", await BodyOf(await Client.GetAsync(Users.Alice, "/?fragment=operations")));
        Assert.DoesNotContain("checked", await BodyOf(await Client.GetAsync(Users.Admin, "/?fragment=kill-switch")));
        await SwitchAsync(on: true);
        Assert.DoesNotContain("id=\"operations-switched-off\"", await BodyOf(await Client.GetAsync(Users.Alice, "/?fragment=operations")));
        Assert.Contains("checked", await BodyOf(await Client.GetAsync(Users.Admin, "/?fragment=kill-switch")));
    }

    // ---- What is asked for meanwhile

    [Fact]
    public async Task Meanwhile_none_is_started_for_anyone_and_nothing_is_changed()
    {
        string archived = await ArchivedAsync("docs/arch");
        Tree.File("docs/box/mine.md", "mine");
        string configBefore = Tree.ReadConfig("docs/arch")!;
        await SwitchAsync(on: false);

        foreach (TestUser user in new[] { Users.Alice, Users.Admin })
        {
            await AssertRefusedAsync(await Client.PostAsync(user, "/docs/box?rename=other"));
            await AssertRefusedAsync(await Client.DeleteAsync(user, "/docs/box"));
            foreach (string kind in new[] { "copy", "move", "delete" })
            {
                await AssertRefusedAsync(await TransferAsync(user, kind, "team", "docs/box"));
                SelectionSnapshotDto selection = await GetSelectionAsync(user);
                Assert.False(selection.Busy);
                Assert.Equal(["docs/box"], selection.Paths);
            }
            await AssertRefusedAsync(await Client.PostJsonAsync(user, "/docs?archive=directory", new { format = "zip", compression = "store" }));
            await AssertRefusedAsync(await Client.PostAsync(user, "/docs/arch?zip=entry"));
            await AssertRefusedAsync(await Client.PostAsync(user, "/?zip"));
        }
        await AssertRefusedAsync(await SaveAsync("docs/arch", WithArchive(("enabled", false))));
        await AssertRefusedAsync(await SaveAsync("docs/box", WithArchive(("enabled", true))));

        Assert.Equal("mine", Tree.Read("docs/box/mine.md"));
        Assert.False(Tree.Exists("team/box"));
        Assert.Equal(configBefore, Tree.ReadConfig("docs/arch"));
        Assert.NotNull(Archives.MountedAt(archived));
        Assert.Null(Archives.ArchiveStateOf(Tree.Physical("docs/box")));
    }

    [Fact]
    public async Task Meanwhile_everything_else_goes_on()
    {
        _ = await ArchivedAsync("docs/arch");
        Tree.File("docs/box/mine.md", "mine");
        await SwitchAsync(on: false);

        // One that is unzipped is used as always, and a configuration that archives nothing else is saved
        Assert.Equal("inside", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/arch/note.md?download")));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs/box"));
        await AssertStatus(HttpStatusCode.OK, await SaveAsync("docs/box", Cfg.Folder()));
        string id = await BodyOf(await Client.PostAsync(Users.Alice, "/docs?upload=start"));
        await AssertStatus(HttpStatusCode.OK, await Client.PostBytesAsync(Users.Alice, $"/docs?upload={id}&name=new.md&offset=0&last", "new"u8.ToArray()));
        Assert.Equal("new", Tree.Read("docs/new.md"));
    }

    [Fact]
    public async Task A_zipped_directory_cant_be_opened_until_they_are_on_again()
    {
        string archived = await ArchivedAsync("docs/arch");
        Assert.True(await FolderZipper.ZipAsync(archived));
        await SwitchAsync(on: false);

        HttpResponseMessage page = await Client.GetAsync(Users.Alice, "/docs/arch");
        await AssertStatus(HttpStatusCode.Conflict, page);
        Assert.Contains("id=\"zipped-while-switched-off\"", await BodyOf(page));
        await AssertRefusedAsync(await Client.GetAsync(Users.Alice, "/docs/arch/note.md?download"));
        await AssertRefusedAsync(await Client.GetAsync(Users.Alice, "/docs/arch?unzip"));
        // Who isn't logged in is told to, as always
        await AssertStatus(HttpStatusCode.Unauthorized, await Client.GetAsync(Users.Anonymous, "/docs/arch/note.md?download"));
        Assert.True(Archives.IsZipped(archived));

        await SwitchAsync(on: true);
        Assert.Equal("inside", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/arch/note.md?download")));
    }

    // ---- What runs

    [Fact]
    public async Task What_waits_is_cancelled_and_changed_nothing()
    {
        Tree.File("docs/box/mine.md", "mine");
        using IDisposable held = await Task.Run(() => Service<EntryLocks>().EnterAsync(App.NotesDir), Cancellation);
        Task<HttpResponseMessage> move = Task.Run(() => TransferAsync(Users.Alice, "move", "team", "docs/box"), Cancellation);
        await Eventually(() => Operations.Running.Any(operation => operation.Work.Status.IsWaiting), "it waits");

        await SwitchAsync(on: false);

        await AssertStatus(HttpStatusCode.Conflict, await move.WaitAsync(Timeout, Cancellation));
        Assert.Empty(Operations.Running);
        Assert.True(Tree.Exists("docs/box/mine.md"));
    }

    [Fact]
    public async Task A_zipping_stops_and_the_idle_job_does_it_once_they_are_on_again()
    {
        string archived = await ArchivedAsync("docs/arch");
        using ManualResetEventSlim reached = new();
        using ManualResetEventSlim release = new();
        FolderArchiver archiver = Service<FolderArchiver>();
        archiver.StepReached = step =>
        {
            if (step != ArchiveStep.ArchiveWritten)
                return;
            reached.Set();
            _ = release.Wait(Timeout);
        };
        List<OperationAnnouncement> told = [];
        Operations.Announced += told.Add;
        Task<bool> zipping = Task.Run(() => FolderZipper.ZipAsync(archived), Cancellation);
        Assert.True(reached.Wait(Timeout, Cancellation));

        await SwitchAsync(on: false);
        release.Set();

        Assert.False(await zipping.WaitAsync(Timeout, Cancellation));
        archiver.StepReached = null;
        Assert.NotNull(Archives.MountedAt(archived));
        OperationEnd end = Assert.Single(told, announcement => announcement.HasEnded).Operations[0].End!;
        Assert.Equal((OperationOutcome.Stopped, OperationReason.SwitchedOff), (end.Outcome, end.Reason));
        Assert.Equal("inside", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/arch/note.md?download")));

        App.Time.Advance(TimeSpan.FromDays(1));
        told.Clear();
        Assert.Equal(0, await FolderZipper.ZipIdleAsync());
        Assert.Empty(told);

        await SwitchAsync(on: true);
        Assert.Equal(1, await FolderZipper.ZipIdleAsync());
        Assert.True(Archives.IsZipped(archived));
    }

    [Fact]
    public async Task What_can_no_longer_be_undone_finishes_with_its_parts_and_nothing_else_begins()
    {
        using WorkProgress finishing = new(WorkSteps.Copying);
        using RunningOperation operation = Operations.Begin(OperationKind.Copying, Tree.Physical("docs"), finishing);
        finishing.Finish();

        await SwitchAsync(on: false);

        Assert.False(finishing.IsCancelled);
        using WorkProgress part = new(WorkSteps.Zipping);
        using RunningOperation partOperation = Operations.Begin(OperationKind.Zipping, Tree.Physical("docs"), part,
            context: OperationContext.For(operation.Operation));
        Assert.False(part.IsCancelled);

        // Whatever begins without having asked does nothing, and nobody is told of it
        List<OperationAnnouncement> told = [];
        Operations.Announced += told.Add;
        using WorkProgress other = new(WorkSteps.Copying);
        using (Operations.Begin(OperationKind.Copying, Tree.Physical("docs"), other))
            _ = Assert.ThrowsAny<OperationCanceledException>(other.ThrowIfCancelled);
        Assert.Empty(told);
    }

    [Fact]
    public async Task The_kill_switch_stops_them_too()
    {
        using WorkProgress work = new(WorkSteps.Copying);
        using RunningOperation operation = Operations.Begin(OperationKind.Copying, Tree.Physical("docs"), work);

        await Service<KillSwitchService>().EngageAsync("a test");

        Assert.True(work.IsStoppedBySwitch);
        Assert.False(Operations.AreSwitchedOn);
        // (Theirs is a switch of its own, which stays as it was)
        Assert.False(File.Exists(App.StorageOperationsOffMarker));
    }

    // ---- What is caught up with

    [Fact]
    public async Task An_uploaded_archive_stays_a_file_and_is_unzipped_once_they_are_on_again()
    {
        await SwitchAsync(on: false);

        await UploadToUnzipAsync("photos.zip");
        // (The listing, which starts those that a restart left, doesn't either)
        Assert.DoesNotContain("data-unzipping-name", await BodyOf(await Client.GetAsync(Users.Alice, "/docs")));

        Assert.Empty(Operations.Running);
        Assert.True(Tree.Exists("docs/photos.zip"));
        Assert.False(Tree.Exists("docs/photos"));

        await SwitchAsync(on: true);
        await Eventually(() => Tree.Exists("docs/photos/a.md") && !Tree.Exists("docs/photos.zip"), "it was unzipped");
    }

    [Fact]
    public async Task Unzipping_an_upload_stops_and_starts_over_once_they_are_on_again()
    {
        await SwitchAsync(on: false);
        await UploadToUnzipAsync("photos.zip");
        // Unzipped, it waits for another operation to be put in place
        IDisposable held = await Task.Run(() => Service<EntryLocks>().EnterAsync(Tree.Physical("docs")), Cancellation);
        await SwitchAsync(on: true);
        await Eventually(() => Operations.Running.Any(operation => operation is { Kind: OperationKind.UnzippingUpload, Work.Status.IsWaiting: true }),
            "it waits");

        await SwitchAsync(on: false);

        await Eventually(() => Operations.Running.Count == 0, "it stopped");
        held.Dispose();
        // Not cancelled for good: its entry still says what is to be done
        Assert.True(Tree.Exists("docs/photos.zip"));
        Assert.False(Tree.Exists("docs/photos"));
        Assert.Contains("unzipPending", Tree.ReadConfig("docs"));

        await SwitchAsync(on: true);
        await Eventually(() => Tree.Exists("docs/photos/a.md") && !Tree.Exists("docs/photos.zip"), "it was unzipped");
    }

    [Fact]
    public async Task Directories_are_archived_as_the_configurations_say_once_they_are_on_again()
    {
        Tree.File("docs/media/a/x.md", "x");
        await AssertStatus(HttpStatusCode.OK, await SaveAsync("docs/media", WithArchive(("enabled", true), ("onLowestLevel", true))));
        Assert.Equal(ArchiveState.Unzipped, Archives.ArchiveStateOf(Tree.Physical("docs/media/a")));
        Directory.CreateDirectory(Tree.Physical("docs/media/b"));
        await SwitchAsync(on: false);

        // It holds a file from now on
        string id = await BodyOf(await Client.PostAsync(Users.Alice, "/docs/media/b?upload=start"));
        await AssertStatus(HttpStatusCode.OK, await Client.PostBytesAsync(Users.Alice, $"/docs/media/b?upload={id}&name=y.md&offset=0&last", "y"u8.ToArray()));
        Assert.Null(Archives.ArchiveStateOf(Tree.Physical("docs/media/b")));
        await Service<ArchivingReconciler>().ReconcileLowestLevelsAsync();
        Assert.Null(Archives.ArchiveStateOf(Tree.Physical("docs/media/b")));

        await SwitchAsync(on: true);
        await Eventually(() => Archives.ArchiveStateOf(Tree.Physical("docs/media/b")) == ArchiveState.Unzipped, "it was archived");
        Assert.Equal("y", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/media/b/y.md?download")));
    }
}

/// <summary>An app that starts with the marker of storage operations that were switched off before.</summary>
public sealed class OperationsSwitchRestartTests
{
    [Fact]
    public async Task After_a_restart_they_are_still_off_and_nothing_was_done_at_the_start()
    {
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        await using NotesAppFactory restarted = new();
        BaseTree.Create(restarted.Tree);
        // Turned on in its file, not converted yet
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = new JsonObject { ["enabled"] = true };
        restarted.Tree.File("docs/arch/note.md", "inside");
        restarted.Tree.Config("docs/arch", config.ToJsonString());
        await File.WriteAllTextAsync(restarted.StorageOperationsOffMarker, "Switched off by a test", cancellation);
        NotesClient client = new(restarted);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Users.Alice, "/docs")).StatusCode);
        ArchivedFolders archives = restarted.Services.GetRequiredService<ArchivedFolders>();
        Assert.False(restarted.Services.GetRequiredService<StorageOperations>().AreSwitchedOn);
        Assert.Null(archives.MountedAt(restarted.Tree.Physical("docs/arch")));
        Assert.True(File.Exists(restarted.Tree.Physical("docs/arch/note.md")));

        Assert.Equal(HttpStatusCode.OK, (await client.PostJsonAsync(Users.Admin, "/?operations=switch", new { on = true })).StatusCode);

        DateTime end = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (archives.MountedAt(restarted.Tree.Physical("docs/arch")) is null && DateTime.UtcNow < end)
            await Task.Delay(20, cancellation);
        Assert.NotNull(archives.MountedAt(restarted.Tree.Physical("docs/arch")));
    }
}
