using System.Net;
using System.Text.Json;
using Notes.Features.Markdown;
using Notes.Features.Markdown.Preview.Live;

namespace Notes.Tests.Integration.Live;

/// <summary>
/// The live preview (LivePreviews): a page that shows the preview of a markdown file is sent the blocks that changed, when the file is saved
/// and while it is edited live. Each test has an app of its own (its clock is moved).
/// </summary>
public sealed class LivePreviewTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    private const string File = "docs/a.md";
    private readonly List<LiveClient> _pages = [];

    public async ValueTask DisposeAsync()
    {
        foreach (LiveClient page in _pages)
            await page.DisposeAsync();
        await App.DisposeAsync();
    }

    private async Task<LiveClient> PageAsync(TestUser user, string entry = File)
    {
        LiveClient page = await LiveClient.ConnectAsync(App, user, [LivePreviews.MessageName], Cancellation, entryPath: entry);
        _pages.Add(page);
        return page;
    }

    private static Task<JsonElement> WatchAsync(LiveClient page, string text)
        => page.InvokeAsync("WatchPreview", [VersionOf(text)], Cancellation);

    /// <summary>The version of the preview of the text, as the page has it.</summary>
    private static uint VersionOf(string text) => MarkdownRenderer.Render(text, "localhost").Version;

    private static bool Ok(JsonElement answer) => answer.GetProperty("ok").GetBoolean();

    private Task<HttpResponseMessage> SaveAsync(string contents)
        => Client.SendAsync(Users.Alice, HttpMethod.Post, "/" + File, new StringContent(contents, System.Text.Encoding.UTF8, "text/plain"));

    [Fact]
    public async Task A_page_with_the_text_as_it_is_gets_nothing_and_one_with_another_gets_all_of_it()
    {
        _ = Tree.File(File, "one\r\n\r\ntwo");
        LiveClient page = await PageAsync(Users.Alice);

        JsonElement current = await WatchAsync(page, "one\n\ntwo");
        Assert.True(Ok(current));
        Assert.False(current.TryGetProperty("blocks", out _));

        JsonElement outdated = await WatchAsync(page, "one");
        Assert.Equal(2, outdated.GetProperty("blocks").GetArrayLength());
        Assert.Equal(VersionOf("one\n\ntwo"), outdated.GetProperty("version").GetUInt32());
    }

    [Fact]
    public async Task A_save_sends_only_the_blocks_that_changed()
    {
        _ = Tree.File(File, "one\n\ntwo\n\nthree");
        LiveClient page = await PageAsync(Users.Alice);
        Assert.True(Ok(await WatchAsync(page, "one\n\ntwo\n\nthree")));

        await AssertStatus(HttpStatusCode.OK, await SaveAsync("one\n\ntwo!\n\nthree"));

        JsonElement change = await page.WaitForAsync(LivePreviews.MessageName, _ => true, Cancellation);
        Assert.Equal(1, change.GetProperty("from").GetInt32());
        Assert.Equal(1, change.GetProperty("remove").GetInt32());
        Assert.Contains("two!", Assert.Single(change.GetProperty("insert").EnumerateArray()).GetString());
        Assert.Equal(VersionOf("one\n\ntwo!\n\nthree"), change.GetProperty("version").GetUInt32());
    }

    [Fact]
    public async Task Live_edits_are_sent_at_most_every_little_while()
    {
        _ = Tree.File(File, "one");
        LiveClient editor = await LiveClient.ConnectAsync(App, Users.Carol, [], Cancellation, entryPath: File);
        _pages.Add(editor);
        LiveClient page = await PageAsync(Users.Alice);
        Assert.True(Ok(await WatchAsync(page, "one")));
        Assert.True(Ok(await editor.InvokeAsync("JoinDocument", [null], Cancellation)));

        // The first at once, the next once the time has passed
        Assert.True(Ok(await editor.InvokeAsync("EditDocument", [1L, 0, new object[] { 3, "!" }], Cancellation)));
        _ = await page.WaitForAsync(LivePreviews.MessageName, change => Inserted(change).Contains("one!"), Cancellation);
        Assert.True(Ok(await editor.InvokeAsync("EditDocument", [2L, 1, new object[] { 4, "?" }], Cancellation)));
        await Task.Delay(200, Cancellation);
        Assert.Single(page.AllOf(LivePreviews.MessageName));

        _ = await page.WaitForAsync(LivePreviews.MessageName, change => Inserted(change).Contains("one!?"), Cancellation,
            () => App.Time.Advance(LivePreviews.UpdateEvery));
    }

    private static string Inserted(JsonElement change) => string.Concat(change.GetProperty("insert").EnumerateArray().Select(html => html.GetString()));

    [Fact]
    public async Task Only_who_may_read_the_file_watches_its_preview_and_only_a_markdown_file()
    {
        _ = Tree.File("private/a.md", "secret");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/private?perms",
            Cfg.PermsText(Cfg.Perms(inherit: false, rwAllow: ["u:carol"]))));
        _ = Tree.File("docs/b.txt", "text");

        Assert.False(Ok(await WatchAsync(await PageAsync(Users.Alice, "private/a.md"), "secret")));
        Assert.True(Ok(await WatchAsync(await PageAsync(Users.Carol, "private/a.md"), "secret")));
        Assert.False(Ok(await WatchAsync(await PageAsync(Users.Alice, "docs/b.txt"), "text")));
    }
}
