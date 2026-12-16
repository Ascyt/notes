using System.Net;

namespace Notes.Tests.Integration.Permissions;

/// <summary>
/// Entries the permissions don't list (<c>listedDeny</c>): left out of the listings, opened by their address by whoever may read them, hidden
/// from whoever may not, and shown to admins who ask for them (<c>?showUnlisted</c>). (Security specification, "Known, openable, hidden".)
/// </summary>
public sealed class UnlistedEntriesTests(NotesAppFactory app) : UnlistedTest(app)
{
    [Theory]
    [InlineData("alice")]
    [InlineData("anonymous")]
    public async Task An_unlisted_entry_is_left_out_of_the_listing_but_opens_by_its_address(string userName)
    {
        TestUser user = HiddenEntriesTests.UserNamed(userName);
        UnlistSomeOfDocs();

        string listing = await BodyOf(await Client.GetAsync(user, "/docs"));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(user, "/docs/a.md"));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(user, "/docs/a.md?download"));

        Assert.DoesNotContain("href=\"/docs/a.md\"", listing);
        Assert.DoesNotContain("data-path=\"docs/a.md\"", listing);
    }

    [Fact]
    public async Task An_opened_unlisted_entry_and_its_unlisted_directories_are_marked_in_the_breadcrumb()
    {
        UnlistSomeOfDocs();

        string file = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/nested/b.md"));
        string listed = await BodyOf(await Client.GetAsync(Users.Alice, "/readme.md"));

        // nested (a parent) isn't listed, b.md is
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(file, "data-unlisted-mark"));
        Assert.DoesNotContain("data-unlisted-mark", listed);
    }

    [Fact]
    public async Task A_folder_that_isnt_listed_still_lists_what_its_own_entries_list()
    {
        UnlistSomeOfDocs();

        string docs = await BodyOf(await Client.GetAsync(Users.Alice, "/docs"));
        string nested = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/nested"));

        Assert.DoesNotContain("href=\"/docs/nested\"", docs);
        Assert.Contains("href=\"/docs/nested/b.md\"", nested);
    }

    [Fact]
    public async Task An_unlisted_entry_that_may_not_be_read_answers_like_a_missing_one()
    {
        Tree.Config("mixed", Cfg.Folder(Cfg.Perms(listedAllow: ["l"]), ("locked.md", Cfg.Perms(inherit: false, listedDeny: ["l"]))));

        string listing = await BodyOf(await Client.GetAsync(Users.Alice, "/mixed"));
        HttpResponseMessage locked = await Client.GetAsync(Users.Alice, "/mixed/locked.md");
        HttpResponseMessage missing = await Client.GetAsync(Users.Alice, "/mixed/missing.md");

        Assert.DoesNotContain("data-locked-entry=\"locked.md\"", listing);
        await AssertStatus(HttpStatusCode.NotFound, locked);
        await AssertStatus(missing.StatusCode, locked);
    }

    [Fact]
    public async Task A_selected_unlisted_entry_is_listed_marked_for_whoever_selected_it()
    {
        UnlistSomeOfDocs();
        _ = await SelectAsync(Users.Alice, "docs/a.md");

        string forAlice = await BodyOf(await Client.GetAsync(Users.Alice, "/docs"));
        string forCarol = await BodyOf(await Client.GetAsync(Users.Carol, "/docs"));

        Assert.Contains("href=\"/docs/a.md\"", forAlice);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(forAlice, "data-unlisted-mark"));
        Assert.DoesNotContain("href=\"/docs/a.md\"", forCarol);
    }

    [Fact]
    public async Task An_open_file_has_its_box_for_whoever_may_select()
    {
        _ = await SelectAsync(Users.Alice, "docs/a.md");

        string selected = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/a.md"));
        string other = await BodyOf(await Client.GetAsync(Users.Alice, "/readme.md"));
        string anonymous = await BodyOf(await Client.GetAsync(Users.Anonymous, "/readme.md"));

        Assert.Matches("id=\"select-entry-button\"[^>]*text-primary|text-primary[^>]*id=\"select-entry-button\"", selected);
        Assert.Contains("id=\"select-entry-button\"", other);
        Assert.DoesNotMatch("id=\"select-entry-button\"[^>]*text-primary|text-primary[^>]*id=\"select-entry-button\"", other);
        Assert.DoesNotContain("id=\"select-entry-button\"", anonymous);
    }

    [Fact]
    public async Task Admins_see_what_isnt_listed_for_them_only_when_they_ask_for_it()
    {
        UnlistSomeOfDocs();

        string hidden = await BodyOf(await Client.GetAsync(Users.Admin, "/docs"));
        HttpResponseMessage shownResponse = await Client.GetAsync(Users.Admin, "/docs?showUnlisted");
        await AssertStatus(HttpStatusCode.OK, shownResponse);
        string shown = await BodyOf(shownResponse);
        string withoutUnlisted = await BodyOf(await Client.GetAsync(Users.Admin, "/team"));

        Assert.DoesNotContain("href=\"/docs/a.md\"", hidden);
        Assert.Contains("id=\"show-unlisted-button\"", hidden);
        Assert.Contains("href=\"/docs/a.md\"", shown);
        Assert.Contains("href=\"/docs/nested\"", shown);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(shown, "data-unlisted-mark").Count);
        // (Only where there is something not listed)
        Assert.DoesNotContain("id=\"show-unlisted-button\"", withoutUnlisted);
    }

    [Theory]
    [InlineData("alice")]
    [InlineData("anonymous")]
    [InlineData("nobody")]
    public async Task Only_admins_may_ask_for_what_isnt_listed(string userName)
    {
        UnlistSomeOfDocs();
        TestUser user = HiddenEntriesTests.UserNamed(userName);

        await AssertStatus(HttpStatusCode.Forbidden, await Client.GetAsync(user, "/docs?showUnlisted"));
        // Whatever the path, so the answer says nothing about it
        await AssertStatus(HttpStatusCode.Forbidden, await Client.GetAsync(user, "/vault/secret.md?showUnlisted"));
    }
}
