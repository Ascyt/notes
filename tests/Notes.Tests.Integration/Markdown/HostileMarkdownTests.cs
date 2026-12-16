using System.Net;
using Notes.Features.Markdown.Titles;
using Microsoft.Extensions.DependencyInjection;

namespace Notes.Tests.Integration.Markdown;

/// <summary>A markdown file whose text the parser can't take: it is a file like any other, and nothing else suffers from it.</summary>
public sealed class HostileMarkdownTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    private static readonly string TooDeep = string.Concat(Enumerable.Repeat("> ", 300)) + "a";

    public async ValueTask DisposeAsync() => await App.DisposeAsync();

    [Fact]
    public async Task It_can_be_saved_opened_and_repaired()
    {
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(TooDeep));
        Assert.Equal(TooDeep, Tree.Read("docs/a.md"));

        HttpResponseMessage page = await Client.GetAsync(Users.Alice, "/docs/a.md");
        await AssertStatus(HttpStatusCode.OK, page);
        Assert.Contains("data-shown-as-source=\"not-renderable\"", await BodyOf(page));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs/a.md?edit"));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs"));

        await AssertStatus(HttpStatusCode.OK, await SaveAsync("# Repaired"));
        Assert.DoesNotContain("data-shown-as-source", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/a.md")));
    }

    [Fact]
    public void The_walk_that_the_app_starts_with_goes_on_past_it()
    {
        Tree.File("docs/a.md", TooDeep);
        Tree.File("docs/after.md", "# After");
        MarkdownTitleIndex titles = App.Services.GetRequiredService<MarkdownTitleIndex>();

        titles.WalkAll();

        Assert.Null(titles.TitleOf(Tree.Physical("docs/a.md")));
        Assert.Equal("After", titles.TitleOf(Tree.Physical("docs/after.md")));
    }

    private async Task<HttpResponseMessage> SaveAsync(string contents)
        => await Client.SendAsync(Users.Alice, HttpMethod.Post, "/docs/a.md", new StringContent(contents, System.Text.Encoding.UTF8, "text/plain"));
}
