using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Notes.Tests.Integration.Selection;

/// <summary>
/// Pinning and unpinning the selection (<c>?pin</c>, <c>?unpin</c>, docs/usage/organizing.md, Pinning): what the card is told can be done, what is
/// written where, and what is refused. Alice may change the configuration of /docs and what is in it, Bob may only read there.
/// </summary>
public sealed class PinTests : IntegrationTest
{
    public PinTests(NotesAppFactory app) : base(app)
        => Tree.Config("docs", Cfg.Folder(Cfg.Perms(configAllow: ["u:alice"])));

    private sealed record Offer(bool Unpins, bool ForEveryone, bool Forced);

    private static readonly string[] Both = ["docs/a.md", "docs/nested"];

    /// <summary>What the card is told can be done with the pins of what is selected.</summary>
    private async Task<Offer?> OfferAsync(TestUser user)
    {
        JsonNode answer = JsonNode.Parse(await BodyOf(await Client.GetAsync(user, "/?selection")))!;
        return answer["status"]!["pin"].Deserialize<Offer>(JsonSerializerOptions.Web);
    }

    private async Task<HttpResponseMessage> SendAsync(TestUser user, string action, string[] paths, string address = "/docs")
    {
        await AssertStatus(HttpStatusCode.OK, await Client.PostJsonAsync(user, "/?selection=clear", new { paths = Array.Empty<string>() }));
        SelectionSnapshotDto selection = await SelectAsync(user, paths);
        return await Client.PostJsonAsync(user, $"{address}?{action}", new { version = selection.Version });
    }

    private async Task PinAsync(TestUser user, string action, params string[] paths)
        => await AssertStatus(HttpStatusCode.NoContent, await SendAsync(user, action, paths));

    /// <summary>The paths under Pinned, as the listing of /docs shows them to the user.</summary>
    private async Task<string[]> PinnedFor(TestUser user)
    {
        string page = await BodyOf(await Client.GetAsync(user, "/docs"));
        int start = page.IndexOf("id=\"pinned-group\"", StringComparison.Ordinal);
        return start < 0 ? [] : [.. System.Text.RegularExpressions.Regex.Matches(page[start..page.IndexOf("</table>", start, StringComparison.Ordinal)],
            "class=\"entry-row[^>]*data-path=\"([^\"]*)\"").Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal)];
    }

    /// <summary>What the user's own preferences say about the pin of the path: "true", "false", or null for nothing.</summary>
    private async Task<string?> OwnPinOf(TestUser user, string path)
    {
        string page = WebUtility.HtmlDecode(await BodyOf(await Client.GetAsync(user, "/_/Account?preferences")));
        System.Text.RegularExpressions.Match entry = System.Text.RegularExpressions.Regex.Match(page.Replace("\\n", "\n").Replace("\\u0022", "\""),
            $"\"path\": \"/{path}\",\\s*\"options\": {{\\s*\"pinned\": (true|false)");
        return entry.Success ? entry.Groups[1].Value : null;
    }

    [Fact]
    public async Task Pinning_for_oneself_shows_it_to_nobody_else_and_changes_no_configuration()
    {
        string before = Tree.Snapshot();

        await PinAsync(Users.Bob, "pin=me", Both);

        Assert.Equal(Both, await PinnedFor(Users.Bob));
        Assert.Empty(await PinnedFor(Users.Alice));
        Assert.Equal(before, Tree.Snapshot());
        // The selection stays, and can be unpinned
        Assert.Equal(Both, (await GetSelectionAsync(Users.Bob)).Paths);
        Assert.Equal(new Offer(Unpins: true, ForEveryone: false, Forced: false), await OfferAsync(Users.Bob));

        await PinAsync(Users.Bob, "unpin=me", Both);
        Assert.Empty(await PinnedFor(Users.Bob));
        Assert.Null(await OwnPinOf(Users.Bob, "docs/a.md"));
    }

    [Fact]
    public async Task Pinning_for_everyone_is_in_the_configuration_of_each_entry_and_can_be_taken_back()
    {
        await PinAsync(Users.Alice, "pin=everyone", Both);

        Assert.Equal(Both, await PinnedFor(Users.Alice));
        Assert.Equal(Both, await PinnedFor(Users.Bob));
        Assert.Contains("\"pinned\": true", Tree.ReadConfig("docs"));
        Assert.Contains("\"pinned\": true", Tree.ReadConfig("docs/nested"));
        Assert.Null(await OwnPinOf(Users.Alice, "docs/a.md"));

        await PinAsync(Users.Alice, "unpin=everyone", Both);
        Assert.Empty(await PinnedFor(Users.Bob));
        Assert.DoesNotContain("\"pinned\"", Tree.ReadConfig("docs"));
        Assert.DoesNotContain("\"pinned\"", Tree.ReadConfig("docs/nested"));
    }

    [Fact]
    public async Task Unpinning_for_oneself_what_is_pinned_for_everyone_writes_no_more_than_is_needed()
    {
        await PinAsync(Users.Alice, "pin=everyone", "docs/a.md");

        await PinAsync(Users.Bob, "unpin=me", "docs/a.md");
        Assert.Empty(await PinnedFor(Users.Bob));
        Assert.Equal(["docs/a.md"], await PinnedFor(Users.Alice));
        Assert.Equal("false", await OwnPinOf(Users.Bob, "docs/a.md"));

        // Pinned again, there is nothing to say any more
        await PinAsync(Users.Bob, "pin=me", "docs/a.md");
        Assert.Equal(["docs/a.md"], await PinnedFor(Users.Bob));
        Assert.Null(await OwnPinOf(Users.Bob, "docs/a.md"));
    }

    [Fact]
    public async Task What_is_done_for_everyone_is_so_for_oneself_too_but_leaves_what_others_said()
    {
        await PinAsync(Users.Alice, "pin=everyone", "docs/a.md");
        await PinAsync(Users.Alice, "unpin=me", "docs/a.md");
        await PinAsync(Users.Bob, "unpin=me", "docs/a.md");

        // Not pinned for Alice, though it is for everyone
        Assert.Equal(new Offer(Unpins: false, ForEveryone: true, Forced: false), await OfferAsync(Users.Alice));
        await PinAsync(Users.Alice, "pin=everyone", "docs/a.md");
        Assert.Equal(["docs/a.md"], await PinnedFor(Users.Alice));
        Assert.Empty(await PinnedFor(Users.Bob));

        // One's own goes with the one of everyone
        await PinAsync(Users.Alice, "unpin=everyone", "docs/a.md");
        await PinAsync(Users.Alice, "pin=me", "docs/a.md");
        await PinAsync(Users.Alice, "pin=everyone", "docs/a.md");
        await PinAsync(Users.Alice, "unpin=everyone", "docs/a.md");
        Assert.Empty(await PinnedFor(Users.Alice));
    }

    [Fact]
    public async Task Only_those_that_are_pinned_are_unpinned()
    {
        await PinAsync(Users.Alice, "pin=everyone", "docs/a.md");

        await SelectAsync(Users.Alice, Both);
        Assert.Equal(new Offer(Unpins: true, ForEveryone: true, Forced: false), await OfferAsync(Users.Alice));
        await PinAsync(Users.Alice, "unpin=me", Both);

        Assert.Equal("false", await OwnPinOf(Users.Alice, "docs/a.md"));
        Assert.Null(await OwnPinOf(Users.Alice, "docs/nested"));
    }

    [Fact]
    public async Task The_card_offers_only_what_can_be_done()
    {
        Assert.Null(await OfferAsync(Users.Alice));
        _ = await SelectAsync(Users.Alice, "docs/a.md");
        _ = await SelectAsync(Users.Bob, "docs/a.md");
        Assert.Equal(new Offer(false, ForEveryone: true, false), await OfferAsync(Users.Alice));
        Assert.Equal(new Offer(false, ForEveryone: false, false), await OfferAsync(Users.Bob));

        // Pinned only for herself, there is nothing to unpin for everyone
        await PinAsync(Users.Alice, "pin=me", "docs/a.md");
        Assert.Equal(new Offer(true, ForEveryone: false, false), await OfferAsync(Users.Alice));

        // Not in one directory
        _ = await SelectAsync(Users.Alice, "team/plan.md");
        Assert.Null(await OfferAsync(Users.Alice));
    }

    [Fact]
    public async Task One_entry_whose_configuration_may_not_be_changed_keeps_all_from_being_pinned_for_everyone()
    {
        Tree.Config("docs/nested", Cfg.Folder(Cfg.Perms(configDeny: ["u:alice"])));
        string before = Tree.Snapshot();

        await AssertStatus(HttpStatusCode.Forbidden, await SendAsync(Users.Alice, "pin=everyone", Both));
        await AssertStatus(HttpStatusCode.Forbidden, await SendAsync(Users.Bob, "pin=everyone", ["docs/a.md"]));

        Assert.Equal(before, Tree.Snapshot());
        Assert.Empty(await PinnedFor(Users.Alice));
        Assert.Empty(await PinnedFor(Users.Bob));
    }

    [Theory]
    [InlineData("true", "unpin")]
    [InlineData("false", "pin")]
    public async Task What_the_configuration_forces_is_not_changed(string forced, string action)
    {
        JsonObject config = JsonNode.Parse(Cfg.Folder(Cfg.Perms()))!.AsObject();
        config["forcedOptions"] = JsonNode.Parse($"{{ \"pinned\": {forced} }}");
        Tree.Config("docs/nested", config.ToJsonString());
        string before = Tree.Snapshot();

        await AssertStatus(HttpStatusCode.Conflict, await SendAsync(Users.Bob, action + "=me", Both));
        Assert.Equal(new Offer(Unpins: action == "unpin", ForEveryone: false, Forced: true), await OfferAsync(Users.Bob));
        await AssertStatus(HttpStatusCode.Conflict, await SendAsync(Users.Admin, action + "=everyone", Both));

        Assert.Equal(before, Tree.Snapshot());
        Assert.Null(await OwnPinOf(Users.Bob, "docs/a.md"));
    }

    [Fact]
    public async Task Anything_that_is_not_the_selection_of_this_directory_is_refused()
    {
        await AssertStatus(HttpStatusCode.BadRequest, await SendAsync(Users.Alice, "pin=me", ["docs/a.md", "team/plan.md"]));
        await AssertStatus(HttpStatusCode.BadRequest, await SendAsync(Users.Alice, "pin=me", ["docs/a.md"], "/"));
        await AssertStatus(HttpStatusCode.BadRequest, await SendAsync(Users.Alice, "pin=me", []));
        await AssertStatus(HttpStatusCode.BadRequest, await SendAsync(Users.Alice, "pin=all", ["docs/a.md"]));
        await AssertStatus(HttpStatusCode.BadRequest, await SendAsync(Users.Alice, "unpin", ["docs/a.md"]));
        await AssertStatus(HttpStatusCode.NotFound, await SendAsync(Users.Alice, "pin=me", ["docs/a.md"], "/docs/a.md"));

        long version = (await GetSelectionAsync(Users.Alice)).Version;
        await AssertStatus(HttpStatusCode.Conflict, await Client.PostJsonAsync(Users.Alice, "/docs?pin=me", new { version = version - 1 }));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.PostJsonAsync(Users.Alice, "/docs?pin=me", new { }));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.PostJsonAsync(Users.Alice, "/docs?pin=me", new { version }, antiforgery: false));
        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostJsonAsync(Users.Anonymous, "/docs?pin=me", new { version }));

        Assert.Empty(await PinnedFor(Users.Alice));
    }

    [Fact]
    public async Task What_is_gone_or_may_not_be_opened_any_more_keeps_all_from_being_pinned()
    {
        SelectionSnapshotDto selection = await SelectAsync(Users.Bob, Both);
        Tree.Config("docs/nested", Cfg.Folder(Cfg.Perms(inherit: false)));
        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostJsonAsync(Users.Bob, "/docs?pin=me", new { version = selection.Version }));

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/a.md?rename=b.md"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.PostJsonAsync(Users.Bob, "/docs?pin=me", new { version = selection.Version }));

        Assert.Null(await OwnPinOf(Users.Bob, "docs/a.md"));
    }

    [Fact]
    public async Task Pinning_at_the_same_time_loses_nothing()
    {
        for (int i = 0; i < 6; i++)
            _ = Tree.File($"docs/f{i}.md", "x");
        SelectionSnapshotDto admin = await SelectAsync(Users.Admin, "docs/f0.md", "docs/f1.md", "docs/f2.md");
        SelectionSnapshotDto alice = await SelectAsync(Users.Alice, "docs/f3.md", "docs/f4.md", "docs/f5.md");

        HttpResponseMessage[] answers = await Task.WhenAll(
            Client.PostJsonAsync(Users.Admin, "/docs?pin=everyone", new { version = admin.Version }),
            Client.PostJsonAsync(Users.Alice, "/docs?pin=everyone", new { version = alice.Version }),
            Client.PostAsync(Users.Alice, "/docs?create=file"));

        Assert.All(answers, answer => Assert.True((int)answer.StatusCode < 400, answer.StatusCode.ToString()));
        Assert.Equal(6, (await PinnedFor(Users.Bob)).Length);
    }
}
