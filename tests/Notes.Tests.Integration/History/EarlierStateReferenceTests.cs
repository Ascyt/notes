using System.Text.RegularExpressions;

namespace Notes.Tests.Integration.History;

/// <summary>References in an earlier state of a file (docs/usage/references.md, Earlier states): each is only a link.</summary>
public sealed class EarlierStateReferenceTests(NotesAppFactory app) : HistoryStateTest(app)
{
    [Fact]
    public async Task Every_reference_is_a_link_and_only_keywords_are_looked_up()
    {
        SetRoot(historyAllow: ["g:team"]);
        Tree.Keywords("docs", Cfg.Keywords("\"includeFrom\": [{ \"path\": \".\" }, { \"path\": \"/vault\" }]",
            ("a.md", """{ "name": "@a", "type": "inplace" }, { "name": "@titled", "title": "The first" }""")));
        Tree.Keywords("vault", Cfg.Keywords("", ("secret.md", """{ "name": "@secret" }""")));
        Tree.File("docs/page.md", "./a.md ./a.md:inplace ./missing.md /vault/secret.md\n\n@a @titled @secret\n\n@titled$name ./a.md$title:inplace");
        DateTimeOffset then = CommitNow();
        Tree.File("docs/page.md", "changed");
        _ = CommitNow();

        string body = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/page.md?" + At(then)));

        // (The page's script adds the state to the links.) What is there now, or may be read, isn't told of a path; and of a keyword as always
        Assert.Contains("<a href=\"/docs/a.md\">./a.md</a> <a href=\"/docs/a.md\">./a.md</a> <a href=\"/docs/missing.md\">./missing.md</a> "
            + "<a href=\"/vault/secret.md\">/vault/secret.md</a></p>", body);
        Assert.Contains("<a href=\"/docs/a.md\">@a</a> <a href=\"/docs/a.md\">The first</a> @secret</p>", body);
        Assert.Contains("<a href=\"/docs/a.md\">@titled$name</a> <a href=\"/docs/a.md\">./a.md$title</a></p>", body);
        Assert.DoesNotMatch(new Regex("class=\"reference(-not-found)?\""), body);

        // Of the file itself, a section is a link too, and anything else ordinary text
        Tree.File("docs/page.md", "# Then\n\nphone:: 1\n\n#phone #todo $title");
        then = CommitNow();
        Assert.Contains("<a href=\"/docs/page.md#phone\">#phone</a> #todo $title</p>", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/page.md?" + At(then))));
        Tree.File("docs/page.md", "@secret");
        then = CommitNow();

        // Whoever may read it has the keyword
        Assert.Contains("<a href=\"/vault/secret.md\">@secret</a></p>", await BodyOf(await Client.GetAsync(Users.Admin, "/docs/page.md?" + At(then))));
    }
}
