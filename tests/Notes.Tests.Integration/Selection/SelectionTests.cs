using System.Net;

namespace Notes.Tests.Integration.Selection;

/// <summary>Selecting (security specification, Operations).</summary>
public sealed class SelectionTests(NotesAppFactory app) : IntegrationTest(app)
{
    [Fact]
    public async Task Only_openable_entries_can_be_selected_the_rest_is_skipped_silently()
    {
        SelectionSnapshotDto selection = await SelectAsync(Users.Alice,
            "docs/a.md", "DOCS/NESTED", "/mixed/open.md/",
            "vault", "vault/secret.md", "mixed/locked.md", "mixed/closed", "mixed/closed/hidden.md", "broken/x.md",
            "", "/", ".", "..", "../outside", "_", "_/temp", ".config.json", "mixed/.config.json", "missing.md", "docs/../vault/secret.md");

        Assert.Equal(["docs/a.md", "docs/nested", "mixed/open.md"], selection.Paths);
        Assert.Equal(1, selection.DirectoryCount);
    }

    [Fact]
    public async Task What_the_card_says_about_deleting_comes_from_the_permissions()
    {
        Assert.True((await SelectAsync(Users.Alice, "docs/a.md")).CanDelete);
        // Only the entry itself: what is inside a directory (mixed/keep.md may not be deleted) is up to the transfer, which refuses it
        Assert.True((await SelectAsync(Users.Alice, "mixed")).CanDelete);
        // (The selection is of all that is selected: one entry that can't be deleted is enough)
        Assert.False((await SelectAsync(Users.Alice, "shelf/item.md")).CanDelete);
    }

    [Fact]
    public async Task Users_without_an_id_or_without_read_on_the_root_have_no_selection()
    {
        // Nobody is logged in, so the a of the base tree lets them read the root: take it away
        Tree.Config("", Cfg.Folder(Cfg.Perms(inherit: false, rwAllow: ["g:team"])));
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Anonymous, "/?selection"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.PostJsonAsync(Users.Anonymous, "/?selection=add", new { paths = new[] { "docs/a.md" } }));
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Nobody, "/?selection"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.PostJsonAsync(Users.Nobody, "/?selection=add", new { paths = new[] { "docs/a.md" } }));
    }

    [Fact]
    public async Task Selections_are_per_user()
    {
        _ = await SelectAsync(Users.Alice, "docs/a.md");

        Assert.Empty((await GetSelectionAsync(Users.Carol)).Paths);
        Assert.Equal(["docs/a.md"], (await GetSelectionAsync(Users.Alice)).Paths);
    }

    [Fact]
    public async Task Malformed_selection_requests_are_refused()
    {
        await AssertStatus(HttpStatusCode.BadRequest, await Client.PostJsonAsync(Users.Alice, "/?selection=add", new { paths = Enumerable.Repeat("docs/a.md", 10_001).ToArray() }));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.PostJsonAsync(Users.Alice, "/?selection=add", new { other = 1 }));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.PostJsonAsync(Users.Alice, "/?selection=steal", new { paths = Array.Empty<string>() }));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.SendAsync(Users.Alice, HttpMethod.Post, "/?selection=add", new StringContent("{", System.Text.Encoding.UTF8, "application/json")));
    }

    [Fact]
    public async Task Unselecting_needs_nothing()
    {
        _ = await SelectAsync(Users.Alice, "team/plan.md");
        Tree.Config("team", Cfg.Folder(Cfg.Perms(inherit: false)));

        HttpResponseMessage response = await Client.PostJsonAsync(Users.Alice, "/?selection=remove", new { paths = new[] { "team/plan.md" } });

        await AssertStatus(HttpStatusCode.OK, response);
        Assert.Empty((await GetSelectionAsync(Users.Alice)).Paths);
    }
}
