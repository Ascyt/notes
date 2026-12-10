using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Notes.Features.Runner;

namespace Notes.Tests.Integration;

/// <summary>
/// The options of the listing (docs/preferences/listing.md): display names, pinned entries, the order, the names of new entries and where a
/// Markdown file's link leads; for the user who set them in their preferences, or for everyone in the configuration.
/// </summary>
public sealed class ListingOptionsTests(NotesAppFactory app) : IntegrationTest(app)
{
    private async Task SetOwnAsync(TestUser user, string path, string block)
        => await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(user, path + "?preferences", block));

    /// <summary>The configuration of mixed (BaseTree) with options for the folder and for some of its files.</summary>
    private void ConfigureMixed(string folderOptions, params (string File, string Options)[] files)
    {
        JsonObject config = JsonNode.Parse(Cfg.Folder(Cfg.Perms(),
            ("locked.md", Cfg.Perms(inherit: false)),
            ("keep.md", Cfg.Perms(cdDeny: ["g:team"])),
            ("view.md", Cfg.Perms(rwReadOnly: ["g:team"]))))!.AsObject();
        config["options"] = JsonNode.Parse(folderOptions);
        JsonArray entries = config["files"]!.AsArray();
        foreach ((string file, string options) in files)
        {
            if (entries.FirstOrDefault(entry => entry!["name"]!.GetValue<string>() == file) is not { } entry)
                entries.Add(entry = new JsonObject { ["name"] = file, ["perms"] = Cfg.Perms() });
            entry["options"] = JsonNode.Parse(options);
        }
        Tree.Config("mixed", config.ToJsonString());
    }

    /// <summary>The paths of the rows of a table of the listing (pinned, directories, files), in order, openable or not.</summary>
    private static string[] RowsOf(string html, string group)
    {
        Match table = Regex.Match(html, $"<table id=\"{group}-group\".*?</table>", RegexOptions.Singleline);
        return [.. Regex.Matches(table.Value, "data-(?:path|locked-entry)=\"([^\"]+)\"").Select(match => match.Groups[1].Value)];
    }

    [Fact]
    public async Task A_pinned_entry_is_listed_first_under_Pinned_and_numbered_first_in_its_kind()
    {
        _ = Tree.File("docs/z.md", "z");
        await SetOwnAsync(Users.Alice, "/docs/nested", """{ "pinned": true }""");
        await SetOwnAsync(Users.Alice, "/docs/a.md", """{ "pinned": true }""");

        string alices = await BodyOf(await Client.GetAsync(Users.Alice, "/docs"));
        string carols = await BodyOf(await Client.GetAsync(Users.Carol, "/docs"));

        Assert.Equal(["docs/nested", "docs/a.md"], RowsOf(alices, "pinned"));
        Assert.Equal(["docs/z.md"], RowsOf(alices, "files"));
        Assert.DoesNotContain("pinned-group", carols);
        // The other files go on from the pinned one: z.md is the second file (Shift+2)
        Assert.Matches("href=\"/docs/z.md\" key=\"(\\+|&#x2B;)2\"", alices);
    }

    [Fact]
    public async Task A_display_name_is_shown_only_to_those_who_may_read_the_entry()
    {
        ConfigureMixed("{}", ("open.md", """{ "displayName": "Opened" }"""), ("locked.md", """{ "displayName": "Secret plans" }"""));

        string listing = await BodyOf(await Client.GetAsync(Users.Alice, "/mixed"));
        string page = await BodyOf(await Client.GetAsync(Users.Alice, "/mixed/open.md"));

        Assert.Contains(">Opened</a>", listing);
        Assert.Contains("key-held-text=\"open.md\"", listing);
        Assert.DoesNotContain("Secret plans", listing);
        Assert.Contains("<title>Opened", page);
    }

    [Fact]
    public async Task What_may_not_be_read_comes_last_by_name_in_every_order()
    {
        _ = Tree.File("mixed/big.md", new string('x', 1000));

        string bySize = await BodyOf(await Client.GetAsync(Users.Alice, "/mixed?ordering.by=size"));
        string byName = await BodyOf(await Client.GetAsync(Users.Alice, "/mixed?ordering.direction=asc"));

        // (The others have the same size: their names decide, descending as the order is)
        Assert.Equal(["mixed/big.md", "mixed/view.md", "mixed/open.md", "mixed/keep.md", "locked.md"], RowsOf(bySize, "files"));
        Assert.Equal(["mixed/big.md", "mixed/keep.md", "mixed/open.md", "mixed/view.md", "locked.md"], RowsOf(byName, "files"));
    }

    [Fact]
    public async Task The_order_of_the_configuration_is_the_runners_too()
    {
        ConfigureMixed("""{ "ordering": { "by": "name", "direction": "asc" } }""");

        RunnerAnswer? answer = await (await Client.GetAsync(Users.Alice, "/mixed?runner=" + Uri.EscapeDataString("./")))
            .Content.ReadFromJsonAsync<RunnerAnswer>(Cancellation);

        // (closed may not be opened, so the runner doesn't go there)
        Assert.Equal(["keep.md", "open.md", "view.md"], answer!.Results.Select(result => result.Name));
    }

    [Fact]
    public async Task New_entries_are_named_by_the_format_that_applies()
    {
        await SetOwnAsync(Users.Alice, "/docs", """{ "newFileName": "note {dd}.{MM}.{yyyy}.txt", "newFolderName": "{yyyy}.{MM}" }""");
        DateTimeOffset now = App.Time.GetLocalNow();

        HttpResponseMessage file = await Client.PostAsync(Users.Alice, "/docs?create=file");
        HttpResponseMessage again = await Client.PostAsync(Users.Alice, "/docs?create=file");
        HttpResponseMessage folder = await Client.PostAsync(Users.Alice, "/docs?create=directory");
        HttpResponseMessage carols = await Client.PostAsync(Users.Carol, "/team?create=file");

        string date = now.ToString("dd.MM.yyyy");
        Assert.Equal("/docs/note%20" + date + ".txt?edit", file.Headers.Location?.ToString());
        Assert.Equal("/docs/note%20" + date + "_1.txt?edit", again.Headers.Location?.ToString());
        Assert.Equal("/docs/" + now.ToString("yyyy.MM"), folder.Headers.Location?.ToString());
        // Only for alice
        Assert.Equal("/team/" + now.ToString("yyyy-MM-dd_HH-mm") + ".md?edit", carols.Headers.Location?.ToString());
    }

    [Fact]
    public async Task A_markdown_file_can_open_in_its_editor_from_the_listing_and_the_runner()
    {
        await SetOwnAsync(Users.Alice, "/docs", """{ "openMarkdownIn": "editor" }""");

        string listing = await BodyOf(await Client.GetAsync(Users.Alice, "/docs"));
        RunnerAnswer? answer = await (await Client.GetAsync(Users.Alice, "/docs?runner=a.md")).Content.ReadFromJsonAsync<RunnerAnswer>(Cancellation);
        string carols = await BodyOf(await Client.GetAsync(Users.Carol, "/docs"));

        Assert.Contains("href=\"/docs/a.md?edit\"", listing);
        Assert.Equal("/docs/a.md?edit", answer!.Address);
        Assert.Contains("href=\"/docs/a.md\"", carols);
    }
}
