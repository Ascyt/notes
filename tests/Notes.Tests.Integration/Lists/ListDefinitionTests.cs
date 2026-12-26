using System.Net;
using System.Text;

namespace Notes.Tests.Integration.Lists;

/// <summary>The definition of a list, <c>?listdef</c> (docs/administration/lists.md; security specification, The definition of a list).</summary>
public sealed class ListDefinitionTests(NotesAppFactory app) : IntegrationTest(app)
{
    private const string File = "docs/" + ListDefinitions.FileName;
    private static readonly string Definition = ListDefinitions.Of("\"born\": \"line\" // when\n");

    /// <summary>Lets alice change the configuration of docs, and with it its definition.</summary>
    private void LetAliceConfigure() => Tree.Config("docs", Cfg.Folder(Cfg.Perms(configAllow: ["u:alice"])));

    [Fact]
    public async Task Whoever_may_change_the_configuration_makes_changes_and_deletes_it()
    {
        LetAliceConfigure();
        string page = await BodyOf(await Client.GetAsync(Users.Alice, "/docs?listdef"));
        Assert.Contains("id=\"save-button\"", page);
        Assert.False(Tree.Exists(File));

        HttpResponseMessage saved = await Client.PostAsync(Users.Alice, "/docs?listdef", Definition.Replace("\n", "\r\n"));
        await AssertStatus(HttpStatusCode.OK, saved);
        // As it was sent, but for how the lines end
        Assert.Equal(Definition, Tree.Read(File));

        await AssertStatus(HttpStatusCode.NoContent, await Client.DeleteAsync(Users.Alice, "/docs?listdef"));
        Assert.False(Tree.Exists(File));
        Assert.Equal("a", Tree.Read("docs/a.md"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.DeleteAsync(Users.Alice, "/docs?listdef"));
    }

    [Fact]
    public async Task Whoever_may_open_the_directory_reads_it_and_where_there_is_none_it_is_not_there_for_them()
    {
        foreach (TestUser user in new[] { Users.Alice, Users.Bob, Users.Anonymous })
        {
            await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(user, "/docs?listdef"));
            await AssertStatus(HttpStatusCode.NotFound, await Client.PostAsync(user, "/docs?listdef", Definition));
            await AssertStatus(HttpStatusCode.NotFound, await Client.DeleteAsync(user, "/docs?listdef"));
            Assert.DoesNotContain("list-definition-button", await BodyOf(await Client.GetAsync(user, "/docs")));
        }

        _ = Tree.File(File, Definition);
        foreach (TestUser user in new[] { Users.Alice, Users.Bob, Users.Anonymous })
        {
            HttpResponseMessage page = await Client.GetAsync(user, "/docs?listdef");
            await AssertStatus(HttpStatusCode.OK, page);
            Assert.DoesNotContain("id=\"save-button\"", await BodyOf(page));
            Assert.Contains("list-definition-button", await BodyOf(await Client.GetAsync(user, "/docs")));
            await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(user, "/docs?listdef", Definition + " "));
            await AssertStatus(HttpStatusCode.Forbidden, await Client.DeleteAsync(user, "/docs?listdef"));
            await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(user, "/docs?fragment=delete-list-definition"));
        }
        Assert.Equal(Definition, Tree.Read(File));
    }

    [Fact]
    public async Task A_directory_that_can_not_be_opened_tells_nothing_of_its_definition()
    {
        _ = Tree.File("vault/" + ListDefinitions.FileName, Definition);
        _ = Tree.File("vault/inner/" + ListDefinitions.FileName, Definition);

        foreach (string address in new[] { "/vault?listdef", "/vault/inner?listdef", "/mixed/closed?listdef" })
        {
            await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, address));
            await AssertStatus(HttpStatusCode.NotFound, await Client.PostAsync(Users.Alice, address, Definition));
            await AssertStatus(HttpStatusCode.NotFound, await Client.DeleteAsync(Users.Alice, address));
        }
    }

    [Fact]
    public async Task A_file_has_none()
    {
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Admin, "/docs/a.md?listdef"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.PostAsync(Users.Admin, "/docs/a.md?listdef", Definition));
        await AssertStatus(HttpStatusCode.NotFound, await Client.DeleteAsync(Users.Admin, "/docs/a.md?listdef"));
    }

    [Fact]
    public async Task What_is_wrong_changes_nothing()
    {
        _ = Tree.File(File, Definition);

        HttpResponseMessage invalid = await Client.PostAsync(Users.Admin, "/docs?listdef", ListDefinitions.Of("\"born\": \"date\""));
        await AssertStatus(HttpStatusCode.BadRequest, invalid);
        Assert.Contains("fields.born", await BodyOf(invalid));
        await AssertStatus(HttpStatusCode.BadRequest,
            await Client.PostBytesAsync(Users.Admin, "/docs?listdef", [.. Encoding.UTF8.GetBytes(Definition), 0xFF]));
        await AssertStatus(HttpStatusCode.RequestEntityTooLarge,
            await Client.PostAsync(Users.Admin, "/docs?listdef", Definition + new string(' ', 1024 * 1024)));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.PostAsync(Users.Admin, "/docs?listdef", Definition, antiforgery: false));

        Assert.Equal(Definition, Tree.Read(File));
    }

    [Fact]
    public async Task It_is_one_view_of_the_directory_and_not_of_an_earlier_state()
    {
        await AssertStatus(HttpStatusCode.BadRequest, await Client.GetAsync(Users.Admin, "/docs?listdef&config"));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.GetAsync(Users.Admin, "/docs?listdef&before=2020-01-01T00:00:00Z"));
    }

    [Fact]
    public async Task An_invalid_one_is_told_only_to_who_may_change_it()
    {
        LetAliceConfigure();
        _ = Tree.File(File, "{");

        Assert.Contains("id=\"invalid-list-definition\"", await BodyOf(await Client.GetAsync(Users.Alice, "/docs")));
        HttpResponseMessage forBob = await Client.GetAsync(Users.Bob, "/docs");
        await AssertStatus(HttpStatusCode.OK, forBob);
        Assert.DoesNotContain("invalid-list-definition", await BodyOf(forBob));
        // Nothing is closed by it
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Bob, "/docs/a.md"));
        // (It is there to be repaired, as it is)
        Assert.Contains("id=\"config-warning\"", await BodyOf(await Client.GetAsync(Users.Alice, "/docs?listdef")));
    }

    [Fact]
    public async Task The_file_is_no_entry()
    {
        _ = Tree.File(File, Definition);

        foreach (TestUser user in new[] { Users.Alice, Users.Admin })
        {
            Assert.DoesNotContain(ListDefinitions.FileName, WithoutUploadNames(await BodyOf(await Client.GetAsync(user, "/docs"))));
            foreach (string query in new[] { "", "?raw", "?download", "?edit", "?config" })
                await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(user, "/" + File + query));
            await AssertStatus(HttpStatusCode.NotFound, await Client.PostAsync(user, "/" + File, "{}"));
            HttpResponseMessage renamed = await Client.PostAsync(user, "/docs/a.md?rename=" + ListDefinitions.FileName);
            Assert.Equal(HttpStatusCode.BadRequest, renamed.StatusCode);
        }
        Assert.Equal(Definition, Tree.Read(File));
    }
}
