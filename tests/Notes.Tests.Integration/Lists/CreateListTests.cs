using System.Net;
using System.Text;
using Notes.Features.Lists;

namespace Notes.Tests.Integration.Lists;

/// <summary>
/// Creating a directory that is a list (<c>?create=list</c>, docs/usage/organizing.md, Creating something else), and that one created with the plus
/// is none.
/// </summary>
public sealed class CreateListTests : IntegrationTest
{
    private static readonly string People = ListDefinitions.Of("\"born\": \"line\", \"phone\": \"line\"");

    /// <summary>Alice may configure /docs, Bob may only create there.</summary>
    public CreateListTests(NotesAppFactory app) : base(app)
    {
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(configAllow: ["u:alice"], rwAllow: ["u:alice", "u:bob"], cdAllow: ["u:alice", "u:bob"])));
        _ = Tree.File("docs/people/" + ListDefinitions.FileName, People);
    }

    private Task<HttpResponseMessage> CreateAsync(TestUser user, string address, string? fieldsFrom)
        => Client.PostJsonAsync(user, address + "?create=list", new { fieldsFrom });

    private static string AddressOf(HttpResponseMessage created) => created.Headers.Location!.ToString();

    private string? DefinitionIn(string address)
        => Tree.IsFile(address[1..] + "/" + ListDefinitions.FileName) ? Tree.Read(address[1..] + "/" + ListDefinitions.FileName) : null;

    [Fact]
    public async Task In_a_list_whoever_may_create_can_take_its_fields()
    {
        HttpResponseMessage created = await CreateAsync(Users.Bob, "/docs/people", "..");
        await AssertStatus(HttpStatusCode.Redirect, created);
        HttpResponseMessage below = await CreateAsync(Users.Bob, AddressOf(created), "..");
        await AssertStatus(HttpStatusCode.Redirect, below);

        foreach (string directory in new[] { AddressOf(created), AddressOf(below) })
        {
            Assert.Equal(ListDefinitionSchema.DefinitionFromAbove, DefinitionIn(directory));
            HttpResponseMessage item = await Client.PostAsync(Users.Bob, directory + "?create=file");
            Assert.Contains("born:: \nphone:: \n", Tree.Read(AddressOf(item)[1..].Split('?')[0]));
        }
        // It gives them no way to change the definition
        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Bob, AddressOf(created) + "?listdef", People));
    }

    [Fact]
    public async Task Everything_else_needs_the_permission_to_define_a_list_and_makes_nothing_without_it()
    {
        string before = Tree.Snapshot();

        // (The same as "..", but a path of their own)
        foreach (string? fieldsFrom in new[] { null, "", "../", "../../people", "/docs/people" })
            await AssertStatus(HttpStatusCode.Forbidden, await CreateAsync(Users.Bob, "/docs/people", fieldsFrom));
        // (/docs is no list)
        await AssertStatus(HttpStatusCode.Forbidden, await CreateAsync(Users.Bob, "/docs", ".."));

        Assert.Equal(before, Tree.Snapshot());
    }

    [Theory]
    [InlineData("/docs/people")]
    [InlineData("../people")]
    public async Task The_fields_are_those_of_any_list(string fieldsFrom)
    {
        HttpResponseMessage created = await CreateAsync(Users.Alice, "/docs", fieldsFrom);

        await AssertStatus(HttpStatusCode.Redirect, created);
        Assert.Equal(ListDefinitionSchema.DefinitionFrom(fieldsFrom), DefinitionIn(AddressOf(created)));
        _ = Tree.File(AddressOf(created)[1..] + "/rex.md", "born:: 2020\n");
        Assert.Contains("ordering.by=field:born", WebUtility.UrlDecode(WebUtility.HtmlDecode(await BodyOf(await Client.GetAsync(Users.Alice, AddressOf(created))))));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Without_a_path_an_ordinary_directory_is_made_and_its_definition_opens(string? fieldsFrom)
    {
        HttpResponseMessage created = await CreateAsync(Users.Alice, "/docs", fieldsFrom);

        await AssertStatus(HttpStatusCode.Redirect, created);
        Assert.EndsWith("?listdef", AddressOf(created));
        Assert.Null(DefinitionIn(AddressOf(created).Split('?')[0]));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, AddressOf(created)));
    }

    [Fact]
    public async Task A_path_that_cannot_be_used_is_answered_the_same_whatever_is_wrong_and_makes_nothing()
    {
        _ = Tree.File("vault/list/" + ListDefinitions.FileName, People);
        string before = Tree.Snapshot();

        HashSet<string> answers = [];
        // Not there, no list, not to be opened, no path at all
        foreach (string fieldsFrom in new[] { "/docs/missing", "/docs/nested", "/vault/list", "..", "../../../..", "a\"b", "a//b" })
        {
            HttpResponseMessage response = await CreateAsync(Users.Alice, "/docs", fieldsFrom);
            await AssertStatus(HttpStatusCode.BadRequest, response);
            _ = answers.Add((await BodyOf(response)).Replace(fieldsFrom, "<path>"));
        }

        _ = Assert.Single(answers);
        Assert.Equal(before, Tree.Snapshot());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "fieldsFrom": 1 }""")]
    [InlineData("null")]
    [InlineData("")]
    public async Task Any_other_body_is_refused_and_makes_nothing(string json)
    {
        string before = Tree.Snapshot();

        await AssertStatus(HttpStatusCode.BadRequest, await Client.SendAsync(Users.Alice, HttpMethod.Post, "/docs/people?create=list",
            new StringContent(json, Encoding.UTF8, "application/json")));

        Assert.Equal(before, Tree.Snapshot());
    }

    [Fact]
    public async Task It_needs_what_creating_a_directory_needs()
    {
        await AssertStatus(HttpStatusCode.Forbidden, await CreateAsync(Users.Nobody, "/docs/people", ".."));
        await AssertStatus(HttpStatusCode.Forbidden, await CreateAsync(Users.Anonymous, "/docs/people", ".."));
        await AssertStatus(HttpStatusCode.Forbidden, await CreateAsync(Users.Alice, "/vault", ""));
    }

    [Fact]
    public async Task A_directory_created_with_the_plus_is_an_ordinary_one_in_a_list_too()
    {
        HttpResponseMessage created = await Client.PostAsync(Users.Alice, "/docs/people?create=directory");

        await AssertStatus(HttpStatusCode.Redirect, created);
        Assert.Null(DefinitionIn(AddressOf(created)));
    }
}
