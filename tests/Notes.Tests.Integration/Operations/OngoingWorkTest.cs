using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Components.Transfer;
using Notes.Features.Helpers;
using Notes.Features.Operations;

namespace Notes.Tests.Integration.Operations;

/// <summary>
/// For the tests of operations that go on after their request was answered (docs/development/storage-operations.md, Going on without the page):
/// requests are answered as soon as their work is under way, and copies can be held once everything is copied. Each test has an app of its own.
/// </summary>
public abstract class OngoingWorkTest : IntegrationTest, IAsyncDisposable
{
    protected static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly List<LiveClient> _pages = [];
    private readonly List<ManualResetEventSlim> _holds = [];

    protected OngoingWorkTest() : base(new NotesAppFactory())
    {
        App.Services.GetRequiredService<OngoingWork>().AnswersAfter = TimeSpan.Zero;
    }

    /// <summary>Sends what has to wait for something, and is refused as that takes too long.</summary>
    protected async Task<HttpResponseMessage> RefusedAsync(Func<Task<HttpResponseMessage>> send)
    {
        EntryLocks locks = App.Services.GetRequiredService<EntryLocks>();
        TimeSpan before = locks.RefusesAfter;
        locks.RefusesAfter = TimeSpan.FromMilliseconds(100);
        HttpResponseMessage response = await send();
        locks.RefusesAfter = before;
        await AssertStatus(HttpStatusCode.Conflict, response);
        return response;
    }

    public async ValueTask DisposeAsync()
    {
        // (The app waits for what goes on)
        foreach (ManualResetEventSlim hold in _holds)
            hold.Set();
        foreach (LiveClient page in _pages)
            await page.DisposeAsync();
        await App.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    protected StorageOperations Operations => App.Services.GetRequiredService<StorageOperations>();

    /// <summary>For holding work until it is set, at the latest once the test is over.</summary>
    protected ManualResetEventSlim Hold()
    {
        ManualResetEventSlim release = new();
        _holds.Add(release);
        return release;
    }

    /// <summary>Holds each transfer at the step until the result is set.</summary>
    protected ManualResetEventSlim HoldTransfersAt(TransferStep held)
    {
        ManualResetEventSlim release = Hold();
        App.Services.GetRequiredService<TransferExecutor>().StepReached = step =>
        {
            if (step == held)
                _ = release.Wait(Timeout);
        };
        return release;
    }

    protected static async Task Eventually(Func<bool> condition, string what)
    {
        DateTime end = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > end)
                Assert.Fail("Timed out waiting until " + what);
            await Task.Delay(20, Cancellation);
        }
    }

    protected Task AllEndedAsync() => Eventually(() => Operations.Running.Count == 0, "all operations ended");

    /// <summary>Sends it as a page does, which may be answered before it is done.</summary>
    protected Task<HttpResponseMessage> SendAsPageAsync(TestUser user, string url, HttpContent content, Guid id)
        => Client.SendAsync(user, HttpMethod.Post, url, content,
            headers: new Dictionary<string, string> { [StorageOperations.IdHeader] = id.ToString(), ["Prefer"] = "respond-async" });

    /// <summary>Selects the paths and transfers them as a page does.</summary>
    protected async Task<HttpResponseMessage> TransferAsPageAsync(TestUser user, string kind, string target, Guid id, params string[] paths)
    {
        SelectionSnapshotDto selection = await SelectAsync(user, paths);
        return await SendAsPageAsync(user, "/" + target + "?transfer=" + kind, JsonContent.Create(new { version = selection.Version }), id);
    }

    protected Task<HttpResponseMessage> CancelAsync(TestUser user, Guid id)
        => Client.PostJsonAsync(user, "/?operations=cancel", new { id });

    protected async Task<LiveClient> PageAsync(TestUser user, string? entryPath)
    {
        LiveClient page = await LiveClient.ConnectAsync(App, user, [OperationNotifications.MessageName, OperationsLiveUpdates.MessageName],
            Cancellation, entryPath: entryPath);
        _pages.Add(page);
        return page;
    }

    protected static string[] ToastsOf(LiveClient page)
        => [.. page.AllOf(OperationNotifications.MessageName).Select(toast => toast.GetProperty("text").GetString()!)];

    /// <summary>The entries of the page's directory that its operations were last told to work on: the path, with "+" for one on its way.</summary>
    protected static string[] MarkedOn(LiveClient page)
        => page.AllOf(OperationsLiveUpdates.MessageName) is [.., { } last]
            ? [.. last.EnumerateArray().SelectMany(operation => operation.GetProperty("entries").EnumerateArray())
                .Select(entry => (entry.GetProperty("isArriving").GetBoolean() ? "+" : "") + entry.GetProperty("path").GetString()).Order()]
            : [];

    protected static string WithArchive(JsonObject? archive)
    {
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = archive;
        return config.ToJsonString();
    }
}
