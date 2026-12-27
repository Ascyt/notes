using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Components.Transfer;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.Operations;

namespace Notes.Tests.Integration.Operations;

/// <summary>
/// Copies, moves and deletes that go on after their request was answered: what can be done meanwhile and what is locked, what becomes of the
/// selection, and how the end is told.
/// </summary>
public sealed class OngoingTransferTests : OngoingWorkTest
{
    [Fact]
    public async Task A_copy_goes_on_after_the_answer_and_only_holds_up_what_it_works_on()
    {
        Tree.File("docs/big/a.md", "a");
        Tree.File("docs/other.md", "other");
        ManualResetEventSlim release = HoldTransfersAt(TransferStep.Copied);
        Guid id = Guid.NewGuid();

        HttpResponseMessage answer = await TransferAsPageAsync(Users.Alice, "copy", "team", id, "docs/big");

        await AssertStatus(HttpStatusCode.Accepted, answer);
        Assert.Equal(id, JsonDocument.Parse(await BodyOf(answer)).RootElement.GetProperty("operation").GetGuid());
        Assert.False(Tree.Exists("team/big"));

        // Everything else in both directories goes on, also another copy into the same one
        await AssertStatus(HttpStatusCode.Redirect, await Client.PostAsync(Users.Alice, "/team?create=file", null));
        await AssertStatus(HttpStatusCode.Redirect, await Client.PostAsync(Users.Alice, "/docs?create=directory", null));
        App.Services.GetRequiredService<TransferExecutor>().StepReached = null;
        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "copy", "team", "docs/other.md"));
        Assert.True(Tree.Exists("team/other.md"));

        // What is in the copied directory can be read, but not changed
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs/big/a.md"));
        HttpResponseMessage refused = await RefusedAsync(() => Client.PostAsync(Users.Alice, "/docs/big?create=file", null));
        Assert.Equal(new EntryTexts().Busy("Copying into /team"), await BodyOf(refused));

        release.Set();
        await AllEndedAsync();
        Assert.Equal("a", Tree.Read("team/big/a.md"));
        Assert.Equal("a", Tree.Read("docs/big/a.md"));
    }

    [Fact]
    public async Task The_configuration_of_the_target_cannot_change_during_a_copy_into_it()
    {
        Tree.File("docs/big/a.md", "a");
        ManualResetEventSlim release = HoldTransfersAt(TransferStep.Copied);
        await AssertStatus(HttpStatusCode.Accepted, await TransferAsPageAsync(Users.Alice, "copy", "team", Guid.NewGuid(), "docs/big"));

        _ = await RefusedAsync(() => Client.PostAsync(Users.Admin, "/team?config", Cfg.Folder()));

        release.Set();
        await AllEndedAsync();
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/team?config", Cfg.Folder()));
    }

    [Fact]
    public async Task A_name_that_something_is_copied_to_is_taken()
    {
        // (New entries are named after the time, which stands still here)
        string name = (await Client.PostAsync(Users.Alice, "/docs?create=directory", null)).Headers.Location!.ToString()["/docs/".Length..];
        ManualResetEventSlim release = HoldTransfersAt(TransferStep.Copied);
        Tree.File("docs/" + name + "/a.md", "a");
        await AssertStatus(HttpStatusCode.Accepted,
            await TransferAsPageAsync(Users.Alice, "copy", "team", Guid.NewGuid(), "docs/" + name));

        HttpResponseMessage created = await Client.PostAsync(Users.Alice, "/team?create=directory", null);

        Assert.Equal("/team/" + name + "_1", created.Headers.Location?.ToString());
        release.Set();
        await AllEndedAsync();
        Assert.Equal("a", Tree.Read("team/" + name + "/a.md"));
    }

    [Fact]
    public async Task Deleting_what_was_moved_away_holds_up_nothing_in_its_directories()
    {
        Tree.File("docs/big/a.md", "a");
        ManualResetEventSlim release = HoldTransfersAt(TransferStep.Placed);

        await AssertStatus(HttpStatusCode.Accepted, await TransferAsPageAsync(Users.Alice, "delete", "docs", Guid.NewGuid(), "docs/big"));

        await Eventually(() => !Tree.Exists("docs/big"), "it is gone");
        await AssertStatus(HttpStatusCode.Redirect, await Client.PostAsync(Users.Alice, "/docs?create=file", null));
        release.Set();
        await AllEndedAsync();
    }

    [Fact]
    public async Task The_selection_is_let_go_of_with_the_answer_and_put_back_if_the_copy_is_cancelled()
    {
        Tree.File("docs/big/a.md", "a");
        ManualResetEventSlim release = HoldTransfersAt(TransferStep.Copied);
        Guid id = Guid.NewGuid();
        await AssertStatus(HttpStatusCode.Accepted, await TransferAsPageAsync(Users.Alice, "copy", "team", id, "docs/big"));
        SelectionSnapshotDto meanwhile = await GetSelectionAsync(Users.Alice);
        Assert.False(meanwhile.Busy);
        Assert.Empty(meanwhile.Paths);

        await AssertStatus(HttpStatusCode.OK, await CancelAsync(Users.Alice, id));
        release.Set();
        await AllEndedAsync();

        Assert.False(Tree.Exists("team/big"));
        await Task.Delay(200, Cancellation);
        Assert.Equal(["docs/big"], (await GetSelectionAsync(Users.Alice)).Paths);
    }

    [Fact]
    public async Task What_was_selected_since_stays_if_the_copy_is_cancelled()
    {
        Tree.File("docs/big/a.md", "a");
        Tree.File("docs/other.md", "other");
        ManualResetEventSlim release = HoldTransfersAt(TransferStep.Copied);
        Guid id = Guid.NewGuid();
        await AssertStatus(HttpStatusCode.Accepted, await TransferAsPageAsync(Users.Alice, "copy", "team", id, "docs/big"));
        _ = await SelectAsync(Users.Alice, "docs/other.md");

        await AssertStatus(HttpStatusCode.OK, await CancelAsync(Users.Alice, id));
        release.Set();
        await AllEndedAsync();

        await Task.Delay(200, Cancellation);
        Assert.Equal(["docs/other.md"], (await GetSelectionAsync(Users.Alice)).Paths);
    }

    [Fact]
    public async Task Who_started_it_is_told_everywhere_how_it_ended_and_why_it_failed()
    {
        Tree.File("docs/big/a.md", "a");
        ManualResetEventSlim release = HoldTransfersAt(TransferStep.Copied);
        LiveClient elsewhere = await PageAsync(Users.Alice, "docs/sub");
        LiveClient appPage = await PageAsync(Users.Alice, null);
        LiveClient bob = await PageAsync(Users.Bob, "docs/sub");
        await AssertStatus(HttpStatusCode.Accepted, await TransferAsPageAsync(Users.Alice, "copy", "team", Guid.NewGuid(), "docs/big"));

        // (Made on the server, where no lock keeps it from appearing)
        Tree.File("team/big/taken.md", "taken");
        release.Set();

        string expected = "Copying into /team: failed. " + new TransferTexts().CreatedInTheMeantime("big");
        await Eventually(() => ToastsOf(elsewhere).Contains(expected) && ToastsOf(appPage).Contains(expected), "they are told");
        Assert.DoesNotContain(ToastsOf(bob), toast => toast.Contains("failed. "));
        Assert.Equal("taken", Tree.Read("team/big/taken.md"));
    }

    [Fact]
    public async Task What_is_refused_is_the_answer_and_a_request_that_does_not_ask_for_it_is_answered_at_the_end()
    {
        Tree.File("docs/big/a.md", "a");
        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "copy", "team", "docs/big"));

        await AssertStatus(HttpStatusCode.Conflict, await TransferAsPageAsync(Users.Alice, "copy", "team", Guid.NewGuid(), "docs/big"));
        Assert.Equal(["docs/big"], (await GetSelectionAsync(Users.Alice)).Paths);
    }

    [Fact]
    public async Task The_entries_it_works_on_are_told_to_the_pages_of_their_directories_where_the_user_may_know_of_them()
    {
        // (Only Carol may open the vault, the team is Alice's too)
        Tree.File("vault/big/a.md", "a");
        ManualResetEventSlim release = HoldTransfersAt(TransferStep.Copied);
        LiveClient from = await PageAsync(Users.Carol, "vault");
        LiveClient to = await PageAsync(Users.Carol, "team");
        LiveClient alice = await PageAsync(Users.Alice, "team");

        await AssertStatus(HttpStatusCode.Accepted, await TransferAsPageAsync(Users.Carol, "copy", "team", Guid.NewGuid(), "vault/big"));

        await Eventually(() => MarkedOn(from) is ["vault/big"], "the page it comes from is told");
        await Eventually(() => MarkedOn(to) is ["+team/big"], "the page it goes to is told");
        Assert.All(alice.AllOf(OperationsLiveUpdates.MessageName), message => Assert.DoesNotContain("big", message.GetRawText()));
        release.Set();
        await AllEndedAsync();
        await Eventually(() => MarkedOn(from) is [] && MarkedOn(to) is [], "the marks are gone");
    }
}
