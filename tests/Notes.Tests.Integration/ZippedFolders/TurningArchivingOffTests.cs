using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Operations;
using Notes.Features.ZippedFolders;

namespace Notes.Tests.Integration.ZippedFolders;

/// <summary>
/// Turning archiving off as a storage operation (docs/development/storage-operations.md, Turning archiving off): one for each directory, with
/// steps, toasts and Cancel. Saved for the directory itself, a cancelled one saves nothing; several below an <c>onLowestLevel</c> directory are
/// told together, and one that is cancelled stays archived until the next start. Each test has an app of its own.
/// </summary>
public sealed class TurningArchivingOffTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly List<OperationAnnouncement> _told = [];

    public async ValueTask DisposeAsync() => await App.DisposeAsync();

    private ArchivedFolders Archives => App.Services.GetRequiredService<ArchivedFolders>();
    private FolderZipper FolderZipper => App.Services.GetRequiredService<FolderZipper>();
    private FolderUses FolderUses => App.Services.GetRequiredService<FolderUses>();
    private StorageOperations Operations => App.Services.GetRequiredService<StorageOperations>();

    private string Vault => Tree.Physical("docs/vault");

    private static string WithArchive(JsonObject? archive)
    {
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = archive;
        return config.ToJsonString();
    }

    private static string Archived => WithArchive(new JsonObject { ["enabled"] = true });
    private static string TurnedOff => WithArchive(new JsonObject { ["enabled"] = false });
    private static string LowestLevel => WithArchive(new JsonObject { ["enabled"] = true, ["onLowestLevel"] = true });

    /// <summary>docs/vault archived by an admin, with a file in it (and so unzipped).</summary>
    private async Task ArchiveVaultAsync()
    {
        Tree.File("docs/vault/note.md", "inside");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/vault?config", Archived));
        Assert.NotNull(Archives.MountedAt(Vault));
    }

    /// <summary>What is told in toasts from now on.</summary>
    private void Listen() => Operations.Announced += announcement =>
    {
        lock (_told)
            _told.Add(announcement);
    };

    private List<OperationAnnouncement> Told()
    {
        lock (_told)
            return [.. _told];
    }

    private Task<HttpResponseMessage> SaveAsOperationAsync(string folder, string config, Guid id)
        => Task.Run(() => Client.SendAsync(Users.Admin, HttpMethod.Post, "/" + folder + "?config", new StringContent(config),
            headers: new Dictionary<string, string> { [StorageOperations.IdHeader] = id.ToString() }), Cancellation);

    private Task<HttpResponseMessage> CancelAsync(Guid id) => Client.PostJsonAsync(Users.Admin, "/?operations=cancel", new { id });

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

    private async Task SoftRestartAsync()
    {
        using IServiceScope scope = App.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<Notes.Features.Maintenance.SoftRestartJob>().RunAsync();
    }

    /// <summary>Holds the unzipping of the archive at the step (the first time) until released.</summary>
    private (ManualResetEventSlim Reached, ManualResetEventSlim Release) HoldAt(ArchiveStep held)
    {
        ManualResetEventSlim reached = new();
        ManualResetEventSlim release = new();
        FolderArchiver archiver = App.Services.GetRequiredService<FolderArchiver>();
        archiver.StepReached = step =>
        {
            if (step != held)
                return;
            archiver.StepReached = null;
            reached.Set();
            _ = release.Wait(Timeout);
        };
        return (reached, release);
    }

    private bool HasLeftovers()
    {
        string work = Tree.Physical("_/temp/zipping/turning-off");
        return Directory.Exists(work) && Directory.EnumerateFileSystemEntries(work).Any();
    }

    [Fact]
    public async Task A_zipped_one_is_unzipped_into_place_as_an_operation_of_who_saved_it_with_its_steps()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Vault));
        Listen();
        Guid id = Guid.NewGuid();
        WorkStatus? whileUnzipping = null;
        App.Services.GetRequiredService<FolderArchiver>().StepReached = step =>
        {
            if (step == ArchiveStep.Unzipping)
                whileUnzipping = Operations.Find(id)?.Work.Status;
        };

        await AssertStatus(HttpStatusCode.OK, await SaveAsOperationAsync("docs/vault", TurnedOff, id));

        Assert.NotNull(whileUnzipping);
        Assert.Equal((WorkPhases.Unzipping, 2, 4), (whileUnzipping.Phase, whileUnzipping.Step, whileUnzipping.Steps));
        Assert.Null(Archives.ArchiveStateOf(Vault));
        Assert.Equal("inside", await File.ReadAllTextAsync(Path.Combine(Vault, "note.md"), Cancellation));
        Assert.False(File.Exists(Path.Combine(Vault, "_.7z")));
        // Told that it began and how it ended, by whom; the unzipping in it is no operation of its own
        List<OperationAnnouncement> told = Told();
        Assert.Equal(2, told.Count);
        Assert.All(told, announcement => Assert.Equal(id, announcement.Id));
        Assert.All(told, announcement => Assert.NotNull(announcement.UserId));
        AnnouncedOperation ended = Assert.Single(told[1].Operations);
        Assert.Equal((OperationKind.TurningOff, "docs/vault", OperationOutcome.Done, 1),
            (ended.Kind, ended.VirtualPath, ended.End!.Outcome, ended.End.Entries));
        Assert.Empty(Operations.Running);
    }

    [Fact]
    public async Task Cancelled_while_it_is_unzipped_nothing_is_saved_and_it_stays_zipped()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Vault));
        string? configBefore = Tree.ReadConfig("docs/vault");
        Listen();
        (ManualResetEventSlim reached, ManualResetEventSlim release) = HoldAt(ArchiveStep.Unzipping);
        using (reached)
        using (release)
        {
            Guid id = Guid.NewGuid();
            Task<HttpResponseMessage> save = SaveAsOperationAsync("docs/vault", TurnedOff, id);
            Assert.True(reached.Wait(Timeout, Cancellation));

            await AssertStatus(HttpStatusCode.OK, await CancelAsync(id));
            release.Set();

            HttpResponseMessage response = await save.WaitAsync(Timeout, Cancellation);
            await AssertStatus(HttpStatusCode.Conflict, response);
            Assert.Equal(new ConfigTexts().UnarchivingCancelled, await BodyOf(response));
        }

        Assert.Equal(configBefore, Tree.ReadConfig("docs/vault"));
        Assert.True(Archives.IsZipped(Vault));
        Assert.False(HasLeftovers());
        Assert.Empty(Operations.Running);
        AnnouncedOperation ended = Told().Last().Operations.Single();
        Assert.Equal((OperationOutcome.Stopped, OperationReason.Cancelled), (ended.End!.Outcome, ended.End.Reason));
        // And it is opened as before
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs/vault/note.md?download"));
    }

    [Fact]
    public async Task Cancelled_while_it_waits_until_nothing_uses_it_it_stays_as_it_was_without_a_toast()
    {
        await ArchiveVaultAsync();
        Listen();
        Guid id = Guid.NewGuid();
        Task<HttpResponseMessage> save;
        using (await FolderUses.UseAsync(Vault))
        {
            save = SaveAsOperationAsync("docs/vault", TurnedOff, id);
            await Eventually(() => Operations.Find(id)?.Work.Status is { IsWaiting: true, Phase: WorkPhases.InUse }, "it waits for the use");

            await AssertStatus(HttpStatusCode.OK, await CancelAsync(id));
            await AssertStatus(HttpStatusCode.Conflict, await save.WaitAsync(Timeout, Cancellation));
        }

        Assert.Equal(ArchiveState.Unzipped, Archives.ArchiveStateOf(Vault));
        Assert.NotNull(Archives.MountedAt(Vault));
        Assert.Contains("\"enabled\":true", Tree.ReadConfig("docs/vault"));
        // Its work never began
        Assert.Empty(Told());
    }

    [Fact]
    public async Task Once_its_contents_are_in_place_it_can_not_be_cancelled_any_more()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Vault));
        (ManualResetEventSlim reached, ManualResetEventSlim release) = HoldAt(ArchiveStep.UnzippedInPlace);
        using (reached)
        using (release)
        {
            Guid id = Guid.NewGuid();
            Task<HttpResponseMessage> save = SaveAsOperationAsync("docs/vault", TurnedOff, id);
            Assert.True(reached.Wait(Timeout, Cancellation));

            HttpResponseMessage cancel = await CancelAsync(id);
            release.Set();

            await AssertStatus(HttpStatusCode.Conflict, cancel);
            Assert.Equal(new OperationTexts().IsFinishing, await BodyOf(cancel));
            await AssertStatus(HttpStatusCode.OK, await save.WaitAsync(Timeout, Cancellation));
        }
        Assert.Null(Archives.ArchiveStateOf(Vault));
        Assert.Equal("inside", await File.ReadAllTextAsync(Path.Combine(Vault, "note.md"), Cancellation));
    }

    [Fact]
    public async Task Several_below_an_onLowestLevel_directory_are_told_together_and_one_that_is_cancelled_stays_archived_until_the_next_start()
    {
        Tree.File("docs/media/a/x.md", "x");
        Tree.File("docs/media/b/y.md", "y");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/media?config", LowestLevel));
        string a = Tree.Physical("docs/media/a");
        Assert.Equal(ArchiveState.Unzipped, Archives.ArchiveStateOf(a));
        Listen();

        using (await FolderUses.UseAsync(a))
        {
            Task<HttpResponseMessage> save = Task.Run(() => Client.PostAsync(Users.Admin, "/docs/media?config", TurnedOff), Cancellation);
            StorageOperation? waiting = null;
            await Eventually(() => (waiting = Operations.Running.FirstOrDefault(operation => operation.Kind == OperationKind.TurningOff
                && operation.PhysicalPath == a && operation.Work.Status.Phase == WorkPhases.InUse)) is not null, "a waits for its use");
            Assert.True(waiting!.Cancel(Users.Admin.ToPrincipal()));

            // The configuration is saved all the same
            await AssertStatus(HttpStatusCode.OK, await save.WaitAsync(Timeout, Cancellation));
        }

        // (Its configuration says it isn't archived any more: what is on the disk says it still is)
        Assert.NotNull(Archives.MountedAt(a));
        Assert.Null(Archives.MountedAt(Tree.Physical("docs/media/b")));
        Assert.True(File.Exists(Tree.Physical("docs/media/b/y.md")));
        // One toast that they began, one how they ended
        List<OperationAnnouncement> told = Told();
        Assert.Equal(2, told.Count);
        Assert.Equal(2, told[0].Operations.Count);
        Assert.Equal(told[0].Id, told[1].Id);
        Dictionary<string, OperationEnd> ends = told[1].Operations.ToDictionary(operation => operation.VirtualPath, operation => operation.End!);
        Assert.Equal(OperationReason.Cancelled, ends["docs/media/a"].Reason);
        Assert.True(ends["docs/media/b"].IsDone);

        // The job doesn't undo the cancelling
        await App.Services.GetRequiredService<ArchivingReconciler>().ReconcileLowestLevelsAsync();
        Assert.NotNull(Archives.MountedAt(a));

        // The next start (here the soft restart) does turn it off
        await SoftRestartAsync();
        Assert.Null(Archives.MountedAt(a));
        Assert.Equal(["x.md"], Directory.EnumerateFileSystemEntries(a).Select(Path.GetFileName).Where(name => name != ".config.json"));
        Assert.Equal("x", await File.ReadAllTextAsync(Tree.Physical("docs/media/a/x.md"), Cancellation));
    }

    [Fact]
    public async Task Turned_off_by_the_app_it_begins_only_once_nothing_keeps_it_from_being_done()
    {
        await ArchiveVaultAsync();
        // Edited on the server
        Tree.Config("docs/vault", TurnedOff);
        Listen();

        using (await FolderUses.UseAsync(Vault))
            await SoftRestartAsync();

        // Left for the next time, without an operation
        Assert.NotNull(Archives.MountedAt(Vault));
        Assert.DoesNotContain(Told(), announcement => announcement.Operations.Any(operation => operation.Kind == OperationKind.TurningOff));

        await SoftRestartAsync();

        Assert.Null(Archives.MountedAt(Vault));
        Assert.True(File.Exists(Path.Combine(Vault, "note.md")));
        List<OperationAnnouncement> turnedOff = [.. Told().Where(announcement => announcement.Operations.Any(operation => operation.Kind == OperationKind.TurningOff))];
        Assert.Equal(2, turnedOff.Count);
        Assert.All(turnedOff, announcement => Assert.Null(announcement.UserId));
        Assert.True(turnedOff[1].Operations.Single().End!.IsDone);
    }
}
