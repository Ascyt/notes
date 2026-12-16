using System.Net;
using Microsoft.Extensions.DependencyInjection;

namespace Notes.Tests.Integration.Selection;

/// <summary>Selections are forgotten after 30 minutes without use.</summary>
public sealed class SelectionTimingTests : TimingTest
{
    [Fact]
    public async Task A_selection_left_alone_for_half_an_hour_is_forgotten()
    {
        _ = await SelectAsync(Users.Alice, "docs/a.md");

        App.Time.Advance(TimeSpan.FromMinutes(31));

        Assert.Empty((await GetSelectionAsync(Users.Alice)).Paths);
    }

    [Fact]
    public async Task Looking_at_the_selection_keeps_it()
    {
        _ = await SelectAsync(Users.Alice, "docs/a.md");

        for (int i = 0; i < 3; i++)
        {
            App.Time.Advance(TimeSpan.FromMinutes(25));
            // Every page of a directory looks at it
            await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs"));
        }

        Assert.Equal(["docs/a.md"], (await GetSelectionAsync(Users.Alice)).Paths);
    }

    [Fact]
    public async Task A_page_that_still_shows_a_forgotten_selection_can_not_transfer_it()
    {
        SelectionSnapshotDto shown = await SelectAsync(Users.Alice, "docs/a.md", "docs/nested");
        string before = Tree.Snapshot();

        App.Time.Advance(TimeSpan.FromMinutes(31));
        HttpResponseMessage response = await Client.PostJsonAsync(Users.Alice, "/team?transfer=move", new { version = shown.Version });

        Assert.False(response.IsSuccessStatusCode);
        Assert.Equal(before, Tree.Snapshot());
    }

    [Fact]
    public async Task A_forgotten_selection_is_a_fresh_one_that_works_as_usual()
    {
        _ = await SelectAsync(Users.Alice, "docs/a.md");
        App.Time.Advance(TimeSpan.FromHours(5));

        SelectionSnapshotDto fresh = await SelectAsync(Users.Alice, "docs/nested/b.md");
        HttpResponseMessage response = await Client.PostJsonAsync(Users.Alice, "/team?transfer=copy", new { version = fresh.Version });

        await AssertStatus(HttpStatusCode.OK, response);
        Assert.True(Tree.Exists("team/b.md"));
        Assert.False(Tree.Exists("team/a.md"));
    }

    /// <summary>
    /// A long copy or move: nothing looks at the selection while it runs, but it must not be forgotten while it is busy. Otherwise the user
    /// (another tab) could select again and start a second transfer, and the end of the first one would clear what they selected meanwhile.
    /// </summary>
    [Fact]
    public async Task A_selection_is_not_forgotten_while_it_is_being_transferred()
    {
        SelectionSnapshotDto selection = await SelectAsync(Users.Alice, "docs/a.md");
        Task<HttpResponseMessage> transfer;
        HttpResponseMessage meanwhile;
        using (await HoldLockOfAllEntriesAsync())
        {
            transfer =Client.PostJsonAsync(Users.Alice, "/team?transfer=copy", new { version = selection.Version });
            await Eventually(() => App.Services.GetRequiredService<Notes.Features.Components.Selection.ISelectionService>().Get(Users.Alice.Sub!).Busy, "the transfer has started");

            App.Time.Advance(TimeSpan.FromMinutes(31));
            meanwhile = await Client.PostJsonAsync(Users.Alice, "/?selection=add", new { paths = new[] { "docs/nested" } });
        }

        await AssertStatus(HttpStatusCode.OK, await transfer.WaitAsync(Timeout, Cancellation));
        await AssertStatus(HttpStatusCode.Conflict, meanwhile);
    }
}
