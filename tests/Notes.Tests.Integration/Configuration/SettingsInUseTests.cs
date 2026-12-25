using System.Net;
using System.Text.RegularExpressions;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Keywords;

namespace Notes.Tests.Integration.Configuration;

/// <summary>Which of the buttons that lead to settings are green (docs/usage/organizing.md, The settings of an entry).</summary>
public sealed class SettingsInUseTests(NotesAppFactory app) : IntegrationTest(app)
{
    /// <summary>Those that are green for the user, in the order of the toolbar, separated by spaces, without "-button".</summary>
    private async Task<string> GreenAsync(string address, TestUser? user = null)
    {
        HttpResponseMessage response = await Client.GetAsync(user ?? Users.Admin, address);
        await AssertStatus(HttpStatusCode.OK, response);
        MatchCollection buttons = Regex.Matches(await BodyOf(response),
            "id=\"(perms|config|keywords|list-definition|preferences)-button\"[^>]*class=\"toolbar-button text-(success|body)\"");
        if (user is null)
            Assert.InRange(buttons.Count, 4, 5);
        return string.Join(' ', buttons.Where(button => button.Groups[2].Value == "success").Select(button => button.Groups[1].Value));
    }

    [Fact]
    public async Task What_the_app_writes_by_itself_sets_nothing()
    {
        foreach (string address in new[] { "/docs", "/docs/a.md" })
            Assert.Equal("", await GreenAsync(address));

        Tree.Config("docs", ConfigText.Default(["a.md"], ConfigVersions.Current));
        Tree.Perms("docs", ConfigText.DefaultPerms(["a.md"], PermsVersions.Current));
        Tree.Keywords("docs", ConfigText.DefaultKeywords(KeywordsVersions.Current));

        foreach (string address in new[] { "/docs", "/docs/a.md" })
            Assert.Equal("", await GreenAsync(address));
    }

    [Fact]
    public async Task Permissions_count_for_the_entry_they_are_of()
    {
        Tree.Perms("docs", Cfg.PermsText(Cfg.Perms(), ("a.md", Cfg.Perms(rwReadOnly: ["g:team"]))));
        Assert.Equal("", await GreenAsync("/docs"));
        Assert.Equal("perms", await GreenAsync("/docs/a.md"));
        Assert.Equal("", await GreenAsync("/docs/a.md", Users.Alice));

        Tree.Perms("docs", Cfg.PermsText(Cfg.Perms(keywordsDeny: ["u:bob"])));
        Assert.Equal("perms", await GreenAsync("/docs"));
        Assert.Equal("", await GreenAsync("/docs/a.md"));
        Assert.Equal("", await GreenAsync("/docs/nested"));
        Tree.Perms("docs", Cfg.PermsText(Cfg.Perms(inherit: false)));
        Assert.Equal("perms", await GreenAsync("/docs"));
    }

    [Theory]
    [InlineData("\"options\": { \"zoom\": 120 }")]
    [InlineData("\"forcedOptions\": { \"inherit\": false }")]
    [InlineData("\"gitignore\": true")]
    public async Task What_is_set_in_a_configuration_counts(string settings)
    {
        string config = "{ \"version\": \"" + ConfigVersions.Current + "\", " + (settings.Contains("gitignore") ? "" : "\"gitignore\": false, ") + settings;
        Tree.Config("docs", config + ", \"files\": [{ \"name\": \"a.md\" }] }");
        Assert.Equal("config", await GreenAsync("/docs"));
        Assert.Equal("", await GreenAsync("/docs/a.md"));
    }

    [Fact]
    public async Task What_is_the_same_as_above_does_not_count_and_what_a_file_sets_only_for_the_file()
    {
        string Config(bool gitignore, string file) => $$"""
            { "version": "{{ConfigVersions.Current}}", "gitignore": {{(gitignore ? "true" : "false")}}, "files": [{ "name": "a.md"{{file}} }] }
            """;
        Tree.Config("docs", Config(true, ", \"options\": { \"zoom\": 120 }"));
        Tree.Config("docs/nested", Config(true, ""));

        Assert.Equal("config", await GreenAsync("/docs"));
        Assert.Equal("config", await GreenAsync("/docs/a.md"));
        Assert.Equal("", await GreenAsync("/docs/nested"));
        Tree.Config("docs/nested", Config(false, ""));
        Assert.Equal("config", await GreenAsync("/docs/nested"));
    }

    [Fact]
    public async Task A_definition_makes_its_button_green_and_a_file_that_is_not_valid_too()
    {
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs?listdef", ListDefinitions.Of("")));
        Assert.Equal("list-definition", await GreenAsync("/docs"));

        _ = Tree.File("docs/" + ListDefinitions.FileName, "{");
        Tree.Config("docs", "{");
        Tree.Perms("docs", "{");
        Tree.Keywords("docs", "{");
        Assert.Equal("perms config keywords list-definition", await GreenAsync("/docs"));
        Assert.Equal("perms config keywords", await GreenAsync("/docs/a.md"));
    }

    [Fact]
    public async Task Preferences_count_for_who_set_them_and_the_entry_they_are_of()
    {
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs?preferences", "{ \"zoom\": 120 }"));

        Assert.Equal("preferences", await GreenAsync("/docs", Users.Alice));
        Assert.Equal("", await GreenAsync("/docs/a.md", Users.Alice));
        Assert.Equal("", await GreenAsync("/docs", Users.Bob));

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs?preferences", "{}"));
        Assert.Equal("", await GreenAsync("/docs", Users.Alice));
    }
}
