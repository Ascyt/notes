using System.Net;
using Notes.Features.Helpers;

namespace Notes.Tests.Integration.Entries;

/// <summary>Creating files and directories (security specification, Operations).</summary>
public sealed class CreateTests(NotesAppFactory app) : IntegrationTest(app)
{
    private string NextName(string extension = ".md") => App.Time.GetLocalNow().ToString("yyyy-MM-dd_HH-mm") + extension;

    [Fact]
    public async Task Creating_a_file_and_a_directory()
    {
        HttpResponseMessage file = await Client.PostAsync(Users.Alice, "/docs?create=file");
        HttpResponseMessage again = await Client.PostAsync(Users.Alice, "/docs?create=file");
        HttpResponseMessage directory = await Client.PostAsync(Users.Alice, "/docs?create=directory");

        await AssertStatus(HttpStatusCode.Redirect, file);
        // A new file opens in the editor, a new directory is just opened
        Assert.Equal("/docs/" + NextName() + "?edit", file.Headers.Location?.ToString());
        Assert.Equal("/docs/" + NextName("_1.md") + "?edit", again.Headers.Location?.ToString());
        Assert.Equal("/docs/" + NextName(""), directory.Headers.Location?.ToString());
        Assert.True(Tree.IsFile("docs/" + NextName()));
        Assert.True(Tree.IsDirectory("docs/" + NextName("")));
    }

    [Fact]
    public async Task A_new_file_gets_an_entry_in_the_configuration_of_its_folder()
    {
        _ = await Client.PostAsync(Users.Alice, "/mixed?create=file");

        Assert.Contains(NextName(), Tree.ReadConfig("mixed"));
    }

    [Fact]
    public async Task Creating_needs_create_on_the_new_path_and_read_on_the_directory()
    {
        await AssertStatus(HttpStatusCode.Redirect, await Client.PostAsync(Users.Alice, "/drop?create=file"));
        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Alice, "/shelf?create=file"));
        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Bob, "/docs?create=file"));
        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Anonymous, "/docs?create=directory"));
        // Known, but alice may not read it: creating would tell her which names are taken
        HttpResponseMessage vault = await Client.PostAsync(Users.Alice, "/vault?create=file");
        await AssertStatus(HttpStatusCode.Forbidden, vault);
        // Told why, without naming anything inside
        Assert.NotEmpty(await BodyOf(vault));

        Assert.Equal(new[] { "existing.md", NextName() }.Order(), Directory.GetFiles(Tree.Physical("drop")).Select(Path.GetFileName).Where(n => !PathService.IsSettingsFile(n!)).Order());
        Assert.Single(Directory.GetFileSystemEntries(Tree.Physical("shelf")), p => !PathService.IsSettingsFile(Path.GetFileName(p)));
        Assert.Equal(4, Directory.GetFileSystemEntries(Tree.Physical("vault")).Length);
    }

    [Fact]
    public async Task The_exact_new_path_is_checked_not_just_the_directory()
    {
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(), (NextName(), Cfg.Perms(cdDeny: ["g:team"]))));

        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Alice, "/docs?create=file"));
        Assert.False(Tree.Exists("docs/" + NextName()));
    }

    [Theory]
    [InlineData("/docs?create=link")]
    [InlineData("/docs?create=")]
    [InlineData("/docs?create=FILE")]
    public async Task Unknown_kinds_are_refused(string url)
        => await AssertStatus(HttpStatusCode.BadRequest, await Client.PostAsync(Users.Alice, url));

    [Fact]
    public async Task Creating_in_a_file_is_not_a_thing()
        => await AssertStatus(HttpStatusCode.NotFound, await Client.PostAsync(Users.Alice, "/docs/a.md?create=file"));
}
