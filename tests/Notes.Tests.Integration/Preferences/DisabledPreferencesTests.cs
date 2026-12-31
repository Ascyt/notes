using System.Net;
using System.Text.Json.Nodes;

namespace Notes.Tests.Integration.Preferences;

/// <summary>
/// Disabling preferences (docs/preferences/editing.md, Disabling preferences): what the switch of the account page takes, what counts while they
/// are disabled, and what can't be saved then. Alice may change the configuration of /docs, Bob may only read there.
/// </summary>
public sealed class DisabledPreferencesTests : IntegrationTest
{
    private const string AccountPage = "/_/Account";
    private const string Preferences = """
        {
            "version": "3.5.0",
            // mine
            "entries": [
                { "path": "/docs", "options": { "theme": "midnight", "zoom": 150, "redirects": { "mine": { "to": "a.md", "listed": true } } } },
                { "path": "/docs/a.md", "options": { "pinned": true } }
            ]
        }
        """;

    public DisabledPreferencesTests(NotesAppFactory app) : base(app)
        => Tree.Config("docs", Cfg.Folder(Cfg.Perms(configAllow: ["u:alice"])));

    private Task<HttpResponseMessage> SwitchAsync(TestUser user, bool enabled)
        => Client.PostAsync(user, $"{AccountPage}?enablePreferences={(enabled ? "true" : "false")}");

    private async Task DisableAsync(TestUser user, string? preferences = Preferences)
    {
        if (preferences is not null)
            await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(user, AccountPage + "?preferences", preferences));
        await AssertStatus(HttpStatusCode.NoContent, await SwitchAsync(user, enabled: false));
    }

    private async Task<string> PageAsync(TestUser user, string address) => await BodyOf(await Client.GetAsync(user, address));

    /// <summary>What the page is told of the option it applies itself (#page-options).</summary>
    private static JsonNode PageSettingOf(string page, string name)
    {
        const string start = "id=\"page-options\">";
        int from = page.IndexOf(start, StringComparison.Ordinal) + start.Length;
        JsonNode options = JsonNode.Parse(page[from..page.IndexOf("</script>", from, StringComparison.Ordinal)])!;
        return options["settings"]!.AsArray().Single(setting => (string)setting!["name"]! == name)!;
    }

    [Fact]
    public async Task Everything_is_as_without_preferences_but_the_theme_until_they_are_enabled_again()
    {
        await DisableAsync(Users.Bob);

        string page = await PageAsync(Users.Bob, "/docs");
        Assert.DoesNotContain("id=\"pinned-group\"", page);
        Assert.DoesNotContain("data-path=\"docs/mine\"", page);
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Bob, "/docs/mine"));
        Assert.Equal("midnight", (string)PageSettingOf(page, "theme")["value"]!);
        Assert.True((bool)PageSettingOf(page, "theme")["localCounts"]!);
        Assert.NotEqual(150, (int)PageSettingOf(page, "zoom")["value"]!);
        Assert.False((bool)PageSettingOf(page, "zoom")["localCounts"]!);

        // Nothing was lost
        Assert.Contains("// mine", await PageAsync(Users.Bob, AccountPage + "?preferences"));
        await AssertStatus(HttpStatusCode.NoContent, await SwitchAsync(Users.Bob, enabled: true));
        page = await PageAsync(Users.Bob, "/docs");
        Assert.Contains("id=\"pinned-group\"", page);
        Assert.Contains("data-path=\"docs/mine\"", page);
        Assert.Equal(150, (int)PageSettingOf(page, "zoom")["value"]!);
        Assert.True((bool)PageSettingOf(page, "zoom")["localCounts"]!);
    }

    [Fact]
    public async Task Every_page_of_that_user_says_so_and_no_one_elses()
    {
        const string warning = "id=\"preferences-disabled-link\"";
        await DisableAsync(Users.Bob, preferences: null);

        foreach (string address in new[] { "/", "/docs/a.md", "/docs?preferences", AccountPage, AccountPage + "?preferences", "/_/About" })
        {
            Assert.Contains(warning, await PageAsync(Users.Bob, address));
            Assert.DoesNotContain(warning, await PageAsync(Users.Alice, address));
        }
        Assert.DoesNotContain(warning, await PageAsync(Users.Anonymous, "/"));

        await AssertStatus(HttpStatusCode.NoContent, await SwitchAsync(Users.Bob, enabled: true));
        Assert.DoesNotContain(warning, await PageAsync(Users.Bob, "/"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?enablePreferences")]
    [InlineData("?enablePreferences=no")]
    [InlineData("?enablePreferences=False")]
    [InlineData("?enablePreferences=false&enablePreferences=true")]
    [InlineData("?enablePreferences=false&preferences")]
    public async Task Any_other_request_changes_nothing(string query)
    {
        await AssertStatus(HttpStatusCode.BadRequest, await Client.PostAsync(Users.Bob, AccountPage + query, """{ "version": "3.5.0", "enabled": false }"""));

        Assert.True((bool)PageSettingOf(await PageAsync(Users.Bob, "/"), "zoom")["localCounts"]!);
    }

    [Fact]
    public async Task The_switch_is_for_logged_in_users_and_leaves_an_invalid_file_as_it_is()
    {
        await AssertStatus(HttpStatusCode.NotFound, await SwitchAsync(Users.Anonymous, enabled: false));

        await DisableAsync(Users.Bob);
        string file = Directory.GetFiles(Path.Combine(App.NotesDir, "_", "users"), "preferences.json", SearchOption.AllDirectories).Single();
        const string invalid = """{ "version": "3.5.0", "enabled": false, "entries": "broken" }""";
        await File.WriteAllTextAsync(file, invalid, Cancellation);
        App.PreferencesChangedOnDisk();

        await AssertStatus(HttpStatusCode.Conflict, await SwitchAsync(Users.Bob, enabled: true));
        Assert.Equal(invalid, await File.ReadAllTextAsync(file, Cancellation));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Bob, AccountPage));
    }

    [Fact]
    public async Task Nothing_is_pinned_for_oneself_but_still_for_everyone()
    {
        await DisableAsync(Users.Alice, preferences: null);
        SelectionSnapshotDto selection = await SelectAsync(Users.Alice, "docs/a.md");

        await AssertStatus(HttpStatusCode.Conflict, await Client.PostJsonAsync(Users.Alice, "/docs?pin=me", new { version = selection.Version }));
        await AssertStatus(HttpStatusCode.NoContent, await Client.PostJsonAsync(Users.Alice, "/docs?pin=everyone", new { version = selection.Version }));

        Assert.Contains("id=\"pinned-group\"", await PageAsync(Users.Bob, "/docs"));
        Assert.DoesNotContain("\"pinned\"", WebUtility.HtmlDecode(await PageAsync(Users.Alice, "/docs/a.md?preferences")).Split("ownContents")[1].Split("userSchema")[0]);
    }

    [Fact]
    public async Task No_redirect_is_made_or_copied_for_oneself_but_still_for_everyone()
    {
        await DisableAsync(Users.Alice, preferences: null);

        await AssertStatus(HttpStatusCode.Conflict,
            await Client.PostJsonAsync(Users.Alice, "/docs?create=redirect", new { shortName = "x", to = "a.md", onlyForMe = true }));
        await AssertStatus(HttpStatusCode.NoContent,
            await Client.PostJsonAsync(Users.Alice, "/docs?create=redirect", new { shortName = "x", to = "a.md", onlyForMe = false }));

        await AssertStatus(HttpStatusCode.OK, await Client.PostJsonAsync(Users.Alice, "/?selection=add",
            new { redirects = new[] { new { directory = "docs", shortName = "x" } } }));
        long version = (await GetSelectionAsync(Users.Alice)).Version;
        await AssertStatus(HttpStatusCode.Conflict, await Client.PostJsonAsync(Users.Alice, "/docs/nested?transfer=copy&redirects=me", new { version }));
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/docs/nested/x"));
    }

    [Fact]
    public async Task A_short_name_of_ones_own_still_cant_be_given_to_an_entry()
    {
        await DisableAsync(Users.Alice);

        await AssertStatus(HttpStatusCode.BadRequest,
            await Client.PostJsonAsync(Users.Alice, "/docs?create=redirect", new { shortName = "mine", to = "nested", onlyForMe = false }));
    }

    [Fact]
    public async Task The_preferences_of_an_entry_are_still_shown_and_saved()
    {
        await DisableAsync(Users.Bob);

        Assert.Contains("id=\"preferences-disabled-note\"", await PageAsync(Users.Bob, "/docs?preferences"));
        HttpResponseMessage saved = await Client.PostAsync(Users.Bob, "/docs?preferences", """{ "zoom": 80, "theme": "light" }""");
        await AssertStatus(HttpStatusCode.OK, saved);

        JsonNode answer = JsonNode.Parse(await BodyOf(saved))!;
        Assert.Contains("\"zoom\": 80", (string)answer["text"]!);
        JsonNode Applied(string name) => answer["applies"]!["settings"]!.AsArray().Single(setting => (string)setting!["name"]! == name)!;
        Assert.Equal("default", (string)Applied("zoom")["source"]!);
        Assert.Equal("user", (string)Applied("theme")["source"]!);
        // Saving doesn't enable them
        Assert.False((bool)PageSettingOf(await PageAsync(Users.Bob, "/docs"), "zoom")["localCounts"]!);
    }
}
