using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Notes.Features.Markdown.References.InEditor;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.Markdown;

/// <summary>The references that the editor of a file colors (docs/usage/references.md, In the editors), and for whom.</summary>
public sealed class EditorReferencesTests(NotesAppFactory app) : PasswordTest(app)
{
    /// <summary>What is colored in the text: each reference as it is written, with its color in the light theme.</summary>
    private static string[] Described(string text, IEnumerable<ColoredReference> references)
        => [.. references.Select(found => $"{text[found.Start..found.End]} {(found.IsFound ? found.OnLight ?? "green" : "red")}")];

    private async Task<string[]> ColoredAsync(string text, TestUser? user = null, string page = "docs/a.md")
    {
        HttpResponseMessage response = await Client.PostAsync(user ?? Users.Alice, $"/{page}?references", text);
        await AssertStatus(HttpStatusCode.OK, response);
        return Described(text.Replace("\r\n", "\n"), (await response.Content.ReadFromJsonAsync<ColoredReference[]>())!);
    }

    /// <summary>The same for what the page of the editor comes with.</summary>
    private static string[] InPage(string html)
    {
        string options = Regex.Match(html, "<script type=\"application/json\" id=\"file-editor-options\">(.*?)</script>", RegexOptions.Singleline).Groups[1].Value;
        using JsonDocument read = JsonDocument.Parse(options);
        return Described(read.RootElement.GetProperty("contents").GetString()!,
            read.RootElement.GetProperty("references").Deserialize<ColoredReference[]>(JsonSerializerOptions.Web)!);
    }

    private void Keywords(string directory, string settings = "", params (string Name, string Keywords)[] files)
        => Tree.Keywords(directory, Cfg.Keywords(settings, files));

    [Fact]
    public async Task Each_reference_has_its_color()
    {
        Tree.File("docs/b.md", "# Title\n\ntext");
        Keywords("docs", "", ("b.md", """{ "name": "@b", "editorColor": "#c2185b" }, { "name": "@plain" }"""));

        Assert.Equal(["@b #c2185b", "./b.md green", "./missing.md red", "@plain green", "[text](@b) #c2185b", "@b:link #c2185b"],
            await ColoredAsync("Ask @b, ./b.md\r\nor ./missing.md.\r\n\r\n@plain [text](@b) @b:link"));
        // A section that isn't there is only missed by what puts it in place, as in the rendered file
        Assert.Equal(["./b.md#title:inplace green", "./b.md#no:inplace red", "./b.md#no green"],
            await ColoredAsync("./b.md#title:inplace ./b.md#no:inplace ./b.md#no"));
        // What is only text there has no color
        Assert.Empty(await ColoredAsync("`@b` [see @b](https://example.com) </div> x@b @other"));
        Assert.Empty(await ColoredAsync(""));
    }

    [Fact]
    public async Task A_field_of_a_list_says_what_its_references_look_like()
    {
        Tree.File("docs/b.md", "b");
        Tree.File("docs/.listdef.json", """
            { "version": "1.0.0", "fields": {
                "friend": { "type": "reference", "referenceType": { "editorColor": "#00008b" } },
                "elsewhere": { "type": "reference", "to": ["/team"] },
                "note": { "type": "string" }, "about": { "type": "text" } } }
            """);
        Keywords("docs", "", ("b.md", """{ "name": "@b", "editorColor": "#c2185b" }"""));

        Assert.Equal(["@b #00008b", "./b.md red", "@b #c2185b", "@b #c2185b"],
            await ColoredAsync("friend:: @b\nelsewhere:: ./b.md\nnote:: @b\nabout:: with @b\n\n@b"));
    }

    [Fact]
    public async Task It_tells_nothing_that_the_rendered_file_would_not()
    {
        Keywords("vault", "", ("secret.md", """{ "name": "@secret", "editorColor": "#c2185b" }"""));
        Keywords("safe", "", ("inside.md", """{ "name": "@safe", "editorColor": "#c2185b" }"""));
        Keywords("docs", "\"includeFrom\": [{ \"path\": \"/vault\" }, { \"path\": \"/safe\" }]");

        Assert.Equal(["../vault/secret.md red", "../vault/none.md red", "@safe green"],
            await ColoredAsync("@secret ../vault/secret.md ../vault/none.md @safe"));
        Assert.Equal(["@secret #c2185b"], await ColoredAsync("@secret", Users.Admin));
    }

    [Fact]
    public async Task The_page_of_the_editor_comes_with_those_of_the_file()
    {
        _ = Tree.File("docs/page.md", "Ask ./a.md or ./missing.md");

        Assert.Equal(["./a.md green", "./missing.md red"], InPage(await BodyOf(await Client.GetAsync(Users.Alice, "/docs/page.md?edit"))));
        Assert.Empty(InPage(await BodyOf(await Client.GetAsync(Users.Alice, "/docs/page.md?commonMark"))));
    }

    [Fact]
    public async Task Only_who_may_write_the_file_can_send_a_text()
    {
        _ = Tree.File("docs/plain.txt", "text");
        string before = Tree.Snapshot();

        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Anonymous, "/docs/a.md?references", "./a.md"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.PostAsync(Users.Alice, "/docs/plain.txt?references", "./a.md"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.PostAsync(Users.Alice, "/docs?references", "./a.md"));
        _ = await ColoredAsync("./a.md");
        Assert.Equal(before, Tree.Snapshot());
    }
}
