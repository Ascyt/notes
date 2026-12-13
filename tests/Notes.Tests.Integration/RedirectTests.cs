using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Notes.Tests.Integration;

/// <summary>
/// Redirects (docs/preferences/redirects.md): how an address is followed, what the browser gets, who they count for, the listing, and the
/// names they keep new entries and keywords from taking.
/// </summary>
public sealed class RedirectTests(NotesAppFactory app) : IntegrationTest(app)
{
    /// <summary>Gives the configuration of the directory (of BaseTree, or a new one) these redirects in its <c>options</c>.</summary>
    private void Redirect(string directory, string redirects)
    {
        JsonObject config = JsonNode.Parse(Tree.ReadConfig(directory) ?? Cfg.Folder(Cfg.Perms()))!.AsObject();
        config["options"] = new JsonObject { ["redirects"] = JsonNode.Parse(redirects) };
        Tree.Config(directory, config.ToJsonString());
    }

    /// <summary>Where the page says the address bar has to show (_RedirectNotice), or null where no redirect led to it.</summary>
    private static string? NoticeAddressOf(string html)
        => Regex.Match(html, "id=\"redirect-notice\" hidden data-address=\"([^\"]*)\"") is { Success: true } match
            ? WebUtility.HtmlDecode(match.Groups[1].Value)
            : null;

    [Fact]
    public async Task A_page_is_answered_at_once_as_the_target_with_what_is_left_of_the_address()
    {
        Redirect("", """{ "cats": "/docs" }""");

        HttpResponseMessage response = await Client.GetAsync(Users.Alice, "/cats/nested/b.md?edit");
        string page = await BodyOf(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("/docs/nested/b.md?edit", NoticeAddressOf(page));
        Assert.Contains("Redirected from /cats/nested/b.md", page);
        Assert.Contains("b.md", PageTitleTests.TitleIn(page));
    }

    [Fact]
    public async Task Anything_but_a_page_is_sent_on_with_a_302_and_its_query()
    {
        Redirect("", """{ "cats": "/docs" }""");

        HttpResponseMessage raw = await Client.GetAsync(Users.Alice, "/cats/a.md?raw");

        Assert.Equal(HttpStatusCode.Found, raw.StatusCode);
        Assert.Equal("/docs/a.md?raw", raw.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Another_site_gets_what_is_left_of_the_path_before_its_query_and_never_the_query_of_the_address()
    {
        Redirect("", """{ "manual": "https://example.com/manual?lang=en", "mail": "mailto:someone@example.com" }""");

        HttpResponseMessage itself = await Client.GetAsync(Users.Anonymous, "/manual");
        HttpResponseMessage deeper = await Client.GetAsync(Users.Anonymous, "/manual/install?edit");
        HttpResponseMessage mail = await Client.GetAsync(Users.Anonymous, "/mail");
        HttpResponseMessage afterMail = await Client.GetAsync(Users.Anonymous, "/mail/more");

        Assert.Equal("https://example.com/manual?lang=en", itself.Headers.Location?.ToString());
        Assert.Equal("https://example.com/manual/install?lang=en", deeper.Headers.Location?.ToString());
        Assert.Equal("mailto:someone@example.com", mail.Headers.Location?.ToString());
        Assert.Equal(HttpStatusCode.NotFound, afterMail.StatusCode);
    }

    [Fact]
    public async Task Redirects_chain_from_one_name_to_the_next_but_never_at_the_same_name()
    {
        Redirect("", """{ "d": "/docs", "straight": "/docs/n" }""");
        Redirect("docs", """{ "n": "nested" }""");

        string chained = await BodyOf(await Client.GetAsync(Users.Alice, "/d/n/b.md"));
        HttpResponseMessage notAgain = await Client.GetAsync(Users.Alice, "/straight");

        Assert.Equal("/docs/nested/b.md", NoticeAddressOf(chained));
        // The target /docs/n isn't followed again: there is nothing at it
        Assert.Equal(HttpStatusCode.NotFound, notAgain.StatusCode);
        Assert.Equal("/docs/n", NoticeAddressOf(await BodyOf(notAgain)));
    }

    [Fact]
    public async Task A_redirect_counts_before_permissions_and_the_target_is_answered_by_its_own()
    {
        // In the vault, which alice may not read; to the vault, which anonymous users don't know of
        Redirect("vault", """{ "out": "/docs" }""");
        Redirect("", """{ "secret": "/vault/secret.md" }""");

        HttpResponseMessage out_ = await Client.GetAsync(Users.Alice, "/vault/out");
        HttpResponseMessage anonymous = await Client.GetAsync(Users.Anonymous, "/secret");
        HttpResponseMessage carol = await Client.GetAsync(Users.Carol, "/secret");

        Assert.Equal(HttpStatusCode.OK, out_.StatusCode);
        Assert.Equal("/docs", NoticeAddressOf(await BodyOf(out_)));
        Assert.Equal(HttpStatusCode.NotFound, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.OK, carol.StatusCode);
    }

    [Fact]
    public async Task A_users_own_redirects_count_for_them_alone()
    {
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/?preferences", """{ "redirects": { "mine": "/team" } }"""));

        HttpResponseMessage alices = await Client.GetAsync(Users.Alice, "/mine");
        HttpResponseMessage carols = await Client.GetAsync(Users.Carol, "/mine");

        Assert.Equal("/team", NoticeAddressOf(await BodyOf(alices)));
        Assert.Equal(HttpStatusCode.NotFound, carols.StatusCode);
        Assert.Null(NoticeAddressOf(await BodyOf(carols)));
    }

    [Fact]
    public async Task A_POST_is_answered_as_its_own_address()
    {
        Redirect("", """{ "cats": "/docs" }""");

        HttpResponseMessage created = await Client.PostAsync(Users.Alice, "/cats?create=file");

        Assert.Equal(HttpStatusCode.NotFound, created.StatusCode);
        Assert.Single(Directory.GetFiles(Tree.Physical("docs")), file => !file.EndsWith(".json"));
    }

    [Fact]
    public async Task Listed_redirects_are_listed_last_with_links_to_their_targets()
    {
        Redirect("docs", """
            {
              "video": { "to": "https://example.com/v", "listed": true },
              "Up": { "to": "../team", "listed": true },
              "quiet": "/team"
            }
            """);

        string listing = await BodyOf(await Client.GetAsync(Users.Alice, "/docs"));
        string group = Regex.Match(listing, "<table id=\"redirects-group\".*?</table>", RegexOptions.Singleline).Value;

        Assert.Contains("href=\"/team\" title=\"Leads to /team\">Up</a>", group);
        Assert.Contains("href=\"https://example.com/v\" title=\"Leads to https://example.com/v\" target=\"_blank\" rel=\"noopener noreferrer\">video</a>",
            group);
        Assert.True(group.IndexOf(">Up<", StringComparison.Ordinal) < group.IndexOf(">video<", StringComparison.Ordinal));
        Assert.DoesNotContain("quiet", group);
        Assert.True(listing.IndexOf("files-group", StringComparison.Ordinal) < listing.IndexOf("redirects-group", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_new_entry_can_not_take_the_name_of_a_keyword()
    {
        Redirect("docs", """{ "taken.md": "/team" }""");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs?preferences", """{ "newFileName": "taken.md" }"""));

        HttpResponseMessage renamed = await Client.PostAsync(Users.Alice, "/docs/a.md?rename=taken.md");
        HttpResponseMessage created = await Client.PostAsync(Users.Alice, "/docs?create=file");

        Assert.Equal(HttpStatusCode.BadRequest, renamed.StatusCode);
        Assert.Contains("redirect", await BodyOf(renamed));
        Assert.Equal(HttpStatusCode.BadRequest, created.StatusCode);
        Assert.True(File.Exists(Tree.Physical("docs/a.md")));
    }

    [Fact]
    public async Task Saving_refuses_a_keyword_that_names_an_entry_and_a_target_above_the_root()
    {
        HttpResponseMessage namesEntry = await Client.PostAsync(Users.Alice, "/docs?preferences", """{ "redirects": { "A.md": "/team" } }""");
        HttpResponseMessage aboveRoot = await Client.PostAsync(Users.Alice, "/docs?preferences", """{ "redirects": { "up": "../../x" } }""");
        JsonObject config = JsonNode.Parse(Cfg.Folder(Cfg.Perms()))!.AsObject();
        config["options"] = JsonNode.Parse("""{ "redirects": { "nested": "/team" } }""");
        HttpResponseMessage configured = await Client.PostAsync(Users.Admin, "/docs?config", config.ToJsonString());

        Assert.Equal(HttpStatusCode.BadRequest, namesEntry.StatusCode);
        Assert.Contains("redirects.A.md", await BodyOf(namesEntry));
        Assert.Equal(HttpStatusCode.BadRequest, aboveRoot.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, configured.StatusCode);
        Assert.Contains("options.redirects.nested", await BodyOf(configured));
    }
}
