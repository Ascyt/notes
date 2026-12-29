using System.Net;
using System.Text.Json;

namespace Notes.Tests.Integration.Preferences;

/// <summary>
/// The preferences of an entry (<c>?preferences</c>) and all of a user's (<c>/_/Account?preferences</c>), docs/preferences/editing.md: who may see and
/// save them, and that what is saved is checked completely first.
/// </summary>
public sealed class PreferencesPageTests(NotesAppFactory app) : IntegrationTest(app)
{
    /// <summary>What the page tells its script (#preferences-options).</summary>
    private static async Task<JsonElement> PageOptionsAsync(HttpResponseMessage response)
    {
        string html = await BodyOf(response);
        const string start = "id=\"preferences-options\">";
        int from = html.IndexOf(start, StringComparison.Ordinal) + start.Length;
        string json = System.Net.WebUtility.HtmlDecode(html[from..html.IndexOf("</script>", from, StringComparison.Ordinal)]);
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    private static JsonElement SettingOf(JsonElement options, string name)
        => options.GetProperty("applies").GetProperty("settings").EnumerateArray().Single(s => s.GetProperty("name").GetString() == name);

    [Theory]
    [InlineData("/docs?preferences")]
    [InlineData("/docs/a.md?preferences")]
    [InlineData("/?preferences")]
    public async Task Whoever_may_know_of_the_entry_sees_its_preferences(string url)
    {
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, url));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Anonymous, url));
    }

    [Theory]
    [InlineData("/vault/secret.md?preferences")]
    [InlineData("/mixed/closed/hidden.md?preferences")]
    [InlineData("/docs/missing.md?preferences")]
    public async Task An_entry_the_user_may_not_know_of_has_no_preferences(string url)
        => await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, url));

    [Theory]
    [InlineData("/docs?preferences&config")]
    [InlineData("/docs?preferences&download")]
    [InlineData("/docs?preferences&before=2020-01-01")]
    public async Task The_preferences_are_one_view_of_the_entry_as_it_is_now(string url)
        => await AssertStatus(HttpStatusCode.BadRequest, await Client.GetAsync(Users.Admin, url));

    [Fact]
    public async Task Saving_needs_a_login()
    {
        HttpResponseMessage response = await Client.PostAsync(Users.Anonymous, "/docs?preferences", """{ "theme": "dark" }""");
        await AssertStatus(HttpStatusCode.Forbidden, response);
    }

    [Fact]
    public async Task A_saved_block_applies_to_its_path_and_below_for_that_user_only()
    {
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs?preferences",
            """{ /* mine */ "theme": "dark", "ordering": { "by": "size" }, "pinned": true }"""));

        JsonElement own = await PageOptionsAsync(await Client.GetAsync(Users.Alice, "/docs/a.md?preferences"));
        Assert.Equal("user", SettingOf(own, "theme").GetProperty("source").GetString());
        Assert.Equal("size", SettingOf(own, "ordering.by").GetProperty("value").GetString());
        // Only the entry's own block counts for pinned
        Assert.Equal("default", SettingOf(own, "pinned").GetProperty("source").GetString());
        Assert.Equal("{}", own.GetProperty("ownContents").GetString());

        JsonElement docs = await PageOptionsAsync(await Client.GetAsync(Users.Alice, "/docs?preferences"));
        Assert.Contains("\"theme\": \"dark\"", docs.GetProperty("ownContents").GetString());
        Assert.Equal("user", SettingOf(docs, "pinned").GetProperty("source").GetString());

        JsonElement carols = await PageOptionsAsync(await Client.GetAsync(Users.Carol, "/docs/a.md?preferences"));
        Assert.Equal("default", SettingOf(carols, "theme").GetProperty("source").GetString());
    }

    [Fact]
    public async Task Saving_nothing_takes_the_block_away()
    {
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs?preferences", """{ "zoom": 150 }"""));
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs?preferences", "{}"));

        JsonElement docs = await PageOptionsAsync(await Client.GetAsync(Users.Alice, "/docs?preferences"));
        Assert.Equal("{}", docs.GetProperty("ownContents").GetString());
        Assert.Equal("default", SettingOf(docs, "zoom").GetProperty("source").GetString());
    }

    [Theory]
    [InlineData("/docs?preferences", """{ "zoom": 1000 }""")]
    [InlineData("/docs?preferences", """{ "colour": "red" }""")]
    [InlineData("/docs?preferences", """{ "theme": "dark", "theme": "light" }""")]
    [InlineData("/docs?preferences", "not json")]
    [InlineData("/docs?preferences", "[]")]
    [InlineData("/docs/a.md?preferences", """{ "redirects": { "x": "/docs" } }""")]
    public async Task What_isnt_valid_changes_nothing(string url, string body)
    {
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, url, """{ "zoom": 150 }"""));

        await AssertStatus(HttpStatusCode.BadRequest, await Client.PostAsync(Users.Alice, url, body));

        JsonElement options = await PageOptionsAsync(await Client.GetAsync(Users.Alice, url));
        Assert.Equal(150, SettingOf(options, "zoom").GetProperty("value").GetInt32());
    }

    [Fact]
    public async Task Which_configuration_sets_a_value_is_told_to_admins_only()
    {
        Tree.Config("docs", $$"""
            { "version": "{{Cfg.Version}}", "gitignore": false, "options": { "zoom": 120 }, "files": [] }
            """);

        JsonElement admins = await PageOptionsAsync(await Client.GetAsync(Users.Admin, "/docs/a.md?preferences"));
        Assert.Equal("options", SettingOf(admins, "zoom").GetProperty("source").GetString());
        Assert.Equal("/docs", SettingOf(admins, "zoom").GetProperty("configDirectory").GetString());

        JsonElement alices = await PageOptionsAsync(await Client.GetAsync(Users.Alice, "/docs/a.md?preferences"));
        Assert.Equal("options", SettingOf(alices, "zoom").GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, SettingOf(alices, "zoom").GetProperty("configDirectory").ValueKind);
    }

    [Fact]
    public async Task The_markdown_title_is_the_inferred_title_for_those_who_may_read_the_file()
    {
        await File.WriteAllTextAsync(Tree.Physical("docs/a.md"), "# Readable title", Cancellation);
        // Alice knows of locked.md, but may not read it
        await File.WriteAllTextAsync(Tree.Physical("mixed/locked.md"), "# Secret title", Cancellation);
        App.MarkdownChangedOnDisk();

        JsonElement readable = await PageOptionsAsync(await Client.GetAsync(Users.Alice, "/docs/a.md?preferences"));
        Assert.Equal("Readable title", SettingOf(readable, "title").GetProperty("inferred").GetString());

        HttpResponseMessage locked = await Client.GetAsync(Users.Alice, "/mixed/locked.md?preferences");
        Assert.DoesNotContain("Secret title", await BodyOf(locked));
        Assert.Equal(JsonValueKind.Null, SettingOf(await PageOptionsAsync(locked), "title").GetProperty("inferred").ValueKind);
    }

    [Fact]
    public async Task The_account_page_is_for_logged_in_users_only()
    {
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Anonymous, "/_/Account"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.PostAsync(Users.Anonymous, "/_/Account?preferences", """{ "version": "1.0.0" }"""));
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Anonymous, "/_/Account?preferences"));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/_/Account"));
    }

    [Fact]
    public async Task The_account_page_saves_the_whole_file_with_its_comments_once_it_is_valid()
    {
        const string text = """
            {
                "version": "1.0.0",
                // shown to others
                "profile": { "displayName": "Alice A." },
                "entries": [ { "path": "/docs", "options": { "theme": "light" } } ]
            }
            """;
        HttpResponseMessage saved = await Client.PostAsync(Users.Alice, "/_/Account?preferences", text);
        await AssertStatus(HttpStatusCode.OK, saved);
        Assert.Contains("// shown to others", await BodyOf(saved));

        await AssertStatus(HttpStatusCode.BadRequest, await Client.PostAsync(Users.Alice, "/_/Account?preferences",
            """{ "version": "1.0.0", "entries": [ { "path": "/docs", "options": { "theme": "blue" } } ] }"""));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.PostAsync(Users.Alice, "/_/Account?preferences", """{ "version": "9.0.0" }"""));

        Assert.Contains("// shown to others", await BodyOf(await Client.GetAsync(Users.Alice, "/_/Account?preferences")));
        JsonElement docs = await PageOptionsAsync(await Client.GetAsync(Users.Alice, "/docs?preferences"));
        Assert.Equal("light", SettingOf(docs, "theme").GetProperty("value").GetString());
    }
}
