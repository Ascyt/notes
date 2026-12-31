using System.Net;

namespace Notes.Tests.Integration.Requests;

/// <summary>
/// The parts of the pages that are fetched on their own (<c>?fragment=</c>: the dialogs, "Recently opened"): who gets which, at which address.
/// </summary>
public sealed class FragmentTests(NotesAppFactory app) : IntegrationTest(app)
{
    /// <summary>The dialogs that are the same on every page are answered wherever the user is, also where there is no entry to see.</summary>
    [Theory]
    [InlineData("/")]
    [InlineData("/docs/a.md")]
    [InlineData("/not-there")]
    [InlineData("/_/About")]
    public async Task A_dialog_of_the_app_is_answered_at_any_address_without_the_page(string address)
    {
        HttpResponseMessage response = await Client.GetAsync(Users.Alice, address + "?fragment=open-tabs");

        await AssertStatus(HttpStatusCode.OK, response);
        string body = await BodyOf(response);
        Assert.Contains("id=\"open-tabs-modal\"", body);
        Assert.DoesNotContain("<html", body);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Theory]
    [InlineData("open-tabs", "/")]
    [InlineData("operations", "/")]
    [InlineData("upload-resume", "/")]
    [InlineData("selection-delete", "/docs")]
    [InlineData("upload", "/docs")]
    [InlineData("create-other", "/docs")]
    [InlineData("archive", "/docs")]
    [InlineData("insert-media", "/docs/a.md")]
    [InlineData("recently-opened", "/docs")]
    [InlineData("kill-switch", "/")]
    [InlineData("nothing-like-it", "/")]
    public async Task What_needs_an_account_is_not_there_for_anyone_else(string name, string address)
        => Assert.NotEqual(HttpStatusCode.OK, (await Client.GetAsync(Users.Anonymous, $"{address}?fragment={name}")).StatusCode);

    /// <summary>What can be written in a JSON is fetched once its list is opened: the page has only the heading.</summary>
    [Theory]
    [InlineData("/docs?config", "config-directory", "gitignore")]
    [InlineData("/docs/a.md?config", "config-file", "options")]
    [InlineData("/docs?perms", "perms-directory", "perms")]
    [InlineData("/docs/a.md?perms", "perms-file", "perms")]
    [InlineData("/docs?keywords", "keywords-directory", "includeFrom")]
    [InlineData("/docs/a.md?keywords", "keywords-file", "keywords")]
    [InlineData("/docs?fragment=keywords", "keywords-part-keywords", "inherit")]
    [InlineData("/docs?fragment=keywords", "keywords-part-default", "namePrefix")]
    [InlineData("/docs?fragment=keywords", "keywords-part-includeFrom", "path")]
    [InlineData("/docs?listdef", "listdef", "fields")]
    [InlineData("/docs?preferences", "options-directory", "redirects")]
    [InlineData("/docs/a.md?preferences", "options-file", "title")]
    [InlineData("/docs?preferences", "options-local", "theme")]
    [InlineData("/_/Account?preferences", "preferences", "profile")]
    public async Task What_can_be_written_in_a_JSON_is_not_in_the_page_but_fetched(string page, string name, string property)
    {
        string body = await BodyOf(await Client.GetAsync(Users.Admin, page));
        string address = "?fragment=json-description&of=" + name;
        Assert.Contains($"hx-get=\"{address}\"", body);
        Assert.DoesNotContain("data-property=", body);

        string list = await BodyOf(await Client.GetAsync(Users.Admin, page.Split('?')[0] + address));
        Assert.StartsWith("<ul", list.TrimStart());
        Assert.Contains($"data-property=\"{property}\"", list);
    }

    /// <summary>It is documentation, and tells nothing of the entry: also who isn't logged in has local preferences to write.</summary>
    [Fact]
    public async Task What_can_be_written_in_a_JSON_is_told_everyone_at_any_address()
    {
        string expected = await BodyOf(await Client.GetAsync(Users.Admin, "/?fragment=json-description&of=options-local"));
        foreach (string address in new[] { "/", "/not-there" })
        {
            HttpResponseMessage response = await Client.GetAsync(Users.Anonymous, address + "?fragment=json-description&of=options-local");
            await AssertStatus(HttpStatusCode.OK, response);
            Assert.Equal(expected, await BodyOf(response));
        }
        foreach (string query in new[] { "", "&of=", "&of=nothing-like-it", "&of=listdef&of=listdef" })
            await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Admin, "/?fragment=json-description" + query));
    }

    [Fact]
    public async Task The_kill_switch_asks_only_admins()
    {
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/?fragment=kill-switch"));
        Assert.Contains("id=\"kill-switch-modal\"", await BodyOf(await Client.GetAsync(Users.Admin, "/?fragment=kill-switch")));
    }

    [Fact]
    public async Task Uploading_and_inserting_are_only_for_who_may_change_the_entry()
    {
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs?fragment=upload"));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs/a.md?fragment=insert-media"));

        Assert.NotEqual(HttpStatusCode.OK, (await Client.GetAsync(Users.Bob, "/docs?fragment=upload")).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await Client.GetAsync(Users.Bob, "/docs/a.md?fragment=insert-media")).StatusCode);
        // Nor of what it isn't about
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/docs/a.md?fragment=upload"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/docs?fragment=insert-media"));
    }

    [Fact]
    public async Task Creating_something_else_is_offered_in_every_directory_that_can_be_opened_as_it_is_now()
    {
        // Bob may change nothing: only a redirect for himself is left
        string readOnly = await BodyOf(await Client.GetAsync(Users.Bob, "/docs?fragment=create-other"));
        Assert.Contains("id=\"create-other-modal\"", readOnly);
        Assert.Contains("id=\"create-redirect-only-for-me-reason\"", readOnly);
        Assert.Matches("data-disabled-reason=\"[^\"]", readOnly);

        string admin = await BodyOf(await Client.GetAsync(Users.Admin, "/docs?fragment=create-other"));
        Assert.DoesNotContain("id=\"create-redirect-only-for-me-reason\"", admin);
        Assert.DoesNotMatch("data-disabled-reason=\"[^\"]", admin); // (an empty one is none)

        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/docs/a.md?fragment=create-other"));
        Assert.NotEqual(HttpStatusCode.OK, (await Client.GetAsync(Users.Alice, "/vault?fragment=create-other")).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await Client.GetAsync(Users.Admin, "/docs?fragment=create-other&before=2020-01-01T00:00:00Z")).StatusCode);
    }

    [Fact]
    public async Task The_help_of_the_editor_has_only_what_that_editor_can_do_with_the_file()
    {
        string code = WebUtility.HtmlDecode(await BodyOf(await Client.GetAsync(Users.Alice, "/docs/a.md?fragment=editor-help&editor=code")));
        Assert.Contains("Ctrl+Z<", code);
        Assert.Contains("Ctrl+G<", code);

        string simple = WebUtility.HtmlDecode(await BodyOf(await Client.GetAsync(Users.Alice, "/docs/a.md?fragment=editor-help&editor=simple")));
        Assert.Contains("Ctrl+Z<", simple);
        Assert.DoesNotContain("Ctrl+G<", simple);

        // What can be written into a Markdown file is in both, with every name after a $
        foreach (string help in new[] { code, simple })
            foreach (string variable in Notes.Features.Markdown.References.ReferenceVariables.All)
                Assert.Contains("@johndoe$" + variable + "<", help);
        _ = Tree.File("docs/data.json", "{}");
        Assert.DoesNotContain("@johndoe", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/data.json?fragment=editor-help&editor=code")));

        // Bob may only read it
        string readOnly = WebUtility.HtmlDecode(await BodyOf(await Client.GetAsync(Users.Bob, "/docs/a.md?fragment=editor-help&editor=code")));
        Assert.DoesNotContain("Ctrl+Z<", readOnly);
        Assert.Contains("Ctrl+G<", readOnly);

        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/docs?fragment=editor-help"));
        Assert.NotEqual(HttpStatusCode.OK, (await Client.GetAsync(Users.Alice, "/vault/secret.md?fragment=editor-help")).StatusCode);
    }

    [Fact]
    public async Task A_fragment_of_an_entry_the_user_may_not_open_is_answered_like_its_page()
        => await AssertStatus((await Client.GetAsync(Users.Alice, "/vault")).StatusCode, await Client.GetAsync(Users.Alice, "/vault?fragment=archive"));
}
