using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Operations;
using Notes.Features.ZippedFolders;

namespace Notes.Tests.Integration.Operations;

/// <summary>
/// What the toasts of storage operations say (the live message <c>operationEvent</c>), and what has none (docs/development/storage-operations.md,
/// Toasts): nothing is told that doesn't happen, several in one go are told once, and what is done for something else isn't told on its own. Each
/// test has an app of its own.
/// </summary>
public sealed class OperationToastsTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    private readonly List<LiveClient> _pages = [];

    public async ValueTask DisposeAsync()
    {
        foreach (LiveClient page in _pages)
            await page.DisposeAsync();
        await App.DisposeAsync();
    }

    private ArchivedFolders Archives => App.Services.GetRequiredService<ArchivedFolders>();
    private FolderZipper FolderZipper => App.Services.GetRequiredService<FolderZipper>();
    private FolderArchiver Archiver => App.Services.GetRequiredService<FolderArchiver>();
    private StorageOperations Operations => App.Services.GetRequiredService<StorageOperations>();

    /// <summary>The folder (virtual path) archived by an admin, with a file in it (and so unzipped).</summary>
    private async Task ArchivedAsync(string folder, JsonObject? perms = null, string? password = null)
    {
        Tree.File(folder + "/note.md", "inside");
        Tree.Perms(folder, Cfg.PermsText(perms ?? Cfg.Perms()));
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = new JsonObject { ["enabled"] = true, ["encrypted"] = password is not null };
        if (password is not null)
            config["password"] = password;
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/" + folder + "?config", config.ToJsonString()));
        Assert.NotNull(Archives.MountedAt(Tree.Physical(folder)));
    }

    private async Task<LiveClient> PageAsync(TestUser user, string entryPath)
    {
        LiveClient page = await LiveClient.ConnectAsync(App, user, [OperationNotifications.MessageName, OperationsLiveUpdates.MessageName],
            Cancellation, entryPath: entryPath);
        _pages.Add(page);
        return page;
    }

    private static string[] ToastsOf(LiveClient page)
        => [.. page.AllOf(OperationNotifications.MessageName).Select(toast => toast.GetProperty("text").GetString()!)];

    /// <summary>The toasts of the page, once it has as many as that (and no more came a moment later).</summary>
    private static async Task<string[]> ToastsOf(LiveClient page, int count)
    {
        DateTime end = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (ToastsOf(page).Length < count && DateTime.UtcNow < end)
            await Task.Delay(20, Cancellation);
        await Task.Delay(200, Cancellation);
        string[] toasts = ToastsOf(page);
        Assert.True(toasts.Length == count, $"Expected {count} toasts, not:\n{string.Join("\n", toasts)}");
        return toasts;
    }

    private void AdvancePastIdle()
        => App.Time.Advance(TimeSpan.FromMinutes(App.Services.GetRequiredService<Config>().Archives.ZipAfterMinutes) + TimeSpan.FromSeconds(1));

    private (ManualResetEventSlim Reached, ManualResetEventSlim Release) HoldZippingOnceWritten()
    {
        ManualResetEventSlim reached = new();
        ManualResetEventSlim release = new();
        Archiver.StepReached = step =>
        {
            if (step != ArchiveStep.ArchiveWritten)
                return;
            reached.Set();
            _ = release.Wait(TimeSpan.FromSeconds(30));
        };
        return (reached, release);
    }

    [Fact]
    public async Task An_encrypted_folder_without_its_password_is_left_by_the_idle_job_without_a_word()
    {
        await ArchivedAsync("docs/vault", password: "the password");
        App.Services.GetRequiredService<ArchivePasswords>().Forget(Tree.Physical("docs/vault"));
        LiveClient page = await PageAsync(Users.Admin, "");
        int changes = 0;
        Operations.Changed += () => changes++;

        AdvancePastIdle();
        Assert.Equal(0, await FolderZipper.ZipIdleAsync());
        Assert.Equal(0, await FolderZipper.ZipIdleAsync());

        _ = await ToastsOf(page, 0);
        // (Nor was it in the list for a moment)
        Assert.Equal(0, changes);
    }

    [Fact]
    public async Task Idle_folders_zipped_in_one_go_are_told_once_of_those_the_user_may_see()
    {
        await ArchivedAsync("docs/one");
        await ArchivedAsync("docs/two");
        await ArchivedAsync("docs/three", Cfg.Perms(inherit: false, rwAllow: ["u:carol"], cdAllow: ["u:carol"]));
        LiveClient admin = await PageAsync(Users.Admin, "docs");
        LiveClient alice = await PageAsync(Users.Alice, "docs");
        LiveClient inOne = await PageAsync(Users.Alice, "docs/one");

        AdvancePastIdle();
        Assert.Equal(3, await FolderZipper.ZipIdleAsync());

        string[] toasts = await ToastsOf(admin, 2);
        Assert.Equal("Zipping 3 directories: started by the app", toasts[0]);
        Assert.Matches(@"^Zipping 3 directories: done, .+ to .+$", toasts[1]);
        Assert.Equal("Zipping 2 directories: started by the app", (await ToastsOf(alice, 2))[0]);
        // A single one is named
        toasts = await ToastsOf(inOne, 2);
        Assert.Equal("Zipping /docs/one: started by the app", toasts[0]);
        Assert.Matches(@"^Zipping /docs/one: done, .+ to .+$", toasts[1]);
    }

    [Fact]
    public async Task The_same_failure_of_the_idle_job_is_told_once_and_again_once_it_works()
    {
        await ArchivedAsync("docs/arch");
        LiveClient admin = await PageAsync(Users.Admin, "docs");
        LiveClient alice = await PageAsync(Users.Alice, "docs/arch");
        Archiver.StepReached = step =>
        {
            if (step == ArchiveStep.ArchiveWritten)
                throw new IOException("The test breaks it here.");
        };

        for (int run = 0; run < 3; run++)
        {
            AdvancePastIdle();
            Assert.Equal(0, await FolderZipper.ZipIdleAsync());
        }

        Assert.Equal(["Zipping /docs/arch: started by the app", "Zipping /docs/arch: failed. The log says why."], await ToastsOf(admin, 2));
        JsonElement failed = admin.AllOf(OperationNotifications.MessageName)[1];
        Assert.Equal("failed", failed.GetProperty("outcome").GetString());
        Assert.Equal("/docs/arch", failed.GetProperty("address").GetString());
        // How the site is run is for admins
        Assert.Equal("Zipping /docs/arch: failed", (await ToastsOf(alice, 2))[1]);

        Archiver.StepReached = null;
        AdvancePastIdle();
        Assert.Equal(1, await FolderZipper.ZipIdleAsync());
        Assert.StartsWith("Zipping /docs/arch: done, ", (await ToastsOf(admin, 3))[2]);
    }

    [Fact]
    public async Task What_is_zipped_for_a_move_is_listed_under_it_and_not_told_on_its_own()
    {
        // (Into another archived one, which is a location of its own while it is unzipped: within one, nothing is zipped)
        await ArchivedAsync("outer");
        await ArchivedAsync("docs/arch");
        LiveClient page = await PageAsync(Users.Admin, "");
        (ManualResetEventSlim reached, ManualResetEventSlim release) = HoldZippingOnceWritten();

        Task<HttpResponseMessage> move = TransferAsync(Users.Admin, "move", "outer", "docs/arch");
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30), Cancellation));
        JsonElement list = await page.WaitForAsync(OperationsLiveUpdates.MessageName, sent => sent.GetArrayLength() == 2, Cancellation);
        JsonElement moving = list.EnumerateArray().Single(operation => operation.GetProperty("partOf").ValueKind == JsonValueKind.Null);
        JsonElement zipping = list.EnumerateArray().Single(operation => operation.GetProperty("partOf").ValueKind != JsonValueKind.Null);
        Assert.Equal(moving.GetProperty("id").GetString(), zipping.GetProperty("partOf").GetString());
        Assert.Equal("admin", zipping.GetProperty("user").GetString());
        Assert.False(zipping.GetProperty("canCancel").GetBoolean());
        release.Set();

        await AssertStatus(HttpStatusCode.OK, await move);
        Assert.Equal(["Moving into /outer: started by you", "Moving into /outer: done, 1 entry"], await ToastsOf(page, 2));
    }

    [Fact]
    public async Task Cancelling_a_move_stops_the_zipping_that_is_part_of_it_and_changes_nothing()
    {
        // (Into another archived one, which is a location of its own while it is unzipped: within one, nothing is zipped)
        await ArchivedAsync("outer");
        await ArchivedAsync("docs/arch");
        LiveClient admin = await PageAsync(Users.Admin, "");
        LiveClient alice = await PageAsync(Users.Alice, "docs");
        (ManualResetEventSlim reached, ManualResetEventSlim release) = HoldZippingOnceWritten();

        Task<HttpResponseMessage> move = TransferAsync(Users.Alice, "move", "outer", "docs/arch");
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30), Cancellation));
        // (Asked for with the part: what it is for is what is cancelled)
        StorageOperation part = Assert.Single(Operations.Running, operation => operation.PartOf is not null);
        await AssertStatus(HttpStatusCode.OK, await Client.PostJsonAsync(Users.Admin, "/?operations=cancel", new { id = part.Id }));
        release.Set();

        await AssertStatus(HttpStatusCode.Conflict, await move);
        Assert.NotNull(Archives.MountedAt(Tree.Physical("docs/arch")));
        Assert.False(Directory.Exists(Path.Combine(Archives.MountedAt(Tree.Physical("outer"))!.PhysicalPath, "arch")));
        Assert.Equal("Moving into /outer: cancelled by you", (await ToastsOf(admin, 2))[1]);
        Assert.Equal("Moving into /outer: cancelled by admin", (await ToastsOf(alice, 2))[1]);
    }

    [Fact]
    public async Task A_move_that_is_refused_has_no_toast()
    {
        Tree.File("team/a.md", "there already");
        LiveClient page = await PageAsync(Users.Alice, "");

        await AssertStatus(HttpStatusCode.Conflict, await TransferAsync(Users.Alice, "move", "team", "docs/a.md"));

        _ = await ToastsOf(page, 0);
    }

    [Fact]
    public async Task A_rename_is_done_at_once_and_not_told_also_of_an_unzipped_archived_folder()
    {
        Tree.File("docs/plain/note.md", "inside");
        await ArchivedAsync("docs/arch");
        LiveClient page = await PageAsync(Users.Alice, "docs");

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/plain?rename=plainer", ""));
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/arch?rename=renamed", ""));

        _ = await ToastsOf(page, 0);
        Assert.Empty(Operations.Running);
    }

    [Fact]
    public async Task The_archive_button_tells_of_all_it_zips_once()
    {
        await ArchivedAsync("docs/one");
        await ArchivedAsync("docs/two");
        LiveClient page = await PageAsync(Users.Alice, "");

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs?zip", ""));

        string[] toasts = await ToastsOf(page, 2);
        Assert.Equal("Zipping 2 directories: started by you", toasts[0]);
        Assert.StartsWith("Zipping 2 directories: done, ", toasts[1]);
    }

    [Fact]
    public async Task A_zipping_that_is_stopped_as_the_folder_is_opened_says_so()
    {
        await ArchivedAsync("docs/arch");
        LiveClient page = await PageAsync(Users.Alice, "docs");
        (ManualResetEventSlim reached, ManualResetEventSlim release) = HoldZippingOnceWritten();

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/arch?zip=entry", ""));
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30), Cancellation));
        Task<HttpResponseMessage> opened = Client.GetAsync(Users.Alice, "/docs/arch/note.md?download");
        // (Let go of once the request told it to stop)
        await Task.Delay(500, Cancellation);
        release.Set();

        await AssertStatus(HttpStatusCode.OK, await opened);
        Assert.Equal("Zipping /docs/arch: stopped, as it was opened", (await ToastsOf(page, 2))[1]);
    }
}
