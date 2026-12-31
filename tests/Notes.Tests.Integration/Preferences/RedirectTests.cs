using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Notes.Tests.Integration.Entries;

namespace Notes.Tests.Integration.Preferences;

/// <summary>
/// Redirects (docs/preferences/redirects.md): how an address is followed, what the browser gets, who they count for, the listing, and the
/// names they keep new entries and short names from taking.
/// </summary>
public sealed class RedirectTests(NotesAppFactory app) : IntegrationTest(app)
{
    /// <summary>Gives the configuration of the directory (of BaseTree, or a new one) these redirects in its <c>options</c>.</summary>
    private void Redirect(string directory, string redirects)
    {
        JsonObject config = JsonNode.Parse(Tree.ReadConfig(directory) ?? Cfg.Folder())!.AsObject();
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

    [Theory]
    // The query of the target, after what is left of the address
    [InlineData("/d", "/docs?zoom=120&theme=dark")]
    [InlineData("/d/a.md", "/docs/a.md?zoom=120&theme=dark")]
    // With that of the address, whose parameters count
    [InlineData("/d/a.md?edit&ZOOM=150", "/docs/a.md?theme=dark&edit&ZOOM=150")]
    // With that of a later redirect, whose parameters count over those of the one before
    [InlineData("/d/n", "/docs/nested?theme=dark&zoom=80")]
    [InlineData("/d/n?theme=light", "/docs/nested?zoom=80&theme=light")]
    [InlineData("/unicode", "/docs/a.md?x=%C3%BC")]
    public async Task The_query_of_a_target_counts_as_if_the_address_had_it(string opened, string answered)
    {
        Redirect("", """{ "d": "/docs?zoom=120&theme=dark", "unicode": "/docs/a.md?x=ü" }""");
        Redirect("docs", """{ "n": "nested?zoom=80" }""");

        HttpResponseMessage response = await Client.GetAsync(Users.Alice, opened);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(answered, NoticeAddressOf(await BodyOf(response)));
    }

    [Fact]
    public async Task A_target_opens_what_its_query_asks_for_with_the_checks_of_its_address()
    {
        Redirect("", """
            {
              "editing": "/docs/a.md?edit", "configuring": "/docs?config", "all": "/docs?showUnlisted", "source": "/docs/a.md?raw",
              "twice": "/docs?x=1&x=2", "self": "/self?raw"
            }
            """);

        Assert.Contains("Editing: ", PageTitleTests.TitleIn(await BodyOf(await Client.GetAsync(Users.Alice, "/editing"))));
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync(Users.Admin, "/configuring")).StatusCode);
        Assert.Equal((await Client.GetAsync(Users.Alice, "/docs?config")).StatusCode, (await Client.GetAsync(Users.Alice, "/configuring")).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await Client.GetAsync(Users.Alice, "/configuring")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync(Users.Admin, "/all")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client.GetAsync(Users.Alice, "/all")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync(Users.Alice, "/twice")).StatusCode);

        // No page: sent on, and answered (not sent on for ever) where it leads to its own name
        Assert.Equal("/docs/a.md?raw", (await Client.GetAsync(Users.Alice, "/source")).Headers.Location?.ToString());
        Assert.Equal("/self?raw", (await Client.GetAsync(Users.Alice, "/self")).Headers.Location?.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync(Users.Alice, "/self?raw")).StatusCode);
    }

    [Fact]
    public async Task A_listed_redirect_links_to_its_target_with_the_query()
    {
        Redirect("docs", """{ "plan": { "to": "a.md?edit&zoom=150", "listed": true } }""");

        string listing = await BodyOf(await Client.GetAsync(Users.Alice, "/docs"));

        Assert.Contains("href=\"/docs/a.md?edit&amp;zoom=150\" title=\"Leads to /docs/a.md?edit&amp;zoom=150\"", listing);
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["options"] = JsonNode.Parse("""{ "redirects": { "plan": "../../x?edit" } }""");
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PostAsync(Users.Admin, "/docs?config", config.ToJsonString())).StatusCode);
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

        Assert.Contains("href=\"/team\" title=\"Leads to /team\" data-peek=\"hold\" data-card=\"true\">Up</a>", group);
        Assert.Contains("href=\"https://example.com/v\" title=\"Leads to https://example.com/v\" target=\"_blank\" rel=\"noopener noreferrer\">video</a>",
            group);
        Assert.True(group.IndexOf(">Up<", StringComparison.Ordinal) < group.IndexOf(">video<", StringComparison.Ordinal));
        Assert.DoesNotContain("quiet", group);
        Assert.True(listing.IndexOf("files-group", StringComparison.Ordinal) < listing.IndexOf("redirects-group", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_listed_redirect_with_a_title_is_shown_by_it_with_its_short_name_at_hand()
    {
        Redirect("docs", """
            {
              "video": { "to": "https://example.com/v", "title": "A <b>film</b>", "listed": true },
              "a": { "to": "/team", "title": "Zebra", "listed": true },
              "quiet": { "to": "/team", "title": "Not listed" }
            }
            """);

        string listing = await BodyOf(await Client.GetAsync(Users.Alice, "/docs"));
        string group = Regex.Match(listing, "<table id=\"redirects-group\".*?</table>", RegexOptions.Singleline).Value;

        Assert.Matches("title=\"a leads to /team\" data-peek=\"hold\" data-card=\"true\"\\s+key-held-text=\"a\">Zebra</a>", group);
        Assert.Contains("rel=\"noopener noreferrer\" key-held-text=\"video\">A &lt;b&gt;film&lt;/b&gt;</a>", group);
        // In the order of the short names
        Assert.True(group.IndexOf("Zebra", StringComparison.Ordinal) < group.IndexOf("film", StringComparison.Ordinal));
        Assert.DoesNotContain("Not listed", listing);
        // Admins see it in what applies, also of the one that isn't listed
        JsonNode quiet = (await AppliesAsync(await Client.GetAsync(Users.Admin, "/docs?preferences")))["redirects"]!.AsArray()
            .Single(redirect => redirect!["shortName"]!.GetValue<string>() == "quiet")!;
        Assert.Equal("Not listed", quiet["title"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_pinned_redirect_is_listed_under_Pinned_if_it_is_listed_at_all()
    {
        Redirect("docs", """
            {
              "top": { "to": "/team", "listed": true, "pinned": true },
              "below": { "to": "/team", "listed": true },
              "quiet": { "to": "/team", "pinned": true }
            }
            """);
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/a.md?preferences", """{ "pinned": true }"""));

        static string GroupOf(string listing, string group)
            => Regex.Match(listing, $"<table id=\"{group}-group\".*?</table>", RegexOptions.Singleline).Value;
        string alices = await BodyOf(await Client.GetAsync(Users.Alice, "/docs"));
        string anonymous = await BodyOf(await Client.GetAsync(Users.Anonymous, "/docs"));

        // After the pinned entries
        string pinned = GroupOf(alices, "pinned");
        Assert.True(pinned.IndexOf("docs/a.md", StringComparison.Ordinal) < pinned.IndexOf(">top</a>", StringComparison.Ordinal));
        Assert.DoesNotContain(">top</a>", GroupOf(alices, "redirects"));
        Assert.Contains(">below</a>", GroupOf(alices, "redirects"));
        Assert.DoesNotContain(">quiet</a>", alices);
        // The group is there for a redirect alone, with its header
        Assert.Contains("Pinned", GroupOf(anonymous, "pinned"));
        Assert.Contains(">top</a>", GroupOf(anonymous, "pinned"));
    }

    private const string ListedAndUnlisted = """{ "shown": { "to": "/team", "listed": true }, "quiet": "/secret-target" }""";

    /// <summary>What applies, of the page of the preferences or of the answer to saving them.</summary>
    private static async Task<JsonNode> AppliesAsync(HttpResponseMessage response)
    {
        string body = await BodyOf(response);
        string json = Regex.Match(body, "id=\"preferences-options\">(.*?)</script>", RegexOptions.Singleline) is { Success: true } match
            ? WebUtility.HtmlDecode(match.Groups[1].Value)
            : body;
        return JsonNode.Parse(json)!["applies"]!;
    }

    private static async Task<string[]> AppliedShortNamesAsync(HttpResponseMessage response)
        => [.. (await AppliesAsync(response))["redirects"]!.AsArray().Select(redirect => redirect!["shortName"]!.GetValue<string>())];

    /// <summary>The comment above the redirects.</summary>
    private async Task<string> RedirectsCommentAsync(TestUser user)
        => (await AppliesAsync(await Client.GetAsync(user, "/docs?preferences")))["redirectsDescription"]!.GetValue<string>();

    [Fact]
    public async Task The_preferences_tell_only_admins_of_redirects_that_are_not_listed()
    {
        Redirect("docs", ListedAndUnlisted);

        HttpResponseMessage alices = await Client.GetAsync(Users.Alice, "/docs?preferences");
        HttpResponseMessage anonymous = await Client.GetAsync(Users.Anonymous, "/docs?preferences");

        Assert.Equal(["quiet", "shown"], await AppliedShortNamesAsync(await Client.GetAsync(Users.Admin, "/docs?preferences")));
        Assert.Equal(["shown"], await AppliedShortNamesAsync(alices));
        Assert.Equal(["shown"], await AppliedShortNamesAsync(anonymous));
        Assert.DoesNotContain("secret-target", await BodyOf(alices));
        Assert.DoesNotContain("secret-target", await BodyOf(anonymous));
    }

    [Fact]
    public async Task The_preferences_tell_users_of_their_own_redirects_also_when_they_are_saved()
    {
        Redirect("docs", ListedAndUnlisted);

        HttpResponseMessage saved = await Client.PostAsync(Users.Alice, "/docs?preferences", """{ "redirects": { "mine": "/team" } }""");

        Assert.Equal(["mine", "shown"], await AppliedShortNamesAsync(saved));
        Assert.DoesNotContain("secret-target", await BodyOf(saved));
        Assert.Equal(["mine", "shown"], await AppliedShortNamesAsync(await Client.GetAsync(Users.Alice, "/docs?preferences")));
    }

    [Fact]
    public async Task The_preferences_tell_of_no_redirects_of_a_directory_whose_listing_the_user_may_not_see()
    {
        // Alice knows of it, but may not read it
        Redirect("mixed/closed", ListedAndUnlisted);

        Assert.Empty(await AppliedShortNamesAsync(await Client.GetAsync(Users.Alice, "/mixed/closed?preferences")));
        Assert.Equal(["quiet", "shown"], await AppliedShortNamesAsync(await Client.GetAsync(Users.Admin, "/mixed/closed?preferences")));
    }

    [Fact]
    public async Task That_redirects_are_left_out_is_said_whether_there_are_any_or_not()
    {
        const string leftOut = "aren't listed are shown to admins only";

        string without = await RedirectsCommentAsync(Users.Alice);
        Redirect("docs", ListedAndUnlisted);

        Assert.Contains(leftOut, without);
        Assert.Equal(without, await RedirectsCommentAsync(Users.Alice));
        Assert.DoesNotContain(leftOut, await RedirectsCommentAsync(Users.Admin));
    }

    [Fact]
    public async Task A_new_entry_can_not_take_the_name_of_a_short_name()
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
    public async Task Saving_refuses_a_short_name_that_names_an_entry_and_a_target_above_the_root()
    {
        HttpResponseMessage namesEntry = await Client.PostAsync(Users.Alice, "/docs?preferences", """{ "redirects": { "A.md": "/team" } }""");
        HttpResponseMessage aboveRoot = await Client.PostAsync(Users.Alice, "/docs?preferences", """{ "redirects": { "up": "../../x" } }""");
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["options"] = JsonNode.Parse("""{ "redirects": { "nested": "/team" } }""");
        HttpResponseMessage configured = await Client.PostAsync(Users.Admin, "/docs?config", config.ToJsonString());

        Assert.Equal(HttpStatusCode.BadRequest, namesEntry.StatusCode);
        Assert.Contains("redirects.A.md", await BodyOf(namesEntry));
        Assert.Equal(HttpStatusCode.BadRequest, aboveRoot.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, configured.StatusCode);
        Assert.Contains("options.redirects.nested", await BodyOf(configured));
    }
}
