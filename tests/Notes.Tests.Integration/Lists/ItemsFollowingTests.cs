using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Editor;
using Notes.Features.Editor.Live;
using Notes.Features.Lists.Changes;
using Notes.Features.Markdown.Titles;
using Notes.Features.Operations;
using Notes.Features.Operations.Switching;
using Notes.Tests.Integration.Operations;

namespace Notes.Tests.Integration.Lists;

/// <summary>Items that follow a change of the definition (docs/administration/lists.md, Changing the items too).</summary>
public sealed class ItemsFollowingTests : OngoingWorkTest
{
    private const string File = "docs/people/" + ListDefinitions.FileName;
    private static readonly string Before = ListDefinitions.Of("\"born\": \"line\", \"phone\": \"line\", \"fax\": \"line\"");

    private static readonly string After = ListDefinitions.Of(
        "\"born\": \"line\", \"email\": \"line\", \"mobile\": { \"type\": \"line\", \"renamedFrom\": \"phone\" }");

    /// <summary>What is saved of it: without the former name.</summary>
    private static readonly string Saved = After.Replace(", \"renamedFrom\": \"phone\"", "");

    private void MakeList()
    {
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(configAllow: ["u:alice"], rwAllow: ["u:alice"])));
        _ = Tree.File(File, Before);
        _ = Tree.File("docs/people/john.md", "born:: 1990\nphone:: 1\nfax:: 2\n");
        _ = Tree.File("docs/people/jane.md", "born:: 1985\nfax::\n");
        _ = Tree.File("docs/people/odd.md", "born:: 1970\nother:: 1\n");
        _ = Tree.File("docs/people/notes.txt", "born:: 1\n");
        _ = Tree.File("docs/people/below/deep.md", "born:: 1\n");
    }

    private static Dictionary<string, string> VersionOf(string definition) => new() { [FileVersions.Header] = FileVersions.Of(definition).ToString() };

    private Task<HttpResponseMessage> SaveAsync(TestUser user, string query, string text, string? madeOn = null)
        => Client.SendAsync(user, HttpMethod.Post, "/docs/people?listdef" + query, new StringContent(text),
            headers: madeOn is null ? null : VersionOf(madeOn));

    private Task<HttpResponseMessage> AskAsync(TestUser user, string text) => Client.PostAsync(user, "/docs/people?definitionChanges", text);

    [Fact]
    public async Task The_dialog_says_how_many_items_each_change_affects_and_saves_nothing()
    {
        MakeList();
        string dialog = await BodyOf(await AskAsync(Users.Alice, After));

        Assert.Contains("data-renamed=\"mobile\" data-items=\"1\"", dialog);
        Assert.Contains("data-added=\"email\" data-items=\"2\"", dialog);
        Assert.Contains("data-removed=\"fax\" data-items=\"1\" data-empty=\"1\"", dialog);
        Assert.Contains("data-delete-values=\"fax\"", dialog);
        Assert.Contains("data-left-alone=\"1\"", dialog);
        Assert.DoesNotContain("data-others", dialog);
        Assert.DoesNotContain("data-not-following", dialog);
        Assert.Equal(Before, Tree.Read(File));
        Assert.Equal("born:: 1985\nfax::\n", Tree.Read("docs/people/jane.md"));
    }

    [Fact]
    public async Task There_is_no_dialog_where_no_item_would_change()
    {
        MakeList();
        await AssertStatus(HttpStatusCode.NoContent, await AskAsync(Users.Alice, Before.Replace("\"born\": \"line\"", "\"born\": \"int\"")));
        await AssertStatus(HttpStatusCode.BadRequest, await AskAsync(Users.Alice, "{"));
        // A directory that is no list yet has no items
        await AssertStatus(HttpStatusCode.NoContent, await Client.PostAsync(Users.Admin, "/docs?definitionChanges", After));
    }

    [Fact]
    public async Task Whoever_may_not_change_the_definition_gets_no_dialog()
    {
        _ = Tree.File(File, Before);
        await AssertStatus(HttpStatusCode.Forbidden, await AskAsync(Users.Bob, After));
        await AssertStatus(HttpStatusCode.Forbidden, await SaveAsync(Users.Bob, "&items=change", After));
        await AssertStatus(HttpStatusCode.NotFound, await Client.PostAsync(Users.Alice, "/vault?definitionChanges", After));
    }

    [Fact]
    public async Task The_items_only_change_if_that_is_asked_for()
    {
        MakeList();
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "", After, madeOn: Before));
        Assert.Equal(Saved, Tree.Read(File));
        Assert.Equal("born:: 1990\nphone:: 1\nfax:: 2\n", Tree.Read("docs/people/john.md"));
    }

    [Theory]
    [InlineData("&items=change", "born:: 1990\nemail:: \nmobile:: 1\nfax:: 2\n")]
    [InlineData("&items=change&deleteValues=fax", "born:: 1990\nemail:: \nmobile:: 1\n")]
    public async Task The_items_follow_the_definition(string query, string john)
    {
        MakeList();
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, query, After, madeOn: Before));

        // Once followed, the former name isn't in it any more
        Assert.Equal(Saved, Tree.Read(File));
        Assert.Equal(john, Tree.Read("docs/people/john.md"));
        Assert.Equal("born:: 1985\nemail:: \n", Tree.Read("docs/people/jane.md"));
        // Neither what didn't follow the definition, nor what is no item
        Assert.Equal("born:: 1970\nother:: 1\n", Tree.Read("docs/people/odd.md"));
        Assert.Equal("born:: 1\n", Tree.Read("docs/people/notes.txt"));
        Assert.Equal("born:: 1\n", Tree.Read("docs/people/below/deep.md"));
        // The table has the new values, and nothing is left in the app's data
        Assert.Contains("mobile", App.Services.GetRequiredService<MarkdownFileIndex>().FieldsOf(Tree.Physical("docs/people/john.md"))!
            .Select(field => field.Name));
        Assert.Empty(Directory.GetDirectories(Tree.Physical("_/temp/items")));

        // Followed again, it does nothing
        await AssertStatus(HttpStatusCode.NoContent, await AskAsync(Users.Alice, After + "\n"));
    }

    [Fact]
    public async Task Items_that_the_user_can_not_change_stay_and_only_those_they_know_of_are_counted()
    {
        MakeList();
        Tree.Config("docs/people", Cfg.Folder(Cfg.Perms(), ("jane.md", Cfg.Perms(rwDeny: ["u:alice"])),
            ("john.md", Cfg.Perms(rwDeny: ["u:alice"], listedDeny: ["u:alice"]))));
        _ = Tree.File("docs/people/jim.md", "born:: 1\n");
        string dialog = await BodyOf(await AskAsync(Users.Alice, After));
        Assert.Contains("data-added=\"email\" data-items=\"1\"", dialog);
        Assert.Contains("data-others=\"1\"", dialog);

        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "&items=change", After));
        Assert.Equal("born:: 1\nemail:: \n", Tree.Read("docs/people/jim.md"));
        Assert.Equal("born:: 1985\nfax::\n", Tree.Read("docs/people/jane.md"));
        Assert.Equal("born:: 1990\nphone:: 1\nfax:: 2\n", Tree.Read("docs/people/john.md"));
    }

    [Fact]
    public async Task What_the_items_would_follow_must_still_be_as_it_was_and_what_is_sent_right()
    {
        MakeList();
        await AssertStatus(HttpStatusCode.PreconditionFailed, await SaveAsync(Users.Alice, "&items=change", After, madeOn: After));
        await AssertStatus(HttpStatusCode.PreconditionFailed, await SaveAsync(Users.Alice, "", After, madeOn: After));
        await AssertStatus(HttpStatusCode.BadRequest, await SaveAsync(Users.Alice, "&items=change&deleteValues=born", After));
        await AssertStatus(HttpStatusCode.BadRequest, await SaveAsync(Users.Alice, "&deleteValues=fax", After));
        await AssertStatus(HttpStatusCode.BadRequest, await SaveAsync(Users.Alice, "&items=all", After));
        await AssertStatus(HttpStatusCode.BadRequest, await SaveAsync(Users.Alice, "&items=change", "{"));
        Assert.Equal(Before, Tree.Read(File));
        Assert.Equal("born:: 1985\nfax::\n", Tree.Read("docs/people/jane.md"));
    }

    [Fact]
    public async Task Line_breaks_and_a_byte_order_mark_stay()
    {
        MakeList();
        string path = Tree.Physical("docs/people/john.md");
        await System.IO.File.WriteAllBytesAsync(path, [.. Encoding.UTF8.Preamble, .. "born:: ä\r\nphone:: 1\r\n"u8], Cancellation);
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "&items=change", After));
        byte[] expected = [.. Encoding.UTF8.Preamble, .. "born:: ä\r\nemail:: \r\nmobile:: 1\r\n"u8];
        Assert.Equal(expected, await System.IO.File.ReadAllBytesAsync(path, Cancellation));
    }

    [Fact]
    public async Task An_item_that_is_edited_live_changes_in_its_editors()
    {
        MakeList();
        await using LiveClient editor = await LiveClient.ConnectAsync(App, Users.Alice, [LiveDocuments.EditMessage], Cancellation,
            entryPath: "docs/people/john.md");
        _ = await editor.InvokeAsync("JoinDocument", [null], Cancellation);
        // (Not on disk yet)
        _ = await editor.InvokeAsync("EditDocument", [1, 0, new object[] { 11, "5", 19 }], Cancellation);

        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "&items=change", After));

        const string expected = "born:: 19905\nemail:: \nmobile:: 1\nfax:: 2\n";
        LiveDocuments documents = App.Services.GetRequiredService<LiveDocuments>();
        Assert.Equal(expected, await documents.TextOfAsync(Tree.Physical("docs/people/john.md")));
        await Eventually(() => editor.AllOf(LiveDocuments.EditMessage).Count > 1, "its editor is told");
    }

    [Fact]
    public async Task If_one_can_not_be_changed_nothing_is()
    {
        MakeList();
        // (Changed on the server between checking and putting in place; the last of them, so that others were in place already)
        App.Services.GetRequiredService<ItemsMigrator>().AllChecked = () => Tree.File("docs/people/john.md", "born:: 1991 by hand\n");
        await AssertStatus(HttpStatusCode.Conflict, await SaveAsync(Users.Alice, "&items=change", After));

        Assert.Equal(Before, Tree.Read(File));
        Assert.Equal("born:: 1985\nfax::\n", Tree.Read("docs/people/jane.md"));
        Assert.Equal("born:: 1991 by hand\n", Tree.Read("docs/people/john.md"));
        Assert.Empty(Directory.GetDirectories(Tree.Physical("_/temp/items")));
    }

    [Fact]
    public async Task While_storage_operations_are_off_only_the_definition_can_be_saved()
    {
        MakeList();
        _ = App.Services.GetRequiredService<StorageOperationsSwitch>().Set(on: false, "admin");
        Assert.Contains("id=\"save-with-items\"", await BodyOf(await AskAsync(Users.Alice, After)));
        await AssertStatus(HttpStatusCode.Conflict, await SaveAsync(Users.Alice, "&items=change", After));
        Assert.Equal(Before, Tree.Read(File));
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "", After));
        Assert.Equal(Saved, Tree.Read(File));
    }

    [Fact]
    public async Task It_goes_on_after_the_answer_with_the_list_locked_and_can_be_cancelled_until_then()
    {
        MakeList();
        ManualResetEventSlim release = Hold();
        App.Services.GetRequiredService<ItemsMigrator>().AllChecked = () => _ = release.Wait(Timeout);
        LiveClient page = await PageAsync(Users.Alice, "docs/people");
        Guid id = Guid.NewGuid();
        HttpResponseMessage answer = await SendAsPageAsync(Users.Alice, "/docs/people?listdef&items=change", new StringContent(After), id);
        await AssertStatus(HttpStatusCode.Accepted, answer);
        Assert.Equal(Saved, await BodyOf(answer));

        Assert.Equal((Users.Alice.Sub, OperationKind.ChangingItems), (Operations.Find(id)!.UserId, Operations.Find(id)!.Kind));
        await Eventually(() => MarkedOn(page).Length == 3, "its items are marked");
        _ = await RefusedAsync(() => Client.PostAsync(Users.Alice, "/docs/people/john.md", "x"));
        await AssertStatus(HttpStatusCode.OK, await CancelAsync(Users.Alice, id));
        release.Set();
        await AllEndedAsync();
        Assert.Equal(Before, Tree.Read(File));
        Assert.Equal("born:: 1985\nfax::\n", Tree.Read("docs/people/jane.md"));

        // Not cancelled, it is done
        await AssertStatus(HttpStatusCode.Accepted,
            await SendAsPageAsync(Users.Alice, "/docs/people?listdef&items=change", new StringContent(After), Guid.NewGuid()));
        await AllEndedAsync();
        Assert.Equal(Saved, Tree.Read(File));
        Assert.Equal("born:: 1985\nemail:: \n", Tree.Read("docs/people/jane.md"));
    }
}
