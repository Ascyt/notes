using System.Net;
using System.Text.RegularExpressions;

namespace Notes.Tests.Integration.Lists;

/// <summary>References in the fields of a list (docs/administration/lists.md, How a reference is shown), for who looks at them.</summary>
public sealed class ItemReferenceTests : IntegrationTest
{
    public ItemReferenceTests(NotesAppFactory app) : base(app)
    {
        Define("docs", """
            "address": { "type": "reference", "to": ["./addresses"], "referenceType": "inplace" },
            "boss": { "type": "reference", "referenceType": "inplace" }, "phone": "line", "code": "string"
            """);
        Define("docs/addresses", """
            "street": { "type": "line", "title": "Street" }, "phone": { "type": "line", "title": "Bell" }, "country": { "type": "reference", "referenceType": "inplace" }
            """);
        _ = Tree.File("docs/addresses/vienna.md", "# Vienna\n\nstreet:: *Ring* 1\nphone:: 7\n");
    }

    private void Define(string directory, string fields) => _ = Tree.File($"{directory}/{ListDefinitions.FileName}", ListDefinitions.Of(fields));

    private async Task<string> ShownAsync(string item, TestUser? user = null)
    {
        _ = Tree.File("docs/john.md", item);
        string body = await BodyOf(await Client.GetAsync(user ?? Users.Alice, "/docs/john.md"));
        return Regex.Replace(Regex.Match(body, "<article id=\"markdown-preview\"[^>]*>(.*?)</article>", RegexOptions.Singleline).Groups[1].Value,
            " data-(source|inplace)-[a-z]+=\"[^\"]*\"|<!--block-->", "").Trim();
    }

    [Fact]
    public async Task An_item_put_in_place_is_inside_the_field_with_its_own_fields()
    {
        string shown = await ShownAsync("# John\n\naddress:: ./addresses/vienna.md\nphone:: 123\n");

        // One list of fields around another one, in the value of the address
        Assert.Matches(new Regex("""
            ^<h1[^>]*>John</h1>\s*<dl[^>]*>\s*<dt[^>]*>address</dt>\s*<dd[ ]class="[^"]*in-place">\s*<h1[^>]*>Vienna</h1>\s*
            <dl[^>]*>\s*<dt[^>]*>Street</dt>\s*<dd><em>Ring</em>[ ]1</dd>\s*<dt[^>]*>Bell</dt>\s*<dd>7</dd>\s*</dl>\s*</dd>\s*
            <dt[^>]*>phone</dt>\s*<dd>123</dd>\s*</dl>\s*$
            """, RegexOptions.IgnorePatternWhitespace), shown);
        // The field of the item itself has the name
        Assert.Matches("<dt[^>]*id=\"user-content-phone\"[^>]*>phone", shown);
        Assert.Matches("<dt[^>]*id=\"user-content-phone-1\"[^>]*>Bell", shown);
        // No reason for the notice
        Assert.DoesNotContain("data-line=\"", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/john.md")));
    }

    [Fact]
    public async Task Whatever_is_in_the_file_stays_in_the_field()
    {
        _ = Tree.File("docs/addresses/vienna.md", "street::\n\nother::\n1\n::\n\n::\n\n```\nnot closed\nphone:: 5");
        string shown = await ShownAsync("address:: ./addresses/vienna.md\nphone:: 123\n\n# After");

        Assert.Matches("not closed\\s+phone:: 5\\s*</code></pre>\\s*(</div>\\s*)?</dd>\\s*<dt[^>]*>phone</dt>\\s*<dd>123</dd>\\s*</dl>\\s*<h1[^>]*>After</h1>", shown);
        Assert.Contains("<p>::</p>", shown);

        _ = Tree.File("docs/addresses/vienna.md", "");
        Assert.DoesNotContain("address", await ShownAsync("address:: ./addresses/vienna.md\nphone:: 123"));
        _ = Tree.File("docs/addresses/vienna.md", "street:: 1\r\nphone:: 2\r\n");
        Assert.Matches("(?s)<dd>1</dd>.*<dd>2</dd>\\s*</dl>\\s*</dd>\\s*<dt[^>]*>phone</dt>\\s*<dd>3</dd>", await ShownAsync("address:: ./addresses/vienna.md  \r\nphone:: 3\r\n"));
        _ = Tree.File("docs/addresses/vienna.md", "last line");
        Assert.Contains("<p>last line</p>", await ShownAsync("address:: ./addresses/vienna.md"));
    }

    [Fact]
    public async Task Items_put_in_can_put_in_others_and_it_ends()
    {
        _ = Tree.File("docs/addresses/vienna.md", "street:: Ring\ncountry:: ./austria.md\n");
        _ = Tree.File("docs/addresses/austria.md", "phone:: 43\n");
        string shown = await ShownAsync("address:: ./addresses/vienna.md\nphone:: 123");
        Assert.Matches("(?s)Ring</dd>.*>country</dt>\\s*<dd class=\"[^\"]*in-place\">\\s*<dl.*>Bell</dt>\\s*<dd>43</dd>.*</dl>.*</dl>.*>phone</dt>\\s*<dd>123</dd>", shown);

        _ = Tree.File("docs/mary.md", "# Mary\n\nboss:: ./john.md");
        Assert.Contains("<a href=\"/docs/john.md\" data-card=\"true\">John</a>", await ShownAsync("# John\n\nboss:: ./mary.md"));
    }

    [Fact]
    public async Task An_item_that_is_itself_put_into_a_text_is_shown_the_same()
    {
        _ = Tree.File("docs/john.md", "address:: ./addresses/vienna.md\nphone:: 123\n");
        _ = Tree.File("team/plan.md", "Before ./x\n\n/docs/john.md:inplace\n\nSee (</docs/john.md:inplace>)");
        string page = await BodyOf(await Client.GetAsync(Users.Alice, "/team/plan.md"));

        // At the start of a line, its fields are fields. In a line, the first of them isn't one: it is a link there, as anywhere.
        Assert.Single(Regex.Matches(page, "<em[^>]*>Ring</em>"));
        Assert.Matches("See \\(address:: <a [^>]*>./addresses/vienna.md</a>", page);
    }

    [Fact]
    public async Task Only_what_the_field_is_about_is_put_in()
    {
        const string text = "Text of the other";
        _ = Tree.File("docs/other.md", "# Other\n\n" + text);

        Assert.Contains(text, await ShownAsync("boss:: ./other.md"));
        Assert.Contains(text, await ShownAsync("boss:: ./other.md#other"));
        Assert.Contains(text, await ShownAsync("phone:: ./other.md:inplace"));
        // Elsewhere than the field says, another type in the item, and a value that is no reference
        string elsewhere = await ShownAsync("address:: ./other.md");
        Assert.DoesNotContain(text, elsewhere);
        Assert.Contains("value-that-does-not-fit\">./other.md</span>", elsewhere);
        Assert.Contains("<a href=\"/docs/other.md\" data-card=\"true\">Other</a>", await ShownAsync("boss:: ./other.md:link"));
        Assert.Contains("\">./other.md:inplace</span>", await ShownAsync("code:: ./other.md:inplace"));
        Assert.DoesNotContain(text, await ShownAsync("boss:: my ./other.md:inplace"));
        // An ordinary field is as it was
        Assert.DoesNotContain(text, await ShownAsync("friend:: ./other.md"));
    }

    [Fact]
    public async Task Who_may_not_open_the_entry_is_told_nothing()
    {
        _ = Tree.File("vault/secret.md", "# Hidden");
        string hidden = await ShownAsync("boss:: /vault/secret.md");
        Assert.DoesNotContain("Hidden", hidden);
        Assert.Equal(hidden, (await ShownAsync("boss:: /vault/nothing.md")).Replace("nothing", "secret"));
        Assert.Contains("Hidden", await ShownAsync("boss:: /vault/secret.md", Users.Admin));
    }

    [Fact]
    public async Task In_the_table_it_is_a_link_with_the_title_of_the_entry()
    {
        _ = Tree.File("docs/john.md", "address:: ./addresses/vienna.md\nboss:: ./missing.md\ncode:: *a*");
        string page = await BodyOf(await Client.GetAsync(Users.Alice, "/docs"));

        Assert.Contains("<a href=\"/docs/addresses/vienna.md\" data-card=\"true\">Vienna</a>", page);
        Assert.DoesNotContain("Ring", page);
        Assert.Contains("value-that-does-not-fit\">./missing.md</span>", page);
        Assert.Matches("<div class=\"item-value-as-written ?\"[^>]*>\\*a\\*</div>", page);
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs?ordering.by=field:address"));
    }

    [Fact]
    public async Task Elsewhere_and_in_the_past_the_fields_are_ordinary_ones()
    {
        _ = Tree.File("docs/john.md", "address:: ./addresses/vienna.md\n");
        string translated = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/john.md?commonMark"));
        Assert.Contains("**address:**", translated);
        Assert.DoesNotContain("Ring", translated);
    }
}
