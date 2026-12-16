using System.Net;

namespace Notes.Tests.Integration.Markdown;

/// <summary>A text that isn't saved, rendered for the preview opened from the editor (<c>POST ?render</c>).</summary>
public sealed class RenderUnsavedTests(NotesAppFactory app) : IntegrationTest(app)
{
    [Fact]
    public async Task The_text_is_rendered_as_the_page_of_the_file_has_it_and_nothing_is_saved()
    {
        string before = Tree.Snapshot();

        HttpResponseMessage response = await Client.PostAsync(Users.Alice, "/docs/a.md?render", "# Not saved\n\n<script>alert(1)</script>");

        await AssertStatus(HttpStatusCode.OK, response);
        string html = await BodyOf(response);
        Assert.Contains("Not saved</h1>", html);
        Assert.Contains("<!--block-->", html);
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("<html", html);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Equal(before, Tree.Snapshot());
    }

    [Fact]
    public async Task Only_for_who_may_write_the_file()
        => await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Anonymous, "/docs/a.md?render", "# Text"));

    [Theory]
    [InlineData("/docs?render")]
    [InlineData("/docs/missing.md?render")]
    [InlineData("/docs/plain.txt?render")]
    public async Task Only_for_a_markdown_file(string address)
    {
        _ = Tree.File("docs/plain.txt", "text");
        await AssertStatus(HttpStatusCode.NotFound, await Client.PostAsync(Users.Alice, address, "# Text"));
    }
}
