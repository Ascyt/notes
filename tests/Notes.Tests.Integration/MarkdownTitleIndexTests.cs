using System.Net;
using System.Net.Http.Json;

namespace Notes.Tests.Integration;

/// <summary>
/// The titles of the markdown files are only taken from memory (MarkdownTitleIndex): what the app changes is in it at once, what is changed on
/// disk by hand once the background job looked.
/// </summary>
public sealed class MarkdownTitleIndexTests(NotesAppFactory app) : IntegrationTest(app)
{
    private sealed record RunnerAnswer(string Address);

    /// <summary>Where a runner query leads from the root (which matches markdown files by their titles), or null.</summary>
    private async Task<string?> FindAsync(string query)
    {
        HttpResponseMessage response = await Client.GetAsync(Users.Alice, "/?runner=" + Uri.EscapeDataString(query));
        return response.StatusCode == HttpStatusCode.NotFound ? null : (await response.Content.ReadFromJsonAsync<RunnerAnswer>(Cancellation))!.Address;
    }

    [Fact]
    public async Task A_file_changed_by_hand_shows_its_new_title_once_the_job_looked()
    {
        await File.WriteAllTextAsync(Tree.Physical("docs/hand.md"), "# Written by hand", Cancellation);

        // Not read by the listing itself: shown by its file name until then
        Assert.DoesNotContain("Written by hand", await BodyOf(await Client.GetAsync(Users.Alice, "/docs")));
        App.MarkdownChangedOnDisk();
        Assert.Contains("Written by hand", await BodyOf(await Client.GetAsync(Users.Alice, "/docs")));
        Assert.Equal("/docs/hand.md", await FindAsync("docs/written"));
    }

    [Fact]
    public async Task A_saved_title_is_shown_at_once()
    {
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/a.md", "# Saved title\ntext"));

        Assert.Contains("Saved title", await BodyOf(await Client.GetAsync(Users.Alice, "/docs")));
        Assert.Equal("/docs/a.md", await FindAsync("docs/saved"));
    }

    [Fact]
    public async Task A_renamed_file_keeps_its_title()
    {
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/readme.md?rename=intro.md"));

        Assert.Equal("/intro.md", await FindAsync("readm"));
    }

    [Fact]
    public async Task The_files_of_a_renamed_directory_keep_their_titles()
    {
        Tree.File("docs/zeta.md", "# Alpha guide");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs?rename=documents"));

        Assert.Equal("/documents/zeta.md", await FindAsync("documents/alpha"));
    }

    [Fact]
    public async Task A_copy_has_the_title_too()
    {
        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "copy", "docs", "readme.md"));

        Assert.Equal("/docs/readme.md", await FindAsync("docs/readm"));
    }

    [Fact]
    public async Task A_moved_file_takes_its_title_along()
    {
        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "move", "docs/nested", "readme.md"));

        Assert.Equal("/docs/nested/readme.md", await FindAsync("docs/nested/readm"));
        Assert.Null(await FindAsync("/readm"));
    }
}
