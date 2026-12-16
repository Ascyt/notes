using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Components.Selection;
using Notes.Features.ZippedFolders;
using Notes.Tests.Integration.Archives;
using Notes.Tests.Integration.Operations;

namespace Notes.Tests.Integration.Live;

/// <summary>
/// What the pages are told without asking, besides the storage operations (StorageOperationsTests) and the archives being made
/// (ArchiveTimingTests): the user's selection, and the archived folders being zipped. Each test has an app of its own.
/// </summary>
public sealed class LiveMessagesTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    private readonly List<LiveClient> _pages = [];

    public async ValueTask DisposeAsync()
    {
        foreach (LiveClient page in _pages)
            await page.DisposeAsync();
        await App.DisposeAsync();
    }

    private async Task<LiveClient> PageOf(TestUser user, string message)
    {
        LiveClient page = await LiveClient.ConnectAsync(App, user, [message], Cancellation);
        _pages.Add(page);
        return page;
    }

    [Fact]
    public async Task A_page_is_told_the_selection_its_user_changed_elsewhere_and_no_one_else_is()
    {
        LiveClient alices = await PageOf(Users.Alice, SelectionLiveUpdates.MessageName);
        LiveClient carols = await PageOf(Users.Carol, SelectionLiveUpdates.MessageName);
        _ = await alices.WaitForAsync(SelectionLiveUpdates.MessageName, _ => true, Cancellation);

        // (As another tab does)
        await AssertStatus(HttpStatusCode.OK, await Client.PostJsonAsync(Users.Alice, "/?selection=add", new { paths = new[] { "docs/a.md" } }));

        JsonElement told = await alices.WaitForAsync(SelectionLiveUpdates.MessageName,
            sent => sent.GetProperty("paths").GetArrayLength() == 1, Cancellation);
        Assert.Equal("docs/a.md", told.GetProperty("paths")[0].GetString());
        Assert.Equal(0, (await carols.WaitForAsync(SelectionLiveUpdates.MessageName, _ => true, Cancellation))
            .GetProperty("paths").GetArrayLength());
    }

    [Fact]
    public async Task A_page_is_told_which_archived_folders_it_may_read_are_being_zipped()
    {
        Tree.File("vault/note.md", "inside");
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = new JsonObject { ["enabled"] = true };
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/vault?config", config.ToJsonString()));
        LiveClient alices = await PageOf(Users.Alice, ArchivedFolderLiveUpdates.MessageName);
        LiveClient carols = await PageOf(Users.Carol, ArchivedFolderLiveUpdates.MessageName);

        // Held once its archive is written, so that it is still being zipped
        ManualResetEventSlim reached = new();
        ManualResetEventSlim release = new();
        App.Services.GetRequiredService<FolderArchiver>().StepReached = step =>
        {
            if (step != ArchiveStep.ArchiveWritten)
                return;
            reached.Set();
            _ = release.Wait(TimeSpan.FromSeconds(30));
        };
        FolderZipper zipper = App.Services.GetRequiredService<FolderZipper>();
        Task<bool> zipping = Task.Run(() => zipper.ZipAsync(Tree.Physical("vault")), Cancellation);
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30), Cancellation));

        JsonElement told = await carols.WaitForAsync(ArchivedFolderLiveUpdates.MessageName, sent => sent.GetArrayLength() == 1, Cancellation);
        Assert.Equal("/vault", told[0].GetProperty("address").GetString());
        Assert.Equal("zipping", told[0].GetProperty("state").GetString());
        Assert.Equal(0, (await alices.WaitForAsync(ArchivedFolderLiveUpdates.MessageName, _ => true, Cancellation)).GetArrayLength());
        release.Set();

        Assert.True(await zipping);
        _ = await carols.WaitForAsync(ArchivedFolderLiveUpdates.MessageName, sent => sent.GetArrayLength() == 0, Cancellation);
    }
}
