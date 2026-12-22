using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Helpers;
using Notes.Features.Operations;
using Notes.Features.ZippedFolders;
using Notes.Tests.Integration.Live;

namespace Notes.Tests.Integration.Operations;

/// <summary>
/// The list of the storage operations that run (the live message <c>operations</c>, for the toolbar button) and cancelling one
/// (<c>POST /?operations=cancel</c>): who sees which, who may cancel which. A zipping is held once its archive is written, so that it runs while the test asks. Each test has an
/// app of its own.
/// </summary>
public sealed class StorageOperationsTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    private readonly Dictionary<TestUser, LiveClient> _pages = [];

    public async ValueTask DisposeAsync()
    {
        foreach (LiveClient page in _pages.Values)
            await page.DisposeAsync();
        await App.DisposeAsync();
    }

    private ArchivedFolders Archives => App.Services.GetRequiredService<ArchivedFolders>();
    private FolderZipper FolderZipper => App.Services.GetRequiredService<FolderZipper>();

    /// <summary>The folder (virtual path) archived by an admin, with a file in it, readable as the permissions say.</summary>
    private async Task ArchivedAsync(string folder, JsonObject perms)
    {
        Tree.File(folder + "/note.md", "inside");
        Tree.Perms(folder, Cfg.PermsText(perms));
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = new JsonObject { ["enabled"] = true };
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/" + folder + "?config", config.ToJsonString()));
    }

    private (ManualResetEventSlim Reached, ManualResetEventSlim Release) HoldZippingOnceWritten()
    {
        ManualResetEventSlim reached = new();
        ManualResetEventSlim release = new();
        App.Services.GetRequiredService<FolderArchiver>().StepReached = step =>
        {
            if (step != ArchiveStep.ArchiveWritten)
                return;
            reached.Set();
            _ = release.Wait(TimeSpan.FromSeconds(30));
        };
        return (reached, release);
    }

    /// <summary>
    /// The list a page of the user is told last, once it is one the condition holds for (any, without one: a page that just connected is told the
    /// list as it is now). With <paramref name="moveClock"/>, the app's clock moves on while it waits, for the list to tell how far they got.
    /// </summary>
    private async Task<JsonArray> OperationsOf(TestUser user, Func<JsonArray, bool>? until = null, bool moveClock = false)
    {
        if (!_pages.TryGetValue(user, out LiveClient? page))
            _pages[user] = page = await LiveClient.ConnectAsync(App, user, [OperationsLiveUpdates.MessageName], Cancellation);
        JsonElement list = await page.WaitForAsync(OperationsLiveUpdates.MessageName, sent => until?.Invoke(ListOf(sent)) ?? true, Cancellation,
            moveClock ? () => App.Time.Advance(Notes.Features.Live.LiveUpdates.ProgressEvery) : null);
        return ListOf(list);
    }

    private static JsonArray ListOf(JsonElement sent) => JsonNode.Parse(sent.GetRawText())!.AsArray();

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

    private Task<HttpResponseMessage> CancelAsync(TestUser user, string id)
        => Client.PostJsonAsync(user, "/?operations=cancel", new { id });

    [Fact]
    public async Task A_zipping_someone_started_is_listed_for_who_may_read_it_and_they_may_cancel_it()
    {
        await ArchivedAsync("docs/arch", Cfg.Perms());
        (ManualResetEventSlim reached, ManualResetEventSlim release) = HoldZippingOnceWritten();
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/arch?zip=entry", ""));
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30), Cancellation));

        // (Told again as it goes on: by now it is writing)
        JsonNode operation = Assert.Single(await OperationsOf(Users.Alice,
            list => list.Count == 1 && (string?)list[0]!["status"]?["phase"] == "writing", moveClock: true))!;
        Assert.Equal("Zipping an archived directory", (string)operation["title"]!);
        Assert.Equal("/docs/arch", (string)operation["directory"]!);
        Assert.Equal("alice", (string)operation["user"]!);
        Assert.True((bool)operation["canCancel"]!);
        // Someone else who may read it is shown it, but may not cancel it (who isn't logged in has no live connection, see LiveConnectionTests)
        Assert.False((bool)Assert.Single(await OperationsOf(Users.Carol))!["canCancel"]!);

        await AssertStatus(HttpStatusCode.OK, await CancelAsync(Users.Alice, (string)operation["id"]!));
        release.Set();

        // Stopped: it stays unzipped, as before
        await Eventually(() => Archives.ZipStatusOf(Tree.Physical("docs/arch")) is null, "the zipping ended");
        Assert.NotNull(Archives.MountedAt(Tree.Physical("docs/arch")));
        Assert.Empty(await OperationsOf(Users.Alice, list => list.Count == 0));
    }

    [Fact]
    public async Task What_the_app_zips_in_a_folder_alice_may_not_read_is_not_hers_to_see_and_only_admins_cancel_it()
    {
        await ArchivedAsync("vault", Cfg.Perms(inherit: false, rwAllow: ["u:carol"], cdAllow: ["u:carol"]));
        (ManualResetEventSlim reached, ManualResetEventSlim release) = HoldZippingOnceWritten();
        // (As the job that zips idle ones does: no request, so the app's)
        Task<bool> zipping = Task.Run(() => FolderZipper.ZipAsync(Tree.Physical("vault")), Cancellation);
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30), Cancellation));

        Assert.Empty(await OperationsOf(Users.Alice));
        JsonNode operation = Assert.Single(await OperationsOf(Users.Carol))!;
        Assert.Equal("the app", (string)operation["user"]!);
        Assert.False((bool)operation["canCancel"]!);
        string id = (string)operation["id"]!;
        await AssertStatus(HttpStatusCode.Forbidden, await CancelAsync(Users.Carol, id));
        await AssertStatus(HttpStatusCode.NotFound, await CancelAsync(Users.Alice, id));
        await AssertStatus(HttpStatusCode.OK, await CancelAsync(Users.Admin, id));
        release.Set();

        Assert.False(await zipping);
        Assert.NotNull(Archives.MountedAt(Tree.Physical("vault")));
    }

    [Fact]
    public async Task What_a_crash_left_is_deleted_in_view_of_admins_only_wherever_it_is()
    {
        using WorkProgress work = new(WorkSteps.DeletingLeftovers);
        // (As the start does it: where the entries are, which Alice may read, but it says something about how the site is run)
        using IDisposable operation = App.Services.GetRequiredService<StorageOperations>().Begin(OperationKind.DeletingLeftovers,
            Tree.Physical("docs"), work, adminsOnly: true);

        Assert.Empty(await OperationsOf(Users.Alice));
        JsonNode listed = Assert.Single(await OperationsOf(Users.Admin))!;
        Assert.Equal("the app", (string)listed["user"]!);
        string id = (string)listed["id"]!;
        await AssertStatus(HttpStatusCode.NotFound, await CancelAsync(Users.Alice, id));
        Assert.False(work.IsCancelled);
        await AssertStatus(HttpStatusCode.OK, await CancelAsync(Users.Admin, id));
        Assert.True(work.IsCancelled);
    }

    [Fact]
    public async Task The_pages_at_inside_or_above_where_one_begins_and_ends_are_told_and_no_others()
    {
        await ArchivedAsync("docs/arch", Cfg.Perms());
        string[] events = [OperationNotifications.MessageName];
        await using LiveClient inside = await LiveClient.ConnectAsync(App, Users.Alice, events, Cancellation, entryPath: "docs/arch/note.md");
        await using LiveClient above = await LiveClient.ConnectAsync(App, Users.Carol, events, Cancellation, entryPath: "docs");
        await using LiveClient elsewhere = await LiveClient.ConnectAsync(App, Users.Alice, events, Cancellation, entryPath: "team");
        await using LiveClient appPage = await LiveClient.ConnectAsync(App, Users.Alice, events, Cancellation);
        (ManualResetEventSlim reached, ManualResetEventSlim release) = HoldZippingOnceWritten();

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/arch?zip=entry", ""));
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30), Cancellation));

        // Began: who started it is told as "you"
        JsonElement began = await inside.WaitForAsync(OperationNotifications.MessageName, _ => true, Cancellation);
        Assert.Equal(JsonValueKind.Null, began.GetProperty("outcome").ValueKind);
        Assert.Equal("Zipping /docs/arch: started by you", began.GetProperty("text").GetString());
        Assert.Equal("Zipping /docs/arch: started by alice",
            (await above.WaitForAsync(OperationNotifications.MessageName, _ => true, Cancellation)).GetProperty("text").GetString());
        release.Set();

        JsonElement ended = await inside.WaitForAsync(OperationNotifications.MessageName,
            sent => sent.GetProperty("outcome").ValueKind == JsonValueKind.String, Cancellation);
        Assert.Equal("done", ended.GetProperty("outcome").GetString());
        Assert.Matches("^Zipping /docs/arch: done, .+ to .+$", ended.GetProperty("text").GetString());
        _ = await above.WaitForAsync(OperationNotifications.MessageName, sent => sent.GetProperty("outcome").GetString() == "done", Cancellation);
        Assert.False(elsewhere.WasTold(OperationNotifications.MessageName));
        Assert.False(appPage.WasTold(OperationNotifications.MessageName));
    }

    [Fact]
    public async Task Cancelling_one_that_isnt_running_says_so()
        => await AssertStatus(HttpStatusCode.NotFound, await CancelAsync(Users.Alice, Guid.NewGuid().ToString()));
}
