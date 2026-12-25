using System.Net;

namespace Notes.Tests.Integration.Lists;

/// <summary>The items of a list (docs/usage/lists.md): how they are made, shown, and whether they follow the definition.</summary>
public sealed class ItemTests : IntegrationTest
{
    private const string Notice = "id=\"item-problems\"";

    public ItemTests(NotesAppFactory app) : base(app)
        => _ = Tree.File("docs/" + ListDefinitions.FileName, ListDefinitions.Of("""
            "born": { "type": "line", "title": "Birthday", "required": true }, "about": "text"
            """));

    [Fact]
    public async Task A_new_file_has_the_fields_and_opens_where_its_name_is_written()
    {
        HttpResponseMessage created = await Client.PostAsync(Users.Alice, "/docs?create=file");

        await AssertStatus(HttpStatusCode.Redirect, created);
        string location = created.Headers.Location!.ToString();
        Assert.EndsWith(".md?edit#line=1&column=3", location);
        Assert.Equal("# \n\nborn:: \n\nabout::\n\n::\n", Tree.Read(location[1..location.IndexOf('?')]));
        // Only directly in the list
        location = (await Client.PostAsync(Users.Alice, "/docs/nested?create=file")).Headers.Location!.ToString();
        Assert.Equal("", Tree.Read(location[1..location.IndexOf('?')]));
    }

    [Fact]
    public async Task An_item_that_does_not_follow_the_definition_is_saved_and_told_to_who_may_change_it()
    {
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/a.md", "# John\n\nborn::\nphone:: 1\n"));

        foreach (string address in new[] { "/docs/a.md", "/docs/a.md?edit" })
        {
            string page = await BodyOf(await Client.GetAsync(Users.Alice, address));
            Assert.Contains(Notice, page);
            Assert.Contains("data-line=\"3\"", page);
            Assert.Contains("data-line=\"4\"", page);
            Assert.DoesNotContain(Notice, await BodyOf(await Client.GetAsync(Users.Bob, address)));
            Assert.DoesNotContain(Notice, await BodyOf(await Client.GetAsync(Users.Anonymous, address)));
        }
        Assert.DoesNotContain(Notice, await BodyOf(await Client.GetAsync(Users.Alice, "/docs/nested/b.md")));
    }

    [Fact]
    public async Task What_is_written_is_checked_without_saving_it()
    {
        HttpResponseMessage wrong = await Client.PostAsync(Users.Alice, "/docs/a.md?itemProblems", "\nborn::");
        await AssertStatus(HttpStatusCode.OK, wrong);
        Assert.Contains("data-line=\"2\"", await BodyOf(wrong));
        Assert.DoesNotContain("data-line", await BodyOf(await Client.PostAsync(Users.Alice, "/docs/a.md?itemProblems", "born:: 1990")));
        Assert.Equal("a", Tree.Read("docs/a.md"));

        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Bob, "/docs/a.md?itemProblems", "x"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.PostAsync(Users.Alice, "/vault/secret.md?itemProblems", "x"));

        // The file as it is now
        Assert.Contains("data-line=\"1\"", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/a.md?fragment=item-problems")));
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Bob, "/docs/a.md?fragment=item-problems"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/docs/nested/b.md?fragment=item-problems"));
    }

    [Fact]
    public async Task Fields_are_shown_by_their_titles_of_the_list_each_file_is_in()
    {
        _ = Tree.File("docs/a.md", "born:: 1990\n");
        _ = Tree.File("team/plan.md", "born:: 2000\n\n![[/docs/a.md]]\n");

        Assert.Contains(">Birthday</dt>", await BodyOf(await Client.GetAsync(Users.Bob, "/docs/a.md")));
        string page = await BodyOf(await Client.GetAsync(Users.Alice, "/team/plan.md"));
        Assert.Contains(">born</dt>", page);
    }
}
