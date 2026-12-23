using System.Net;

namespace Notes.Tests.Integration.Bridges;

/// <summary>References and keywords across bridges, which are directories like any other (docs/usage/references.md, docs/administration/keywords.md).</summary>
public sealed class BridgeReferenceTests(BridgedNotesAppFactory app) : BridgeTest(app)
{
    private static string Config(string settings, string files = "")
        => $$"""{ "version": "{{Cfg.Version}}", "gitignore": false, {{settings}}{{(settings == "" ? "" : ",")}} "files": [{{files}}] }""";

    private static string FileWithKeyword(string file, string keyword) => $$"""{ "name": "{{file}}", "keywords": [{ "name": "{{keyword}}" }] }""";

    private async Task<string> PageAsync(TestUser user, string address)
    {
        HttpResponseMessage response = await Client.GetAsync(user, address);
        await AssertStatus(HttpStatusCode.OK, response);
        return await BodyOf(response);
    }

    [Fact]
    public async Task A_path_leads_into_a_bridge_and_out_of_it()
    {
        _ = App.Tree.File("into.md", "/hdd/test/note.md ./hdd/archive/old.md ./hdd/shadowed.md [<./hdd/test/note.md:inplace>]");
        _ = App.Hdd.File("test/out.md", "../../readme.md ../archive/old.md ../../../x.md");

        string into = await PageAsync(Users.Alice, "/into.md");
        Assert.Contains("<a href=\"/hdd/test/note.md\" class=\"reference\">/hdd/test/note.md</a>", into);
        Assert.Contains("<a href=\"/hdd/archive/old.md\" class=\"reference\">./hdd/archive/old.md</a>", into);
        // What the bridge hides on disk isn't there
        Assert.Contains("<span class=\"reference-not-found\">./hdd/shadowed.md</span>", into);
        Assert.Contains("[note]", into);

        string outOf = await PageAsync(Users.Alice, "/hdd/test/out.md");
        Assert.Contains("<a href=\"/readme.md\" class=\"reference\">../../readme.md</a>", outOf);
        Assert.Contains("<a href=\"/hdd/archive/old.md\" class=\"reference\">../archive/old.md</a>", outOf);
        Assert.Contains("<span class=\"reference-not-found\">../../../x.md</span>", outOf);
        Assert.Contains("note", await PageAsync(Users.Alice, "/hdd/test/note.md?card"));

        // The bridge in it is for the team only
        Assert.Contains("<span class=\"reference-not-found\">./hdd/archive/old.md</span>", await PageAsync(Users.Bob, "/into.md"));
    }

    [Fact]
    public async Task Keywords_of_what_is_in_a_bridge_can_be_used_outside_and_the_other_way_round()
    {
        _ = App.Tree.File("notes/page.md", "ask @noted, @old and @hidden");
        App.Tree.Config("notes", Config("\"useKeywordsFrom\": [{ \"path\": \"/hdd\", \"recursive\": true }]", FileWithKeyword("page.md", "@page")));
        // The prefix is said above the bridge's directory, in the bridge
        App.Hdd.Config("", Config("\"keywordDefault\": { \"namePrefix\": \"@\", \"recursive\": true }"));
        App.Hdd.Config("test", Config("\"useKeywordsFrom\": [{ \"path\": \"/notes\" }]", FileWithKeyword("note.md", "noted")));
        _ = App.Archive.File("sub/old.md", "old");
        App.Archive.Config("sub", Config("", FileWithKeyword("old.md", "old")));
        // (What the bridge hides: these configurations are on the disk, but of no entry)
        App.Tree.Config("hdd", Config("", FileWithKeyword("shadowed.md", "@hidden")));
        _ = App.Hdd.File("test/back.md", "see @page");

        string page = await PageAsync(Users.Alice, "/notes/page.md");
        Assert.Contains("<a href=\"/hdd/test/note.md\" class=\"reference\">@noted</a>", page);
        Assert.Contains("<a href=\"/hdd/archive/sub/old.md\" class=\"reference\">@old</a> and @hidden<", page);
        Assert.Contains("<a href=\"/notes/page.md\" class=\"reference\">@page</a>", await PageAsync(Users.Alice, "/hdd/test/back.md"));

        // Who may not read what is in the bridge isn't told of the keyword
        Assert.Contains("</a>, @old and @hidden<", await PageAsync(Users.Bob, "/notes/page.md"));
    }

    [Fact]
    public async Task A_keyword_goes_along_from_one_bridge_to_another()
    {
        App.Hdd.Config("test", Config("", FileWithKeyword("note.md", "noted")));

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "move", "hdd/archive", "hdd/test/note.md"));

        Assert.Contains("noted", App.Archive.ReadConfig("") ?? "");
        Assert.DoesNotContain("noted", App.Hdd.ReadConfig("test") ?? "");
        _ = App.Archive.File("page.md", "see noted");
        Assert.Contains("<a href=\"/hdd/archive/note.md\" class=\"reference\">noted</a>", await PageAsync(Users.Alice, "/hdd/archive/page.md"));
    }
}
