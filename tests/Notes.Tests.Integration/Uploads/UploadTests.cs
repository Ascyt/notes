using System.Net;

namespace Notes.Tests.Integration.Uploads;

/// <summary>Uploading files (security specification, Operations).</summary>
public sealed class UploadTests(NotesAppFactory app) : IntegrationTest(app)
{
    private async Task<string> StartUploadAsync(TestUser user, string directory)
    {
        HttpResponseMessage response = await Client.PostAsync(user, "/" + directory + "?upload=start");
        await AssertStatus(HttpStatusCode.OK, response);
        return await BodyOf(response);
    }

    private Task<HttpResponseMessage> ChunkAsync(TestUser user, string directory, string id, string name, long offset, bool last, string contents)
        => Client.PostBytesAsync(user, $"/{directory}?upload={id}&name={Uri.EscapeDataString(name)}&offset={offset}" + (last ? "&last" : ""), System.Text.Encoding.UTF8.GetBytes(contents));

    [Fact]
    public async Task Uploading_in_chunks()
    {
        string id = await StartUploadAsync(Users.Alice, "docs");

        await AssertStatus(HttpStatusCode.OK, await ChunkAsync(Users.Alice, "docs", id, "up.md", 0, false, "hello "));
        HttpResponseMessage last = await ChunkAsync(Users.Alice, "docs", id, "up.md", 6, true, "world");

        await AssertStatus(HttpStatusCode.OK, last);
        Assert.Equal("docs/up.md", await BodyOf(last));
        Assert.Equal("hello world", Tree.Read("docs/up.md"));
    }

    [Fact]
    public async Task An_upload_never_overwrites()
    {
        string id = await StartUploadAsync(Users.Alice, "docs");

        HttpResponseMessage response = await ChunkAsync(Users.Alice, "docs", id, "a.md", 0, true, "new");

        Assert.Equal("docs/a (1).md", await BodyOf(response));
        Assert.Equal("a", Tree.Read("docs/a.md"));
    }

    [Fact]
    public async Task Uploading_needs_read_on_the_directory_and_create_on_the_file()
    {
        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Alice, "/vault?upload=start"));

        string shelf = await StartUploadAsync(Users.Alice, "shelf");
        await AssertStatus(HttpStatusCode.Forbidden, await ChunkAsync(Users.Alice, "shelf", shelf, "x.md", 0, true, "x"));

        string bob = await StartUploadAsync(Users.Bob, "docs");
        await AssertStatus(HttpStatusCode.Forbidden, await ChunkAsync(Users.Bob, "docs", bob, "x.md", 0, true, "x"));

        Assert.False(Tree.Exists("shelf/x.md"));
        Assert.False(Tree.Exists("docs/x.md"));
    }

    [Fact]
    public async Task Anonymous_users_can_not_upload()
    {
        string before = Tree.Snapshot();

        HttpResponseMessage response = await Client.PostAsync(Users.Anonymous, "/docs?upload=start");

        await AssertStatus(HttpStatusCode.Forbidden, response);
        Assert.NotEmpty(await BodyOf(response));
        Assert.Equal(before, Tree.Snapshot());
    }

    [Fact]
    public async Task The_name_the_file_actually_gets_is_checked_again()
    {
        // open.md is taken, so the upload becomes "open (1).md", which team may not create
        Tree.Config("mixed", Cfg.Folder(Cfg.Perms(), ("open (1).md", Cfg.Perms(cdDeny: ["g:team"]))));
        string id = await StartUploadAsync(Users.Alice, "mixed");

        HttpResponseMessage response = await ChunkAsync(Users.Alice, "mixed", id, "open.md", 0, true, "x");

        await AssertStatus(HttpStatusCode.Forbidden, response);
        Assert.False(Tree.Exists("mixed/open (1).md"));
        // ...and what was uploaded is gone
        Assert.Equal(HttpStatusCode.Conflict, (await ChunkAsync(Users.Alice, "mixed", id, "other.md", 0, true, "x")).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" a.md")]
    [InlineData("a.md ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("../escape.md")]
    [InlineData("..\\escape.md")]
    [InlineData("a/b.md")]
    [InlineData("_")]
    [InlineData(".config.json")]
    [InlineData(".CONFIG.JSON")]
    [InlineData("a.md.")]
    public async Task Invalid_names_are_refused(string name)
    {
        string before = Tree.Snapshot();
        string id = await StartUploadAsync(Users.Alice, "docs");

        await AssertStatus(HttpStatusCode.BadRequest, await ChunkAsync(Users.Alice, "docs", id, name, 0, true, """{ "perms": { "inherit": false, "rwAllow": ["u:alice"] }, "files": [] }"""));

        Assert.Equal(before, Tree.Snapshot());
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(App.NotesDir)!, "escape.md")));
    }

    /// <summary>On Windows, "x." and "x " name the same file as "x". No such spelling may lead to a configuration file.</summary>
    [Theory]
    [InlineData(".config.json.")]
    [InlineData(".config.json..")]
    [InlineData(".config.json. .")]
    public async Task No_other_spelling_of_the_configuration_file_can_be_uploaded(string name)
    {
        string id = await StartUploadAsync(Users.Alice, "docs");

        _ = await ChunkAsync(Users.Alice, "docs", id, name, 0, true, """{ "perms": { "inherit": false, "rwAllow": ["u:alice"], "cdAllow": ["u:alice"] }, "files": [] }""");

        Assert.Null(Tree.ReadConfig("docs"));
        // ...and so nothing about who may do what in docs changed
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Carol, "/docs"));
    }

    [Fact]
    public async Task The_upload_of_another_user_can_not_be_continued_or_aborted()
    {
        string id = await StartUploadAsync(Users.Alice, "docs");
        _ = await ChunkAsync(Users.Alice, "docs", id, "mine.md", 0, false, "alice's ");

        await AssertStatus(HttpStatusCode.Conflict, await ChunkAsync(Users.Carol, "docs", id, "mine.md", 8, true, "evil"));
        _ = await Client.PostAsync(Users.Carol, $"/docs?upload={id}&abort");

        HttpResponseMessage last = await ChunkAsync(Users.Alice, "docs", id, "mine.md", 8, true, "upload");
        await AssertStatus(HttpStatusCode.OK, last);
        Assert.Equal("alice's upload", Tree.Read("docs/mine.md"));
    }

    /// <summary>Aborting is best effort (the page sends it when an upload fails), so an upload that is gone already is no error of the server.</summary>
    [Fact]
    public async Task Aborting_an_upload_that_does_not_exist_is_not_a_server_error()
        => await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Carol, $"/docs?upload={Guid.NewGuid():N}&abort"));

    [Theory]
    [InlineData("?upload=not-a-guid&name=x.md&offset=0&last", HttpStatusCode.BadRequest)]
    [InlineData("?upload=../../x&name=x.md&offset=0&last", HttpStatusCode.BadRequest)]
    [InlineData("?upload=00000000000000000000000000000001&name=x.md&offset=-1&last", HttpStatusCode.BadRequest)]
    [InlineData("?upload=00000000000000000000000000000001&name=x.md&offset=x&last", HttpStatusCode.BadRequest)]
    [InlineData("?upload=00000000000000000000000000000001&name=x.md&offset=0&last", HttpStatusCode.Conflict)]
    public async Task Malformed_chunks_are_refused(string query, HttpStatusCode expected)
        => await AssertStatus(expected, await Client.PostBytesAsync(Users.Alice, "/docs" + query, [1]));

    [Fact]
    public async Task A_chunk_that_leaves_a_gap_is_refused()
    {
        string id = await StartUploadAsync(Users.Alice, "docs");
        _ = await ChunkAsync(Users.Alice, "docs", id, "x.md", 0, false, "abc");

        await AssertStatus(HttpStatusCode.Conflict, await ChunkAsync(Users.Alice, "docs", id, "x.md", 100, true, "x"));
    }

    [Fact]
    public async Task Uploading_into_a_file_is_not_a_thing()
        => await AssertStatus(HttpStatusCode.NotFound, await Client.PostAsync(Users.Alice, "/docs/a.md?upload=start"));

    [Fact]
    public async Task An_uploaded_file_gets_an_entry_in_the_configuration_of_its_folder()
    {
        string id = await StartUploadAsync(Users.Alice, "mixed");
        _ = await ChunkAsync(Users.Alice, "mixed", id, "new.md", 0, true, "x");

        Assert.Contains("new.md", Tree.ReadConfig("mixed"));
    }
}
