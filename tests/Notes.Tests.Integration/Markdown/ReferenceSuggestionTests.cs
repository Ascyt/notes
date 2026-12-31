using System.Net;
using System.Net.Http.Json;
using Notes.Features.Markdown.References.InEditor;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.Markdown;

/// <summary>What is suggested while a reference is typed (docs/usage/references.md, Suggestions), and to whom.</summary>
public sealed class ReferenceSuggestionTests(NotesAppFactory app) : PasswordTest(app)
{
    private async Task<SuggestedReferences> AskAsync(string written, TestUser? user = null, string page = "docs/a.md")
    {
        HttpResponseMessage response = await Client.PostAsync(user ?? Users.Alice, $"/{page}?suggestions", written);
        await AssertStatus(HttpStatusCode.OK, response);
        return (await response.Content.ReadFromJsonAsync<SuggestedReferences>())!;
    }

    /// <summary>What is written once each suggestion was taken, with what is shown next to it.</summary>
    private async Task<string[]> WrittenAsync(string written, TestUser? user = null)
        => [.. (await AskAsync(written, user)).Suggestions.Select(found => written[..found.Start] + found.Text + (found.Detail is null ? "" : $" = {found.Detail}"))];

    private void AddPeople()
    {
        Tree.File("people/john.md", "# John Doe\n\nphone:: +43 660\n\n## Way there\n\ntext\n\n## Pets\n");
        Tree.File("people/old friends (1).md", "x");
        Tree.File("people/family/anna.md", "# Anna");
        Tree.Keywords("people", Cfg.Keywords("", ("john.md", """{ "name": "@john" }"""), ("old friends (1).md", """{ "name": "tag", "requireExplicitTag": true }""")));
        Tree.Keywords("docs", Cfg.Keywords("\"includeFrom\": [{ \"path\": \"/people\" }, { \"path\": \"/vault\" }, { \"path\": \"/safe\" }]"));
    }

    [Fact]
    public async Task Keywords_are_found_by_their_name_and_by_the_title_of_their_entry()
    {
        AddPeople();
        Assert.Equal(["@john = John Doe"], await WrittenAsync("@"));
        Assert.Equal(["@john = John Doe"], await WrittenAsync("doe"));
        Assert.Equal(["<@john = John Doe"], await WrittenAsync("<@jo"));
        Assert.Equal(["](@john = John Doe"], await WrittenAsync("](@jo"));
        Assert.Empty(await WrittenAsync("@nobody"));
        // One that only counts in brackets gets them, and can't be the target of a link
        Assert.Equal(["<tag> = /people/old friends (1).md"], await WrittenAsync("ta"));
        Assert.Equal(["<tag = /people/old friends (1).md"], await WrittenAsync("<ta"));
        Assert.Empty(await WrittenAsync("](ta"));
    }

    [Fact]
    public async Task What_the_file_itself_has_is_found_without_a_name_before_it()
    {
        AddPeople();
        _ = Tree.File("docs/me.md", "# Me\n\nphone:: 12\n\n## Way there\n");
        Tree.Keywords("docs", Cfg.Keywords("", ("me.md", """{ "name": "@me" }"""), ("a.md", """{ "name": "@a" }""")));
        async Task<string[]> Of(string written) => [.. (await AskAsync(written, page: "docs/me.md")).Suggestions.Select(found => written[..found.Start] + found.Text)];

        Assert.Contains("#phone", await Of("#"));
        Assert.Contains("<#way-there", await Of("<#wa"));
        Assert.Contains("$title", await Of("$"));
        Assert.Contains("<$modified", await Of("<$mod"));
        Assert.Equal(["#phone:default", "#phone:link", "#phone:inplace"], (await Of("#phone:")).OrderBy(text => text.Length == 14 ? text == "#phone:default" ? 0 : 2 : text == "#phone:link" ? 1 : 2));

        // Its own keyword isn't one there
        Assert.Equal(["@a"], await Of("@"));
    }

    [Fact]
    public async Task A_path_goes_on_with_what_is_in_the_directory()
    {
        AddPeople();
        string[] all = ["/people/family/", "/people/john.md = John Doe", "/people/old%20friends%20(1).md"];
        // (In the order of the listing, directories first)
        Assert.Equal(all, (await WrittenAsync("/people/")).Order(StringComparer.Ordinal));
        Assert.Equal(all[0], (await WrittenAsync("/people/"))[0]);
        string[] inBrackets = [.. all.Select(path => "<.." + path)];
        Assert.Equal(inBrackets, (await WrittenAsync("<../people/")).Order(StringComparer.Ordinal));
        Assert.Equal(["/people/john.md = John Doe"], await WrittenAsync("/people/doe"));
        Assert.Contains("./a.md", (await WrittenAsync("./")).Select(found => found.Split(" = ")[0]));
        foreach (string nowhere in new[] { "/none/", "/people/john.md/", "../../../", "//people/", "people/", "https://people/" })
            Assert.Empty(await WrittenAsync(nowhere));
    }

    [Fact]
    public async Task What_is_suggested_leads_to_the_entry()
    {
        foreach (string name in new[] { "50% #1 [x] {y}.md", "Wow!", "odd$title", "end.md)", "ü ß.md", "a^b`c.txt" })
        {
            Tree.File("odd/" + name, "x");
            string written = Assert.Single(await WrittenAsync("/odd/")).Split(" = ")[0];
            ColoredReference reference = Assert.Single((await (await Client.PostAsync(Users.Alice, "/docs/a.md?references", $"see {written}, then"))
                .Content.ReadFromJsonAsync<ColoredReference[]>(TestContext.Current.CancellationToken))!);
            Assert.True(reference.IsFound, written);
            Assert.Equal(4 + written.Length, reference.End);
            File.Delete(Tree.Physical("odd/" + name));
        }
    }

    [Fact]
    public async Task A_keyword_that_ends_with_punctuation_is_put_into_brackets_where_it_needs_them()
    {
        AddPeople();
        Tree.Keywords("people", Cfg.Keywords("", ("john.md", """{ "name": "@hey!" }""")));
        Assert.StartsWith("<@hey!>", Assert.Single(await WrittenAsync("@he")));
        Assert.StartsWith("<@hey!", Assert.Single(await WrittenAsync("<@he")));
        Assert.StartsWith("](@hey!", Assert.Single(await WrittenAsync("](@he")));
    }

    [Theory]
    [InlineData("@john")]
    [InlineData("/people/john.md")]
    [InlineData("](<../people/john.md")]
    public async Task What_of_the_entry_is_meant_goes_on_with_what_it_has(string entry)
    {
        AddPeople();
        entry = entry.StartsWith("](<", StringComparison.Ordinal) ? entry[2..] : entry;
        Assert.Equal([$"{entry}#phone = +43 660", $"{entry}#john-doe", $"{entry}#way-there", $"{entry}#pets"], await WrittenAsync(entry + "#"));
        Assert.Equal([$"{entry}:default", $"{entry}:link", $"{entry}:inplace"], await WrittenAsync(entry + ":"));
        Assert.Equal([$"{entry}#phone:default", $"{entry}#phone:link", $"{entry}#phone:inplace"], await WrittenAsync(entry + "#phone:l"));
        string[] variables = await WrittenAsync(entry + "$");
        Assert.Equal([$"{entry}$title = John Doe", $"{entry}$name = john", $"{entry}$fileName = john.md", $"{entry}$path = /people/john.md", $"{entry}$directory = /people"], variables[..5]);
        Assert.StartsWith($"{entry}$modified = ", variables[5]);
    }

    [Fact]
    public async Task A_directory_has_no_sections_and_no_size()
    {
        AddPeople();
        Assert.Empty(await WrittenAsync("/people#"));
        Assert.Equal(["/people:default", "/people:link"], await WrittenAsync("/people:"));
        Assert.DoesNotContain(await WrittenAsync("/people$"), found => found.StartsWith("/people$size", StringComparison.Ordinal));
        foreach (string nothing in new[] { "Note:", "@nobody#", "@nobody$", "./missing.md:", "" + new string('@', 2000), "two words" })
            Assert.Empty(await WrittenAsync(nothing));
    }

    [Fact]
    public async Task Of_a_keyword_that_two_entries_have_nothing_is_suggested_unless_only_one_can_be_opened()
    {
        AddPeople();
        Tree.Keywords("vault", Cfg.Keywords("", ("secret.md", """{ "name": "@john" }""")));
        Assert.Equal(["@john = John Doe"], await WrittenAsync("@"));
        Assert.Empty(await WrittenAsync("@", Users.Admin));
    }

    [Fact]
    public async Task Nothing_is_told_of_what_may_not_be_opened()
    {
        AddPeople();
        Tree.Keywords("vault", Cfg.Keywords("", ("secret.md", """{ "name": "@secret" }""")));
        Tree.Keywords("safe", Cfg.Keywords("", ("inside.md", """{ "name": "@safe" }""")));

        Assert.Equal(["@john = John Doe"], await WrittenAsync("@"));
        foreach (string hidden in new[] { "@secret#", "@secret$", "@secret:", "/vault/", "/vault/secret.md$", "@safe#", "@safe$", "@safe:", "/safe/", "/safe/inside.md#" })
            Assert.Empty(await WrittenAsync(hidden));
        Assert.DoesNotContain(await WrittenAsync("/"), found => found.StartsWith("/safe", StringComparison.Ordinal));
        Assert.Contains("@secret", (await WrittenAsync("@", Users.Admin)).Select(found => found.Split(" = ")[0]));
    }

    [Fact]
    public async Task What_is_not_listed_is_not_suggested()
    {
        AddPeople();
        Tree.Keywords("people/family", Cfg.Keywords("", ("anna.md", """{ "name": "@anna" }""")));
        Tree.Keywords("docs", Cfg.Keywords("\"includeFrom\": [{ \"path\": \"/people\", \"recursive\": true }]"));
        Assert.Equal(["@anna = Anna", "@john = John Doe"], await WrittenAsync("@"));

        // (Neither an entry nor what is in a directory that isn't)
        Tree.Config("people", Cfg.Folder(Cfg.Perms(listedAllow: ["l"]), ("john.md", Cfg.Perms(listedDeny: ["l", "a"]))));
        Tree.Config("people/family", Cfg.Folder(Cfg.Perms(listedDeny: ["l"]), ("anna.md", Cfg.Perms(listedAllow: ["l"]))));
        Assert.Empty(await WrittenAsync("@"));
        Assert.Equal(["/people/old%20friends%20(1).md"], await WrittenAsync("/people/"));
        // Whoever writes the reference out may open it
        Assert.Contains("@john#phone = +43 660", await WrittenAsync("@john#"));
        Assert.Equal(["@anna = Anna", "@john = John Doe"], await WrittenAsync("@", Users.Admin));
    }

    [Fact]
    public async Task At_most_so_many_are_suggested_at_once()
    {
        for (int i = 0; i <= ReferenceSuggestions.MostSuggestions; i++)
            Tree.File($"many/f{i:0000}.md", "x");
        SuggestedReferences found = await AskAsync("/many/");
        Assert.Equal((ReferenceSuggestions.MostSuggestions, true), (found.Suggestions.Count, found.IsIncomplete));
        found = await AskAsync("/many/f1000");
        Assert.Equal((1, false), (found.Suggestions.Count, found.IsIncomplete));
    }

    [Fact]
    public async Task Only_who_may_write_the_file_can_ask()
    {
        Tree.File("docs/plain.txt", "text");
        string before = Tree.Snapshot();
        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Anonymous, "/docs/a.md?suggestions", "./"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.PostAsync(Users.Alice, "/docs/plain.txt?suggestions", "./"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.PostAsync(Users.Alice, "/docs?suggestions", "./"));
        _ = await AskAsync("./");
        Assert.Equal(before, Tree.Snapshot());
    }
}
