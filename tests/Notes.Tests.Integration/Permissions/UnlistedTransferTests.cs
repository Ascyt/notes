using System.Net;

namespace Notes.Tests.Integration.Permissions;

/// <summary>
/// What isn't listed for a user, inside what they download, copy, move or delete: not in a download or a copy, left where it is by a move,
/// deleted with the rest, all without a word. Admins, and a download or copy of the unlisted entry itself, get all of it.
/// (Security specification, "Listed".)
/// </summary>
public sealed class UnlistedTransferTests(NotesAppFactory app) : UnlistedTest(app)
{
    [Theory]
    [InlineData("alice")]
    [InlineData("anonymous")]
    public async Task A_zip_of_the_directory_leaves_out_what_isnt_listed(string userName)
    {
        UnlistSomeOfDocs();

        List<string> names = await ZipNamesAsync(await Client.GetAsync(HiddenEntriesTests.UserNamed(userName), "/docs?download"));

        Assert.DoesNotContain("a.md", names);
        if (userName == "alice")
            Assert.DoesNotContain(names, name => name.StartsWith("nested", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_zip_of_the_unlisted_entry_itself_has_what_is_in_it_and_admins_get_everything()
    {
        UnlistSomeOfDocs();

        List<string> nested = await ZipNamesAsync(await Client.GetAsync(Users.Alice, "/docs/nested?download"));
        List<string> forAdmin = await ZipNamesAsync(await Client.GetAsync(Users.Admin, "/docs?download"));

        Assert.Contains("b.md", nested);
        Assert.Contains("a.md", forAdmin);
        Assert.Contains("nested/b.md", forAdmin);
    }

    [Fact]
    public async Task An_archive_of_the_directory_leaves_out_what_isnt_listed_without_saying_so()
    {
        UnlistSomeOfDocs();

        (PreparedArchiveDto prepared, byte[] bytes) = await PrepareAndDownloadAsync(Users.Alice, "/docs", "directory", "zip", "medium");
        Dictionary<string, string> contents = ZipContents(bytes);

        Assert.DoesNotContain(contents.Keys, name => name.EndsWith("a.md", StringComparison.Ordinal) || name.Contains("nested"));
        Assert.False(prepared.LeftOutUnreadable);
    }

    [Fact]
    public async Task A_copy_leaves_out_what_isnt_listed()
    {
        UnlistSomeOfDocs();

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "copy", "team", "docs"));

        Assert.False(Tree.Exists("team/docs/a.md"));
        Assert.False(Tree.Exists("team/docs/nested"));
        Assert.True(Tree.Exists("docs/a.md"));
    }

    [Fact]
    public async Task A_move_leaves_what_isnt_listed_where_it_is_still_unlisted()
    {
        UnlistSomeOfDocs();
        _ = Tree.File("docs/visible.md", "visible");

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "move", "team", "docs"));

        Assert.True(Tree.Exists("team/docs/visible.md"));
        Assert.False(Tree.Exists("team/docs/a.md"));
        Assert.False(Tree.Exists("team/docs/nested"));
        Assert.True(Tree.Exists("docs/a.md"));
        Assert.True(Tree.Exists("docs/nested/b.md"));
        Assert.False(Tree.Exists("docs/visible.md"));
        // With the configuration that keeps it unlisted (and without the entries of what went)
        string listing = await BodyOf(await Client.GetAsync(Users.Carol, "/docs"));
        Assert.DoesNotContain("href=\"/docs/a.md\"", listing);
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Carol, "/docs/a.md"));
        Assert.DoesNotContain("visible.md", Tree.Read("docs/.config.json"));
    }

    [Fact]
    public async Task A_delete_takes_what_isnt_listed_along()
    {
        UnlistSomeOfDocs();

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "delete", "", "docs"));

        Assert.False(Tree.Exists("docs"));
    }
}
