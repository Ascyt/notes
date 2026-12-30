using System.Net;
using System.Text.RegularExpressions;
using Notes.Tests.Integration.Runner;

namespace Notes.Tests.Integration.Lists;

/// <summary>The page of a list (docs/usage/lists.md): its items as a table, for who looks at it, and their order.</summary>
public sealed partial class ItemTableTests : IntegrationTest
{
    private const string Mark = "data-item-mark";

    public ItemTableTests(NotesAppFactory app) : base(app)
        => _ = Tree.File("mixed/" + ListDefinitions.FileName, ListDefinitions.Of("""
            "born": { "type": "line", "title": "Birthday", "description": "When" }, "pet": { "type": "line", "many": true },
            "about": { "type": "text", "column": false }
            """));

    private async Task<string> PageAsync(TestUser user, string address = "/mixed") => await BodyOf(await Client.GetAsync(user, address));

    [GeneratedRegex("""data-(?:path|locked-entry|password-locked-entry)="([^"]+)"[^>]*>(.*?)</tr>""", RegexOptions.Singleline)]
    private static partial Regex Row();

    [GeneratedRegex("""<td class="item-value[^>]*>(.*?)</td>""", RegexOptions.Singleline)]
    private static partial Regex Cell();

    [GeneratedRegex(@"\s*<[^>]*>\s*")]
    private static partial Regex Tag();

    /// <summary>The rows of the group: each with its path, and the text of its values, those of a cell with | between them.</summary>
    private static (string Path, string Values)[] RowsOf(string html, string group = "items")
        => [.. Row().Matches(Regex.Match(html, $"<table id=\"{group}-group\".*?</table>", RegexOptions.Singleline).Value).Select(row => (
            row.Groups[1].Value,
            string.Join(", ", Cell().Matches(row.Groups[2].Value).Select(cell => string.Join('|',
                Tag().Split(cell.Groups[1].Value).Select(part => part.Trim()).Where(part => part != ""))))))];

    private static string[] PathsOf(string html, string group = "items") => [.. RowsOf(html, group).Select(row => row.Path)];

    [Fact]
    public async Task The_items_are_a_table_of_the_fields_that_are_columns_before_the_other_files()
    {
        _ = Tree.File("mixed/open.md", "# John\n\nborn:: 1990\nPet:: Rex\npet::\npet:: Tom\n\nabout::\nLong\n::\n");
        _ = Tree.File("mixed/view.md", "born::\nlonger\n::\n");
        _ = Tree.File("mixed/keep.txt", "born:: 1");
        string page = await PageAsync(Users.Alice);

        Assert.Equal([("mixed/view.md", "longer, "), ("mixed/open.md", "1990, Rex|Tom"), ("mixed/keep.md", ", "), ("locked.md", "")], RowsOf(page));
        Assert.Matches("""value-that-does-not-fit"[^>]*>\s*longer</div>""", page);
        Assert.Contains("title=\"When\">Birthday</a>", page);
        Assert.Equal(["mixed/keep.txt"], PathsOf(page, "files"));
        Assert.Equal(["closed"], PathsOf(page, "directories"));
        // Creating an item is the only way to create a file
        Assert.Single(Regex.Matches(page, "formaction=\"\\?create=file\""));
        // The files go on from the items
        Assert.Matches("""href="/mixed/keep.txt" key="(\+|&#x2B;)5" """.TrimEnd(), page);
    }

    [Fact]
    public async Task A_value_can_mention_the_other_fields_of_its_item_but_not_a_heading()
    {
        _ = Tree.File("docs/list/" + ListDefinitions.FileName, ListDefinitions.Of("\"said\": \"line\", \"boss\": \"reference\", \"hidden\": { \"type\": \"line\", \"column\": false }"));
        _ = Tree.File("docs/list/a.md", "# Anna\n\nsaid:: #hidden and #home of $title\nboss:: $title\nhidden:: 12\n\n## Home\n");

        Assert.Equal([("docs/list/a.md", "12|and #home of Anna, $title")], RowsOf(await PageAsync(Users.Alice, "/docs/list")));
    }

    [Fact]
    public async Task A_field_of_several_types_shows_and_orders_each_value_as_what_it_is()
    {
        _ = Tree.File("docs/list/" + ListDefinitions.FileName, ListDefinitions.Of("""
            "met": ["DateOnly", "DateTime"], "owner": { "type": ["line", "reference"], "referenceType": "inplace" }
            """));
        _ = Tree.File("docs/list/a.md", "met:: 2026-12-13T10:42\nowner:: ./b.md\n");
        _ = Tree.File("docs/list/b.md", "# Bert\n\nmet:: 2026-12-13\nowner:: my *neighbor*\n");
        _ = Tree.File("docs/list/c.md", "met:: 2026-12-12T23:59\nowner:: Vienna\n");
        _ = Tree.File("docs/list/d.md", "met:: soon\n");
        string page = await PageAsync(Users.Alice, "/docs/list?ordering.by=field:met&ordering.direction=asc");

        Assert.Equal([("docs/list/c.md", "2026-12-12T23:59, Vienna"), ("docs/list/b.md", "2026-12-13, my|neighbor"),
            ("docs/list/a.md", "2026-12-13T10:42, Bert"), ("docs/list/d.md", "soon, ")], RowsOf(page));
        _ = Assert.Single(Regex.Matches(page, "value-that-does-not-fit"));
        // Only the reference is put in place
        string item = await PageAsync(Users.Alice, "/docs/list/a.md");
        Assert.Contains("my <em>neighbor</em>", item);
        Assert.DoesNotContain("value-that-does-not-fit", item);
    }

    [Fact]
    public async Task The_values_of_what_may_not_be_read_are_not_there()
    {
        _ = Tree.File("mixed/locked.md", "# Hidden\n\nborn:: secret value\nphone:: 1\n");
        string page = await PageAsync(Users.Alice, "/mixed?ordering.by=field:born&ordering.direction=asc");

        Assert.DoesNotContain("secret value", page);
        Assert.DoesNotContain("Hidden", page);
        Assert.DoesNotContain(Mark, page);
        Assert.Equal("locked.md", PathsOf(page)[^1]);
    }

    [Fact]
    public async Task The_order_by_a_field_is_the_listings_everywhere()
    {
        _ = Tree.File("mixed/keep.md", "born:: b");
        _ = Tree.File("mixed/open.md", "born:: a");
        string[] ascending = ["mixed/open.md", "mixed/keep.md", "mixed/view.md", "locked.md"];

        string page = await PageAsync(Users.Alice, "/mixed?ordering.by=field:BORN&ordering.direction=asc");
        Assert.Equal(ascending, PathsOf(page));
        Assert.Contains("aria-sort=\"ascending\"", page);
        Assert.Equal(["mixed/keep.md", "mixed/open.md", "mixed/view.md", "locked.md"], PathsOf(await PageAsync(Users.Alice, "/mixed?ordering.by=field:born")));
        // A field that the list doesn't have, and a directory that is no list: by name
        Assert.Equal(["mixed/view.md", "mixed/open.md", "mixed/keep.md", "locked.md"], PathsOf(await PageAsync(Users.Alice, "/mixed?ordering.by=field:other")));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs?ordering.by=field:born"));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.GetAsync(Users.Alice, "/mixed?ordering.by=field:"));

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/mixed?preferences", """{ "ordering": { "by": "field:born", "direction": "asc" } }"""));
        RunnerAnswer answer = (await RunnerAnswer.ReadAsync(await Client.GetAsync(Users.Alice, "/mixed?runner=./"), Cancellation))!;
        Assert.Equal(["open.md", "keep.md", "view.md"], answer.Results.Select(result => result.Name));
    }

    [Fact]
    public async Task Values_are_shown_and_ordered_by_their_types()
    {
        _ = Tree.File("mixed/" + ListDefinitions.FileName, ListDefinitions.Of("""
            "size": { "type": "int", "max": 100 }, "size2": { "type": "choice", "values": ["small", "large"] }, "done": "bool", "code": "string"
            """));
        _ = Tree.File("mixed/open.md", "size:: 10\nsize2:: large\ndone:: true\ncode:: **a**");
        _ = Tree.File("mixed/view.md", "size:: 9\nsize2:: small\ndone:: perhaps\ncode:: <b>");
        _ = Tree.File("mixed/keep.md", "size:: 101\nsize2:: medium");
        string page = await PageAsync(Users.Alice, "/mixed?ordering.by=field:size&ordering.direction=asc");

        Assert.Equal([("mixed/view.md", "9, small, perhaps, &lt;b&gt;"), ("mixed/open.md", "10, large, , **a**"), ("mixed/keep.md", "101, medium, , "), ("locked.md", "")],
            RowsOf(page));
        Assert.Single(Regex.Matches(page, "fa-check\" role=\"img\" aria-label=\"true\""));
        Assert.Matches("value-that-does-not-fit\"[^>]*>101<", page);
        Assert.Equal("mixed/view.md", PathsOf(await PageAsync(Users.Alice, "/mixed?ordering.by=field:size2&ordering.direction=asc"))[0]);
    }

    [Fact]
    public async Task What_is_saved_renamed_and_copied_is_in_the_table_at_once()
    {
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/mixed/open.md", "born:: 1990"));
        Assert.Contains(("mixed/open.md", "1990, "), RowsOf(await PageAsync(Users.Alice)));

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/mixed/open.md?rename=john.md"));
        Assert.Contains(("mixed/john.md", "1990, "), RowsOf(await PageAsync(Users.Alice)));

        _ = Tree.File("docs/a.md", "born:: 1985");
        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "copy", "mixed", "docs/a.md"));
        Assert.Contains(("mixed/a.md", "1985, "), RowsOf(await PageAsync(Users.Alice)));
    }

    [Fact]
    public async Task A_directory_that_becomes_a_list_shows_the_values_its_files_had()
    {
        _ = Tree.File("docs/a.md", "phone:: 123");
        Assert.DoesNotContain("item-table-frame", await PageAsync(Users.Admin, "/docs"));

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs?listdef", ListDefinitions.Of("\"phone\": \"line\"")));
        Assert.Equal([("docs/a.md", "123")], RowsOf(await PageAsync(Users.Admin, "/docs")));
        // What is no field any more is no column
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs?listdef", ListDefinitions.Of("\"mobile\": \"line\"")));
        Assert.Equal([("docs/a.md", "")], RowsOf(await PageAsync(Users.Admin, "/docs")));
    }

    [Fact]
    public async Task Only_who_may_change_an_item_sees_that_it_does_not_follow_the_definition()
    {
        _ = Tree.File("mixed/open.md", "phone:: 1");
        _ = Tree.File("mixed/view.md", "phone:: 1");
        Assert.Single(Regex.Matches(await PageAsync(Users.Alice), Mark));
        Assert.DoesNotContain(Mark, await PageAsync(Users.Bob));
    }

    [Fact]
    public async Task Values_are_Markdown_for_who_looks_at_them()
    {
        _ = Tree.File("mixed/open.md", """
            born:: **1990** <script>alert(1)</script>
            pet:: ./view.md
            pet:: /mixed/locked.md
            pet:: ![[./view.md]]
            """);
        _ = Tree.File("mixed/view.md", "# The other\n\nText of the other");
        string page = await PageAsync(Users.Alice);

        Assert.Contains("<strong>1990</strong>", page);
        Assert.DoesNotContain("<script>alert", page);
        Assert.Matches(@"reference-cards[^""]*\.js", page); // (its address has a fingerprint in it)
        // A file of several lines isn't put in place in a cell
        Assert.DoesNotContain("Text of the other", page);
        Assert.Matches("""class="reference[^>]*href="/mixed/view.md"|href="/mixed/view.md"[^>]*class="reference""", page);
        Assert.DoesNotContain("href=\"/mixed/locked.md\"", page);
    }

    [Fact]
    public async Task What_a_keyword_or_a_path_puts_in_place_is_shown_if_it_is_a_single_line()
    {
        Tree.Keywords("mixed", Cfg.Keywords("", ("dot.md", "{ \"name\": \"DOT\", \"type\": \"inplace\", \"includeWhitespace\": false, \"inplaceColor\": \"#c2185b\" }"),
            ("lines.md", "{ \"name\": \"LINES\", \"type\": \"inplace\" }")));
        _ = Tree.File("mixed/dot.md", "\n·\n");
        _ = Tree.File("mixed/lines.md", "one\n\ntwo\n");
        _ = Tree.File("mixed/field.md", "born:: 1\n");
        _ = Tree.File("mixed/locked.md", "secret");
        _ = Tree.File("mixed/open.md", "born:: Paris DOT 1990\npet:: LINES\npet:: ./lines.md:inplace\npet:: ./locked.md:inplace\npet:: ./field.md:inplace\n");
        string page = await PageAsync(Users.Alice);

        Assert.Matches("Paris<span style=\"[^\"]*#c2185b[^\"]*\" class=\"reference-colored\">·</span>1990", page);
        Assert.Matches("<a href=\"/mixed/lines.md\"[^>]*>LINES</a>", page);
        Assert.Matches("<a href=\"/mixed/lines.md\"[^>]*>./lines.md</a>", page);
        // What would be read as something else by itself, and what may not be read
        Assert.Matches("<a href=\"/mixed/field.md\"[^>]*>./field.md</a>", page);
        Assert.DoesNotContain("secret", page);
    }

    [Fact]
    public async Task A_text_is_a_column_and_every_cell_says_where_it_is_written()
    {
        _ = Tree.File("docs/list/" + ListDefinitions.FileName, ListDefinitions.Of("""
            "about": { "type": "text", "overflow": "scroll" }, "born": "line"
            """));
        _ = Tree.File("docs/list/a.md", "# A\n\nabout::\n\nOne\n\nTwo\n::\nborn::\n");
        _ = Tree.File("docs/list/b.md", "");
        string page = await PageAsync(Users.Alice, "/docs/list?ordering.by=name&ordering.direction=asc");

        Assert.Equal([("docs/list/a.md", "One|Two, "), ("docs/list/b.md", ", ")], RowsOf(page));
        Assert.Contains("item-value-scroll\" data-edit-line=\"5\" data-edit-column=\"1\"", page);
        Assert.Contains("data-edit-line=\"5\" data-edit-column=\"1\" data-edit-last-line=\"7\"", page);
        // An empty field, and an item without the field
        Assert.Contains("<td class=\"item-value item-value-cut\" data-edit-line=\"9\" data-edit-column=\"7\">", page);
        Assert.Contains("<td class=\"item-value item-value-cut\" data-edit-line=\"\" data-edit-column=\"\">", page);
    }

    [Fact]
    public async Task Pinned_items_come_first_in_every_order_with_a_mark_and_new_ones_are_made_above_the_table()
    {
        _ = Tree.File("mixed/keep.md", "born:: 1");
        _ = Tree.File("mixed/view.md", "born:: 2");
        _ = Tree.File("mixed/open.md", "born:: 3");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/mixed/view.md?preferences", """{ "pinned": true }"""));

        string page = await PageAsync(Users.Alice, "/mixed?ordering.by=field:born&ordering.direction=asc");
        Assert.Equal([("mixed/view.md", "2, "), ("mixed/keep.md", "1, "), ("mixed/open.md", "3, "), ("locked.md", "")], RowsOf(page));
        Assert.DoesNotContain("pinned-group", page);
        Assert.Single(Regex.Matches(page, "data-pin-mark"));
        Assert.True(page.IndexOf("?create=file", StringComparison.Ordinal) < page.IndexOf("items-group", StringComparison.Ordinal));
        Assert.DoesNotContain("data-pin-mark", await PageAsync(Users.Bob));
    }

    [Fact]
    public async Task An_item_that_is_nested_too_deeply_to_be_rendered_is_shown_as_it_is_written()
    {
        string nested = string.Concat(Enumerable.Repeat("[", 400)) + "a" + string.Concat(Enumerable.Repeat("](b)", 400));
        _ = Tree.File("mixed/open.md", string.Concat(Enumerable.Repeat("> ", 300)) + "a\n\nborn:: " + nested + "\n");
        _ = Tree.File("mixed/keep.md", "born:: **1990**");
        string page = await PageAsync(Users.Alice);

        Assert.Contains("mixed/open.md", PathsOf(page));
        Assert.Contains("<strong>1990</strong>", page);
    }

    [Fact]
    public async Task A_list_is_listed_apart_only_for_who_may_open_it()
    {
        _ = Tree.File("vault/" + ListDefinitions.FileName, ListDefinitions.Of(""));
        string alices = await PageAsync(Users.Alice, "/");
        Assert.Equal(["mixed"], PathsOf(alices, "lists"));
        Assert.Contains("vault", PathsOf(alices, "directories"));
        Assert.Equal(["vault", "mixed"], PathsOf(await PageAsync(Users.Carol, "/"), "lists"));

        // An invalid definition makes no list
        _ = Tree.File("mixed/" + ListDefinitions.FileName, "{");
        Assert.DoesNotContain("lists-group", await PageAsync(Users.Alice, "/"));
        Assert.DoesNotContain("items-group", await PageAsync(Users.Alice));
    }
}
