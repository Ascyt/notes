using System.Net;

namespace Notes.Tests.Integration;

/// <summary>Options in the address of a page (docs/preferences/layers.md, URL parameters): what is refused, and what a forced option allows.</summary>
public sealed class AddressOptionsTests(NotesAppFactory app) : IntegrationTest(app)
{
    /// <summary>Forced options for /docs, which keeps the permissions of the root.</summary>
    private void ForceInDocs(string forced)
        => Tree.Config("docs", $$"""
            { "version": "{{Cfg.Version}}", "perms": { "inherit": true }, "gitignore": false, "forcedOptions": {{forced}}, "files": [] }
            """);

    [Theory]
    [InlineData("?autoSave=false")]
    [InlineData("?autosave=true&ORDERING.BY=size&ordering.direction=asc")]
    [InlineData("?zoom=150&theme=null&editor=simple&openMarkdownIn=editor")]
    [InlineData("?downloadArchive.filetype=zip&downloadArchive.compressionLevel=0")]
    [InlineData("?lock=readonly")]
    public async Task Options_with_values_they_take_are_accepted(string query)
    {
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs" + query));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs/a.md" + query));
    }

    [Theory]
    [InlineData("?zoom=1000")]
    [InlineData("?zoom=155")]
    [InlineData("?autoSave=yes")]
    [InlineData("?lock=frozen")]
    [InlineData("?ordering.by=color")]
    [InlineData("?theme=")]
    public async Task A_value_an_option_doesnt_take_is_refused(string query)
        => await AssertStatus(HttpStatusCode.BadRequest, await Client.GetAsync(Users.Alice, "/docs" + query));

    [Fact]
    public async Task Options_the_address_cant_set_are_no_options_of_the_address()
        => await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs?displayName=x&pinned=true"));

    [Fact]
    public async Task A_path_the_user_may_not_know_of_answers_as_ever_whatever_its_options()
    {
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/docs/missing.md?zoom=1000"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Anonymous, "/team?zoom=1000"));
    }

    [Fact]
    public async Task A_forced_option_can_only_be_given_its_own_value_in_the_address()
    {
        ForceInDocs("""{ "theme": "light", "zoom": null }""");

        await AssertStatus(HttpStatusCode.BadRequest, await Client.GetAsync(Users.Alice, "/docs?theme=dark"));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.GetAsync(Users.Alice, "/docs/a.md?Theme=dark"));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.GetAsync(Users.Admin, "/docs?zoom=150"));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs?theme=light&zoom=null"));
        // Not forced above /docs
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/?theme=dark"));
    }

    [Fact]
    public async Task A_lock_the_configuration_forces_otherwise_is_left_out_rather_than_told_of()
    {
        ForceInDocs("""{ "lock": "readonly" }""");

        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs?lock=null"));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Bob, "/docs?lock=locked"));
    }
}
