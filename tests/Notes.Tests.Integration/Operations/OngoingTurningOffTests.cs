using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Operations;
using Notes.Features.ZippedFolders;

namespace Notes.Tests.Integration.Operations;

/// <summary>Turning archiving off by saving the configuration, going on after that was answered: done, or put back.</summary>
public sealed class OngoingTurningOffTests : OngoingWorkTest
{
    private ArchivedFolders Archives => App.Services.GetRequiredService<ArchivedFolders>();
    private string Vault => Tree.Physical("docs/vault");

    private static string Archived => WithArchive(new JsonObject { ["enabled"] = true });
    private static string TurnedOff => WithArchive(new JsonObject { ["enabled"] = false });

    /// <summary>docs/vault zipped, and unzipping it held until the result is set.</summary>
    private async Task<ManualResetEventSlim> ZippedVaultAsync()
    {
        Tree.File("docs/vault/note.md", "inside");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/vault?config", Archived));
        Assert.True(await App.Services.GetRequiredService<FolderZipper>().ZipAsync(Vault));
        ManualResetEventSlim release = Hold();
        App.Services.GetRequiredService<FolderArchiver>().StepReached = step =>
        {
            if (step == ArchiveStep.Unzipping)
                _ = release.Wait(Timeout);
        };
        return release;
    }

    private bool? EnabledNow => App.Services.GetRequiredService<FolderConfigStore>().Get(Vault).Config?.OwnArchive?.Enabled;

    [Fact]
    public async Task The_configuration_is_saved_with_the_answer_and_archiving_is_turned_off_after_it()
    {
        ManualResetEventSlim release = await ZippedVaultAsync();
        LiveClient parent = await PageAsync(Users.Admin, "docs");
        LiveClient elsewhere = await PageAsync(Users.Admin, "team");
        Guid id = Guid.NewGuid();

        HttpResponseMessage answer = await SendAsPageAsync(Users.Admin, "/docs/vault?config", new StringContent(TurnedOff), id);

        await AssertStatus(HttpStatusCode.Accepted, answer);
        Assert.Contains("false", await BodyOf(answer));
        // (The answer may even come before it begins)
        await Eventually(() => Operations.Find(id)?.Work.Status.Phase == WorkPhases.Unzipping, "it is unzipped");
        // Who opens it waits for what is in it, rather than finding it empty
        HttpResponseMessage opened = await Client.GetAsync(Users.Admin, "/docs/vault");
        await AssertStatus(HttpStatusCode.Accepted, opened);
        Assert.Contains("id=\"unzipping\"", await BodyOf(opened));
        await AssertStatus(HttpStatusCode.ServiceUnavailable, await Client.GetAsync(Users.Admin, "/docs/vault/note.md?raw"));
        // It belongs to who saved it, and its directory is locked meanwhile
        Assert.Equal((Users.Admin.Sub, OperationKind.TurningOff), (Operations.Find(id)!.UserId, Operations.Find(id)!.Kind));
        _ = await RefusedAsync(() => Client.PostAsync(Users.Admin, "/docs/vault?config", Archived));
        await Eventually(() => MarkedOn(parent) is ["docs/vault"], "the listing it is in is told");

        release.Set();
        await AllEndedAsync();
        Assert.Null(Archives.ArchiveStateOf(Vault));
        Assert.Equal("inside", Tree.Read("docs/vault/note.md"));
        Assert.False(EnabledNow);
        await Eventually(() => ToastsOf(elsewhere) is [{ } done] && done.Contains(": done"), "who saved it is told elsewhere too");
        Assert.Contains("note.md", WithoutUploadNames(await BodyOf(await Client.GetAsync(Users.Admin, "/docs/vault"))));
    }

    [Fact]
    public async Task Cancelled_after_the_answer_the_configuration_is_put_back_which_is_told_everywhere()
    {
        ManualResetEventSlim release = await ZippedVaultAsync();
        LiveClient elsewhere = await PageAsync(Users.Admin, "team");
        Guid id = Guid.NewGuid();
        await AssertStatus(HttpStatusCode.Accepted, await SendAsPageAsync(Users.Admin, "/docs/vault?config", new StringContent(TurnedOff), id));

        await Eventually(() => Operations.Find(id) is not null, "it began");
        await AssertStatus(HttpStatusCode.OK, await CancelAsync(Users.Admin, id));
        release.Set();

        ConfigTexts texts = new();
        await Eventually(() => ToastsOf(elsewhere).Contains(texts.PutBack("/docs/vault", texts.UnarchivingCancelled)), "they are told");
        Assert.True(EnabledNow);
        Assert.True(Archives.IsZipped(Vault));
        // Nothing is locked any more
        await Eventually(() => Operations.Running.Count == 0, "it ended");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/vault?config", Archived));
    }
}
