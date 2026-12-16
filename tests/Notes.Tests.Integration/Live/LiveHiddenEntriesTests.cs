using System.Net;
using System.Text.Json;
using Notes.Features.Editor.Live;
using Notes.Features.Operations;
using Notes.Features.ZippedFolders.Problems;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Auth;
using Notes.Features.Helpers;

namespace Notes.Tests.Integration.Live;

/// <summary>
/// The live connection names an entry by itself, so it has to find out what a page finds out before it answers: a file below a directory the
/// user may not read is hidden, even where the file's own permissions would let them read and write it.
/// </summary>
public sealed class LiveHiddenEntriesTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    private const string Hidden = "vault/shared/plan.md";
    private const string Text = "# hidden plan";

    public async ValueTask DisposeAsync() => await App.DisposeAsync();

    /// <summary>Only carol may read vault; what is in vault/shared is given to the team (alice is in it) by permissions of its own.</summary>
    private void HideSharedFolder()
    {
        Tree.File(Hidden, Text);
        Tree.Config("vault/shared", Cfg.Folder(Cfg.Perms(inherit: false, rwAllow: ["g:team", "u:carol"], cdAllow: ["g:team"])));
    }

    private static bool Ok(JsonElement answer) => answer.GetProperty("ok").GetBoolean();

    [Theory]
    [InlineData(Hidden)]
    [InlineData("vault\\shared\\plan.md")]
    public async Task A_file_below_a_directory_that_may_not_be_read_is_neither_shown_nor_edited(string entry)
    {
        HideSharedFolder();
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/" + Hidden));

        await using LiveClient live = await LiveClient.ConnectAsync(App, Users.Alice, [], Cancellation, entryPath: entry);
        JsonElement watched = await live.InvokeAsync("WatchPreview", [0u], Cancellation);
        JsonElement joined = await live.InvokeAsync("JoinDocument", [null], Cancellation);
        _ = await live.InvokeAsync("EditDocument", [1, 0, new object[] { Text.Length, "more" }], Cancellation);

        Assert.False(Ok(watched));
        Assert.False(Ok(joined));
        Assert.DoesNotContain("hidden plan", watched.ToString() + joined);
        Assert.Equal(Text, Tree.Read(Hidden));
    }

    [Fact]
    public async Task Who_edits_a_hidden_file_is_not_told()
    {
        HideSharedFolder();
        await using LiveClient alice = await LiveClient.ConnectAsync(App, Users.Alice, [DocumentEditorsLiveUpdates.MessageName], Cancellation,
            entryPath: Hidden);
        await using LiveClient carol = await LiveClient.ConnectAsync(App, Users.Carol, [DocumentEditorsLiveUpdates.MessageName], Cancellation,
            entryPath: Hidden);
        Assert.True(Ok(await carol.InvokeAsync("JoinDocument", [null], Cancellation)));

        _ = await carol.WaitForAsync(DocumentEditorsLiveUpdates.MessageName, editors => editors.GetArrayLength() == 1, Cancellation);
        // (Both are told in the same go: alice's has arrived once another answer has)
        _ = await alice.InvokeAsync("WatchPreview", [0u], Cancellation);
        Assert.All(alice.AllOf(DocumentEditorsLiveUpdates.MessageName), editors => Assert.Equal(0, editors.GetArrayLength()));
    }

    [Fact]
    public async Task Joining_ends_once_a_directory_above_may_no_longer_be_read()
    {
        Tree.File("team/plans/a.md", "text");
        Tree.Config("team/plans", Cfg.Folder(Cfg.Perms(inherit: false, rwAllow: ["g:team"])));
        await using LiveClient live = await LiveClient.ConnectAsync(App, Users.Alice, [], Cancellation, entryPath: "team/plans/a.md");
        JsonElement joined = await live.InvokeAsync("JoinDocument", [null], Cancellation);
        Assert.True(Ok(joined));

        Tree.Config("team", Cfg.Folder(Cfg.Perms(inherit: false, rwAllow: ["u:carol"])));
        JsonElement edited = await live.InvokeAsync("EditDocument", [1, joined.GetProperty("version").GetInt32(), new object[] { 4, "more" }], Cancellation);

        Assert.False(Ok(edited));
    }

    [Fact]
    public void Operations_and_problems_in_a_hidden_directory_are_not_told()
    {
        HideSharedFolder();
        string folder = Tree.Physical("vault/shared");
        StorageOperations operations = App.Services.GetRequiredService<StorageOperations>();
        using RunningOperation running = operations.Begin(OperationKind.Zipping, folder, new WorkProgress(["zipping"], CancellationToken.None));
        AccessTree tree = App.Services.GetRequiredService<AccessTree>();
        ProblemsForUsers problems = App.Services.GetRequiredService<ProblemsForUsers>();

        Assert.Empty(operations.VisibleTo(Users.Alice.ToPrincipal(), tree));
        Assert.Single(operations.VisibleTo(Users.Carol.ToPrincipal(), tree));
        Assert.False(problems.MayRead(Users.Alice.ToPrincipal(), folder));
        Assert.True(problems.MayRead(Users.Carol.ToPrincipal(), folder));
    }

    [Theory]
    [InlineData("/?hashes=vault%5Cshared%5Cplan.md")]
    [InlineData("/?hashes=vault%2Fshared%2Fplan.md")]
    public async Task The_hashes_of_a_file_are_only_given_by_its_own_directory(string address)
    {
        HideSharedFolder();

        HttpResponseMessage response = await Client.GetAsync(Users.Alice, $"{address}&size={Text.Length}&piece=1048576");

        await AssertStatus(HttpStatusCode.BadRequest, response);
    }
}

/// <summary>The same for what the site doesn't show (<c>Config:Exposed</c>).</summary>
public sealed class LiveUnexposedEntriesTests(ExposedNotesAppFactory app) : IntegrationTest(app), IClassFixture<ExposedNotesAppFactory>
{
    [Fact]
    public async Task A_file_the_site_does_not_show_is_neither_shown_nor_edited()
    {
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/mixed/open.md"));
        await using LiveClient live = await LiveClient.ConnectAsync(App, Users.Alice, [], Cancellation, entryPath: "mixed/open.md");

        Assert.False((await live.InvokeAsync("WatchPreview", [0u], Cancellation)).GetProperty("ok").GetBoolean());
        Assert.False((await live.InvokeAsync("JoinDocument", [null], Cancellation)).GetProperty("ok").GetBoolean());
    }
}
