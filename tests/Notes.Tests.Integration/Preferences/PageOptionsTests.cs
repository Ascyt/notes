using System.Net;
using System.Text.Json;
using Notes.Tests.Integration.History;

namespace Notes.Tests.Integration.Preferences;

/// <summary>
/// The options the page applies itself (docs/preferences/layers.md, Where options are applied), as the server hands them to the page
/// (#page-options): those of the entry that is shown, and never those of one that isn't.
/// </summary>
public sealed class PageOptionsTests(NotesAppFactory app) : HistoryStateTest(app)
{
    /// <summary>What the page is told of the option, and of the paths it is looked for at in the local preferences.</summary>
    private static async Task<(JsonElement Setting, string[] Paths)> OptionOfAsync(HttpResponseMessage response, string name)
    {
        string html = await BodyOf(response);
        const string start = "id=\"page-options\">";
        int from = html.IndexOf(start, StringComparison.Ordinal) + start.Length;
        JsonElement options = JsonDocument.Parse(html[from..html.IndexOf("</script>", from, StringComparison.Ordinal)]).RootElement;
        return (options.GetProperty("settings").EnumerateArray().Single(setting => setting.GetProperty("name").GetString() == name),
            [.. options.GetProperty("paths").EnumerateArray().Select(path => path.GetString()!)]);
    }

    private static string? ReasonOf(JsonElement setting) => setting.GetProperty("disabledReason").GetString();

    private void Configure(string directory, string options, string forced, string perms = """{ "inherit": true }""")
        => Tree.Config(directory, $$"""
            { "version": "{{Cfg.Version}}", "perms": {{perms}}, "gitignore": false, "options": {{options}}, "forcedOptions": {{forced}}, "files": [] }
            """);

    [Fact]
    public async Task The_page_is_told_the_options_of_its_entry_and_which_it_cant_set_otherwise()
    {
        Configure("docs", """{ "zoom": 120 }""", """{ "theme": "dark" }""");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs?preferences", """{ "editor": "simple" }"""));

        foreach (string url in new[] { "/docs", "/docs/a.md", "/docs/a.md?edit", "/docs?preferences" })
        {
            HttpResponseMessage page = await Client.GetAsync(Users.Alice, url);
            (JsonElement theme, string[] paths) = await OptionOfAsync(page, "theme");
            Assert.Equal("dark", theme.GetProperty("value").GetString());
            Assert.NotNull(ReasonOf(theme));
            Assert.Equal(url.Contains("a.md") ? ["/docs/a.md", "/docs", "/"] : ["/docs", "/"], paths);

            // What the browser may set otherwise
            (JsonElement zoom, _) = await OptionOfAsync(page, "zoom");
            Assert.Equal(120, zoom.GetProperty("value").GetInt32());
            Assert.Null(ReasonOf(zoom));
            Assert.Equal("simple", (await OptionOfAsync(page, "editor")).Setting.GetProperty("value").GetString());
        }

        // Alice's own are only on her pages
        (JsonElement carols, _) = await OptionOfAsync(await Client.GetAsync(Users.Carol, "/docs"), "editor");
        Assert.True(carols.GetProperty("automatic").GetBoolean());
    }

    [Fact]
    public async Task What_the_address_sets_the_page_cant_set_otherwise()
    {
        HttpResponseMessage page = await Client.GetAsync(Users.Alice, "/docs/a.md?autoSave=false&editor=null");

        (JsonElement autoSave, _) = await OptionOfAsync(page, "autoSave");
        Assert.False(autoSave.GetProperty("value").GetBoolean());
        Assert.NotNull(ReasonOf(autoSave));
        (JsonElement editor, _) = await OptionOfAsync(page, "editor");
        Assert.True(editor.GetProperty("automatic").GetBoolean());
        Assert.NotNull(ReasonOf(editor));
        Assert.Null(ReasonOf((await OptionOfAsync(page, "zoom")).Setting));
    }

    [Fact]
    public async Task A_page_that_shows_no_entry_has_the_options_of_the_root()
    {
        Configure("docs", "{}", """{ "theme": "dark" }""");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/?preferences", """{ "zoom": 150 }"""));

        foreach (string url in new[] { "/_/About", "/docs/missing.md" })
        {
            HttpResponseMessage page = await Client.GetAsync(Users.Alice, url);
            (JsonElement zoom, string[] paths) = await OptionOfAsync(page, "zoom");
            Assert.Equal(150, zoom.GetProperty("value").GetInt32());
            Assert.Equal(["/"], paths);
            Assert.True((await OptionOfAsync(page, "theme")).Setting.GetProperty("automatic").GetBoolean());
        }
    }

    [Fact]
    public async Task The_answer_for_an_entry_that_isnt_shown_doesnt_tell_of_its_options()
    {
        // As the base tree has it, with a theme: for Alice it is there, but not to be opened
        Configure("vault", "{}", """{ "theme": "dark" }""", """{ "inherit": false, "rwAllow": ["u:carol"], "cdAllow": ["u:carol"] }""");

        foreach ((string url, HttpStatusCode status) in new[]
        {
            ("/vault", HttpStatusCode.Forbidden), ("/vault/secret.md", HttpStatusCode.NotFound), ("/vault?config", HttpStatusCode.NotFound)
        })
        {
            HttpResponseMessage refused = await Client.GetAsync(Users.Alice, url);
            await AssertStatus(status, refused);
            (JsonElement theme, string[] paths) = await OptionOfAsync(refused, "theme");
            Assert.True(theme.GetProperty("automatic").GetBoolean());
            Assert.Null(ReasonOf(theme));
            Assert.Equal(["/"], paths);
        }

        Assert.NotNull(ReasonOf((await OptionOfAsync(await Client.GetAsync(Users.Carol, "/vault"), "theme")).Setting));
    }

    [Fact]
    public async Task An_earlier_state_has_the_options_of_the_entry_now_and_of_its_address()
    {
        string earlier = "/docs/a.md?" + At(Start);

        HttpResponseMessage page = await Client.GetAsync(Users.Admin, earlier + "&theme=light");
        await AssertStatus(HttpStatusCode.OK, page);
        (JsonElement theme, string[] paths) = await OptionOfAsync(page, "theme");
        Assert.Equal("light", theme.GetProperty("value").GetString());
        Assert.NotNull(ReasonOf(theme));
        Assert.Equal(["/docs/a.md", "/docs", "/"], paths);

        await AssertStatus(HttpStatusCode.BadRequest, await Client.GetAsync(Users.Admin, earlier + "&zoom=1000"));
        // Nothing that could tell of an entry that isn't for the user
        HttpResponseMessage hidden = await Client.GetAsync(Users.Alice, "/vault/secret.md?" + At(Start));
        HttpResponseMessage hiddenWithOption = await Client.GetAsync(Users.Alice, "/vault/secret.md?" + At(Start) + "&zoom=1000");
        Assert.NotEqual(HttpStatusCode.OK, hidden.StatusCode);
        Assert.Equal(hidden.StatusCode, hiddenWithOption.StatusCode);
    }
}
