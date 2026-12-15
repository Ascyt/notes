using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Auth;
using Notes.Features.Components.Transfer;
using Notes.Features.Helpers;
using Notes.Features.Operations;
using Notes.Features.ZippedFolders;

namespace Notes.Tests.Integration;

/// <summary>
/// Cancelling a storage operation while it waits (for a lock, for a directory in use, for an archived directory that is unzipped for it), and
/// once it is too late. The page names the operation of its request (<see cref="StorageOperations.IdHeader"/>), and cancels it by that. Each test
/// has an app of its own.
/// </summary>
public sealed class OperationCancelTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public async ValueTask DisposeAsync() => await App.DisposeAsync();

    private ArchivedFolders Archives => App.Services.GetRequiredService<ArchivedFolders>();
    private FolderUnzipper FolderUnzipper => App.Services.GetRequiredService<FolderUnzipper>();
    private FolderUses FolderUses => App.Services.GetRequiredService<FolderUses>();
    private FolderZipper FolderZipper => App.Services.GetRequiredService<FolderZipper>();
    private StorageOperations Operations => App.Services.GetRequiredService<StorageOperations>();

    private async Task ArchivedAsync(string folder)
    {
        Tree.File(folder + "/note.md", "inside");
        JsonObject config = JsonNode.Parse(Cfg.Folder(Cfg.Perms()))!.AsObject();
        config["archive"] = new JsonObject { ["enabled"] = true };
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/" + folder + "?config", config.ToJsonString()));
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

    private Task<HttpResponseMessage> CancelAsync(TestUser user, Guid id)
        => Client.PostJsonAsync(user, "/?operations=cancel", new { id });

    private Task<HttpResponseMessage> SendAsOperationAsync(string url, object? body, Guid id)
        => Client.SendAsync(Users.Alice, HttpMethod.Post, url, body is null ? null : JsonContent.Create(body),
            headers: new Dictionary<string, string> { [StorageOperations.IdHeader] = id.ToString() });

    /// <summary>Selects the path and transfers it, as the operation of that id; not awaited until it is done.</summary>
    private async Task<Task<HttpResponseMessage>> StartTransferAsync(string kind, string target, string path, Guid id)
    {
        SelectionSnapshotDto selection = await SelectAsync(Users.Alice, path);
        return Task.Run(() => SendAsOperationAsync("/" + target + "?transfer=" + kind, new { version = selection.Version }, id), Cancellation);
    }

    private async Task AssertCancelledAsync(Task<HttpResponseMessage> request)
    {
        HttpResponseMessage response = await request.WaitAsync(Timeout, Cancellation);
        await AssertStatus(HttpStatusCode.Conflict, response);
        Assert.Equal(new TransferTexts().Cancelled, await BodyOf(response));
        Assert.Empty(Operations.Running);
    }

    [Theory]
    [InlineData("copy")]
    [InlineData("move")]
    [InlineData("delete")]
    public async Task A_transfer_that_waits_for_another_operation_is_cancelled_at_once(string kind)
    {
        Tree.File("docs/mine.md", "mine");
        Guid id = Guid.NewGuid();
        // (In a flow of its own, as another operation holds it)
        using IDisposable held = await Task.Run(() => App.Services.GetRequiredService<EntryLocks>().EnterAsync(App.NotesDir), Cancellation);
        Task<HttpResponseMessage> transfer = await StartTransferAsync(kind, "team", "docs/mine.md", id);
        await Eventually(() => Operations.Find(id)?.Work.Status.IsWaiting == true, "it waits");

        await AssertStatus(HttpStatusCode.OK, await CancelAsync(Users.Alice, id));

        // While the other one still holds it
        await AssertCancelledAsync(transfer);
        Assert.True(Tree.Exists("docs/mine.md"));
        Assert.False(Tree.Exists("team/mine.md"));
        // The selection is as it was, and can be used again
        SelectionSnapshotDto selection = await GetSelectionAsync(Users.Alice);
        Assert.False(selection.Busy);
        Assert.Equal(["docs/mine.md"], selection.Paths);
    }

    [Fact]
    public async Task A_rename_that_waits_for_another_operation_is_cancelled_at_once()
    {
        Tree.File("docs/mine.md", "mine");
        Guid id = Guid.NewGuid();
        using IDisposable held = await Task.Run(() => App.Services.GetRequiredService<EntryLocks>().EnterAsync(App.NotesDir), Cancellation);
        Task<HttpResponseMessage> rename = Task.Run(() => SendAsOperationAsync("/docs/mine.md?rename=yours.md", null, id), Cancellation);
        await Eventually(() => Operations.Find(id)?.Work.Status.IsWaiting == true, "it waits");

        await AssertStatus(HttpStatusCode.OK, await CancelAsync(Users.Alice, id));

        await AssertCancelledAsync(rename);
        Assert.True(Tree.Exists("docs/mine.md"));
        Assert.False(Tree.Exists("docs/yours.md"));
    }

    [Fact]
    public async Task A_move_is_cancelled_while_a_directory_in_it_that_is_in_use_waits_to_be_zipped()
    {
        await ArchivedAsync("docs/box/arch");
        string archived = Tree.Physical("docs/box/arch");
        Assert.Null(await FolderUnzipper.Unzip(archived).Finished);
        Guid id = Guid.NewGuid();
        using IDisposable use = await FolderUses.UseAsync(archived);
        Task<HttpResponseMessage> move = await StartTransferAsync("move", "team", "docs/box", id);
        await Eventually(() => Operations.Running.Any(part => part.PartOf?.Id == id && part.Work.Status.Phase == WorkPhases.InUse),
            "the zipping for it waits");
        Assert.Equal(WorkPhases.ZippingInside, Operations.Find(id)!.Work.Status.Phase);

        await AssertStatus(HttpStatusCode.OK, await CancelAsync(Users.Alice, id));

        await AssertCancelledAsync(move);
        Assert.True(Directory.Exists(Tree.Physical("docs/box")));
        Assert.False(Tree.Exists("team/box"));
        // It stays unzipped, and what used it goes on
        Assert.NotNull(Archives.MountedAt(archived));
    }

    [Fact]
    public async Task A_download_is_cancelled_while_an_archived_directory_is_unzipped_for_it_and_that_stops_too()
    {
        await ArchivedAsync("docs/arch");
        string archived = Tree.Physical("docs/arch");
        Assert.True(await FolderZipper.ZipAsync(archived));
        using ManualResetEventSlim reached = new();
        using ManualResetEventSlim release = new();
        App.Services.GetRequiredService<FolderArchiver>().StepReached = step =>
        {
            if (step != ArchiveStep.Unzipping)
                return;
            reached.Set();
            _ = release.Wait(Timeout);
        };
        HttpResponseMessage started = await Client.SendAsync(Users.Alice, HttpMethod.Post, "/docs?archive=directory",
            JsonContent.Create(new { format = "zip", compression = "store" }), headers: new Dictionary<string, string> { ["Prefer"] = "respond-async" });
        await AssertStatus(HttpStatusCode.Accepted, started);
        Guid id = JsonDocument.Parse(await BodyOf(started)).RootElement.GetProperty("id").GetGuid();
        Assert.True(reached.Wait(Timeout, Cancellation));
        // The unzipping is a part of the download, which is listed by the id the page knows
        StorageOperation part = Assert.Single(Operations.Running, operation => operation.PartOf?.Id == id);
        Assert.Equal(OperationKind.Unzipping, part.Kind);

        await AssertStatus(HttpStatusCode.OK, await CancelAsync(Users.Alice, id));
        release.Set();

        await Eventually(() => Operations.Running.Count == 0, "both ended");
        Assert.True(Archives.IsZipped(archived));
        HttpResponseMessage progress = await Client.GetAsync(Users.Alice, $"/docs?archive={id}&progress");
        await AssertStatus(HttpStatusCode.Conflict, progress);
        Assert.Contains("cancelled", await BodyOf(progress));
    }

    [Fact]
    public async Task Once_it_finishes_cancelling_it_is_refused()
    {
        using WorkProgress work = new(WorkSteps.Copying);
        using RunningOperation operation = Operations.Begin(OperationKind.Copying, Tree.Physical("docs"), work);
        work.Finish();

        HttpResponseMessage response = await CancelAsync(Users.Admin, operation.Operation.Id);

        await AssertStatus(HttpStatusCode.Conflict, response);
        Assert.Equal(new OperationTexts().IsFinishing, await BodyOf(response));
        Assert.False(work.IsCancelled);
        Assert.False(operation.Operation.IsCancelled);
    }

    [Fact]
    public void A_name_that_is_taken_by_a_running_operation_gets_another()
    {
        using WorkProgress first = new(WorkSteps.Copying);
        using WorkProgress second = new(WorkSteps.Copying);
        Guid id = Guid.NewGuid();
        using RunningOperation one = Operations.Begin(OperationKind.Copying, Tree.Physical("docs"), first, id: id);
        using RunningOperation other = Operations.Begin(OperationKind.Copying, Tree.Physical("docs"), second, id: id);

        Assert.Equal(id, one.Operation.Id);
        Assert.NotEqual(id, other.Operation.Id);
        Assert.Same(one.Operation, Operations.Find(id));
    }

    [Fact]
    public void What_it_waits_for_is_only_named_to_who_may_see_that()
    {
        Tree.Config("secret", Cfg.Folder(Cfg.Perms(inherit: false, rwAllow: ["u:carol"], cdAllow: ["u:carol"])));
        using WorkProgress hidden = new(WorkSteps.Zipping);
        using RunningOperation holding = Operations.Begin(OperationKind.Zipping, Tree.Physical("secret"), hidden);
        using WorkProgress waiting = new(WorkSteps.Copying);
        waiting.BeginWaiting(forId: holding.Operation.Id);
        AccessTree tree = App.Services.GetRequiredService<AccessTree>();

        Assert.Equal("Zipping /secret", Operations.StatusFor(Users.Carol.ToPrincipal(), waiting.Status, tree).WaitingFor);
        Assert.Null(Operations.StatusFor(Users.Alice.ToPrincipal(), waiting.Status, tree).WaitingFor);
    }
}
