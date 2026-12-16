using System.Net;

namespace Notes.Tests.Integration.Requests;

/// <summary><c>null</c> in a list of a JSON body is refused like any other invalid body, and leaves nothing behind.</summary>
public sealed class NullInBodyTests(NotesAppFactory app) : IntegrationTest(app)
{
    private Task<HttpResponseMessage> PostAsync(TestUser user, string address, string json)
        => Client.SendAsync(user, HttpMethod.Post, address, new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

    [Theory]
    [InlineData("add")]
    [InlineData("remove")]
    public async Task In_the_paths_to_select(string action)
        => await AssertStatus(HttpStatusCode.BadRequest, await PostAsync(Users.Alice, "/?selection=" + action, """{"paths":["docs",null]}"""));

    [Fact]
    public async Task In_the_folders_to_keep_as_they_are_after_which_archives_can_still_be_made()
    {
        await AssertStatus(HttpStatusCode.BadRequest,
            await PostAsync(Users.Admin, "/docs?archive=directory", """{"format":"zip","compression":"store","asIs":[null]}"""));
        await AssertStatus(HttpStatusCode.OK,
            await PostAsync(Users.Admin, "/docs?archive=directory", """{"format":"zip","compression":"store"}"""));
    }
}
