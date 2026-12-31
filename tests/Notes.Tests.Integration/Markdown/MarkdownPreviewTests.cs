using System.Net;
using System.Text.RegularExpressions;

namespace Notes.Tests.Integration.Markdown;

/// <summary>
/// Markdown files are shown rendered, and edited when asked for (<c>?edit</c>) by someone who may change them; anyone else gets the source
/// read-only there.
/// </summary>
public sealed class MarkdownPreviewTests(NotesAppFactory app) : IntegrationTest(app)
{
    [Fact]
    public async Task A_markdown_file_opens_as_the_rendered_preview_with_a_way_to_edit()
    {
        _ = Tree.File("docs/note.md", "# Title\n\nSome **bold** text.");

        string body = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/note.md"));

        Assert.Matches("<h1 id=\"user-content-title\"[^>]*>Title</h1>", body);
        Assert.Contains("<strong>bold</strong>", body);
        Assert.DoesNotContain("id=\"editor\"", body);
        Assert.DoesNotContain("id=\"save-button\"", body);
        Assert.DoesNotContain("id=\"preview-button\"", body);
        Assert.Matches(@"<a id=""edit-button"" href=""\?edit""[^>]* key=""e""", body);
        Assert.DoesNotContain("id=\"view-source-button\"", body);
        // ...and one that edits where a part of the text is written
        Assert.Contains("id=\"edit-here-button\"", body);
        Assert.DoesNotContain("id=\"view-source-here-button\"", body);
        Assert.Matches("<h1 [^>]*data-source-line=\"1\"", body);
    }

    [Fact]
    public async Task How_it_is_printed_is_only_on_the_page_of_a_file_and_its_other_styles_on_every_page()
    {
        // (The static assets are served under a name with their fingerprint in it)
        string preview = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/a.md"));
        Match link = Regex.Match(preview, @"<link rel=""stylesheet"" href=""(/_content/Notes/Features/Markdown/Preview/markdown\.[^""]*css)""");
        Assert.True(link.Success, "the preview links the stylesheet");
        Assert.Matches(@"Preview/markdown-print[^""]*\.css", preview);
        foreach (string other in new[] { "/docs/a.md?edit", "/docs" })
        {
            // (The cards of entries need them, but printing leaves out all that isn't a rendered file)
            string page = await BodyOf(await Client.GetAsync(Users.Alice, other));
            Assert.Contains(link.Groups[1].Value, page);
            Assert.DoesNotContain("Preview/markdown-print", page);
        }

        HttpResponseMessage css = await Client.GetAsync(Users.Alice, link.Groups[1].Value);
        await AssertStatus(HttpStatusCode.OK, css);
        Assert.Contains(".markdown-body", await BodyOf(css));
        string site = Regex.Match(preview, @"href=""(/_content/Notes/Pages/Shared/AppLayout/site[^""]*\.css)""").Groups[1].Value;
        Assert.DoesNotContain(".markdown-body", await BodyOf(await Client.GetAsync(Users.Alice, site)));
    }

    [Fact]
    public async Task The_editor_of_a_markdown_file_is_at_edit_and_leads_back_to_the_preview()
    {
        string body = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/a.md?edit"));

        Assert.Contains("id=\"editor\"", body);
        Assert.Contains("id=\"save-button\"", body);
        Assert.Contains("\"canWrite\":true", body);
        Assert.Matches(@"<a id=""preview-button"" href=""\?""[^>]* key=""e""", body);
        Assert.DoesNotContain("id=\"edit-button\"", body);
        Assert.DoesNotContain("id=\"markdown-preview\"", body);
    }

    [Fact]
    public async Task Whoever_may_not_change_a_markdown_file_gets_the_preview_with_ways_to_its_source_instead_of_to_edit()
    {
        // Bob may read docs but not write, mixed/view.md is read-only for alice's team
        foreach ((TestUser user, string path) in new[] { (Users.Bob, "/docs/a.md"), (Users.Alice, "/mixed/view.md") })
        {
            string body = await BodyOf(await Client.GetAsync(user, path));

            Assert.Contains("id=\"markdown-preview\"", body);
            Assert.DoesNotContain("id=\"editor\"", body);
            Assert.DoesNotContain("id=\"save-button\"", body);
            Assert.DoesNotContain("id=\"edit-button\"", body);
            Assert.DoesNotContain("id=\"edit-here-button\"", body);
            Assert.Matches(@"<a id=""view-source-button"" href=""\?edit""[^>]* key=""e""", body);
            Assert.Contains("id=\"view-source-here-button\"", body);
            Assert.Matches("<script src=\"[^\"]*markdown-edit-here", body);
        }
    }

    [Fact]
    public async Task Whoever_may_not_change_a_markdown_file_gets_its_source_read_only_at_edit()
    {
        foreach ((TestUser user, string path) in new[] { (Users.Bob, "/docs/a.md"), (Users.Alice, "/mixed/view.md") })
        {
            string body = await BodyOf(await Client.GetAsync(user, path + "?edit"));

            Assert.Contains("id=\"editor\"", body);
            Assert.Contains("\"canWrite\":false", body);
            Assert.DoesNotContain("id=\"markdown-preview\"", body);
            Assert.Matches(@"<a id=""preview-button"" href=""\?""[^>]* key=""e""", body);
        }
    }

    [Fact]
    public async Task Other_text_files_only_have_the_editor()
    {
        _ = Tree.File("docs/data.json", "{ \"a\": 1 }");
        _ = Tree.File("docs/plain.txt", "# not markdown");

        foreach (string path in new[] { "/docs/data.json", "/docs/plain.txt" })
        {
            foreach (string query in new[] { "", "?edit" })
            {
                string body = await BodyOf(await Client.GetAsync(Users.Alice, path + query));

                Assert.Contains("id=\"editor\"", body);
                Assert.DoesNotContain("markdown-body", body);
                Assert.DoesNotContain("id=\"edit-button\"", body);
                Assert.DoesNotContain("id=\"edit-here-button\"", body);
                Assert.DoesNotContain("id=\"view-source-button\"", body);
                Assert.DoesNotMatch("<script src=\"[^\"]*markdown-edit-here", body);
                Assert.DoesNotContain("id=\"preview-button\"", body);
            }
        }
    }

    [Fact]
    public async Task Html_in_markdown_is_shown_as_text_and_links_that_run_code_lead_nowhere()
    {
        _ = Tree.File("docs/evil.md", string.Join("\n\n",
            "<script>window.pwned = 1</script>",
            "<img src=x onerror=alert(1)>",
            "[click](javascript:alert(1)) and [tab](java\tscript:alert(1)) and [data](data:text/html,<script>alert(1)</script>)",
            "<javascript:alert(1)>",
            "![pic](javascript:alert(1))",
            "# Heading {onmouseover=alert(1) .modal #editor}"));

        string body = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/evil.md"));

        Assert.DoesNotContain("<script>window.pwned", body);
        Assert.DoesNotContain("<img src=x", body);
        // Nothing is linked to or loaded from them (what is left of them is shown as text), and the attributes did not make it
        string article = body[body.IndexOf("<article", StringComparison.Ordinal)..body.IndexOf("</article>", StringComparison.Ordinal)];
        Assert.DoesNotMatch(@"(href|src)=""[^""]", article);
        Assert.DoesNotContain("<h1 onmouseover", article);
        Assert.DoesNotContain("class=\"modal\"", article);
        Assert.DoesNotContain("id=\"editor\"", body);
    }

    [Fact]
    public async Task An_empty_markdown_file_says_so()
    {
        _ = Tree.File("docs/empty.md", "");

        string body = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/empty.md"));

        Assert.DoesNotContain("hidden", System.Text.RegularExpressions.Regex.Match(body, "<p id=\"empty-file\"[^>]*>").Value);
        // (A file with text has it too, hidden, for the live preview to show once the text is gone)
        _ = Tree.File("docs/full.md", "text");
        Assert.Contains("hidden", System.Text.RegularExpressions.Regex.Match(await BodyOf(await Client.GetAsync(Users.Alice, "/docs/full.md")),
            "<p id=\"empty-file\"[^>]*>").Value);
    }

    [Fact]
    public async Task Markdown_that_can_not_be_read_is_not_rendered()
    {
        await AssertStatus(HttpStatusCode.Forbidden, await Client.GetAsync(Users.Alice, "/mixed/locked.md"));
        await AssertStatus(HttpStatusCode.Forbidden, await Client.GetAsync(Users.Alice, "/mixed/locked.md?edit"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/vault/secret.md?edit"));
    }
}
