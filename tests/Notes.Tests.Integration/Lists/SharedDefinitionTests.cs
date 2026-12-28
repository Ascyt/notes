using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Lists;
using Notes.Features.Lists.Changes;
using Notes.Features.ZippedFolders;
using Notes.Tests.Integration.Operations;

namespace Notes.Tests.Integration.Lists;

/// <summary>Lists that take their fields from another one (docs/administration/lists.md, The fields of another list).</summary>
public sealed class SharedDefinitionTests : OngoingWorkTest
{
    private const string People = "docs/people/" + ListDefinitions.FileName;
    private const string Friends = "team/friends/" + ListDefinitions.FileName;
    private static readonly string Before = ListDefinitions.Of("\"born\": \"line\", \"phone\": \"line\"");
    private static readonly string After = ListDefinitions.Of("\"born\": \"line\", \"mobile\": { \"type\": \"line\", \"renamedFrom\": \"phone\" }");

    /// <summary>Alice may configure /docs and /team. Bob may only read /docs, and nothing of /team.</summary>
    private void MakeLists()
    {
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(configAllow: ["u:alice"], rwAllow: ["u:alice"])));
        Tree.Config("team", Cfg.Folder(Cfg.Perms(inherit: false, configAllow: ["u:alice"], rwAllow: ["u:alice"])));
        _ = Tree.File(People, Before);
        _ = Tree.File("docs/people/john.md", "born:: 1990\nphone:: 1\n");
        _ = Tree.File(Friends, ListDefinitions.From("/docs/people"));
        _ = Tree.File("team/friends/rex.md", "born:: 2020\nphone:: 2\n");
    }

    private Task<HttpResponseMessage> SaveAsync(string address, string text, string query = "")
        => Client.PostAsync(Users.Alice, address + "?listdef" + query, text);

    [Fact]
    public async Task The_items_are_shown_and_made_with_the_fields_of_the_other_list()
    {
        MakeLists();
        string table = await BodyOf(await Client.GetAsync(Users.Alice, "/team/friends"));
        Assert.Contains("ordering.by=field:born", WebUtility.UrlDecode(WebUtility.HtmlDecode(table)));

        string page = await BodyOf(await Client.GetAsync(Users.Alice, "/team/friends?listdef"));
        Assert.Contains("id=\"fields-from\"", page);
        Assert.Contains("data-list=\"docs/people\"", page);
        Assert.Contains("data-list=\"team/friends\"", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/people?listdef")));
        Assert.Contains("data-list=\"team/friends\"", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/people?fragment=delete-list-definition")));
    }

    [Fact]
    public async Task Only_a_list_that_the_user_may_open_can_be_named_and_anything_else_is_answered_the_same()
    {
        MakeLists();
        _ = Tree.File("vault/list/" + ListDefinitions.FileName, Before);
        HashSet<string> answers = [];
        // Closed to alice; not there; there, but no list; taking its fields from this one; itself
        foreach (string path in new[] { "/vault/list", "/vault/nothing", "/docs/nested", "/team/friends", "/docs/people" })
        {
            HttpResponseMessage refused = await SaveAsync("/docs/people", ListDefinitions.From(path));
            await AssertStatus(HttpStatusCode.BadRequest, refused);
            _ = answers.Add((await BodyOf(refused)).Replace(path, "…"));
            await AssertStatus(HttpStatusCode.BadRequest, await Client.PostAsync(Users.Alice, "/docs/people?definitionChanges", ListDefinitions.From(path)));
        }
        _ = Assert.Single(answers);
        Assert.Equal(Before, Tree.Read(People));

        await AssertStatus(HttpStatusCode.OK, await SaveAsync("/docs/nested", ListDefinitions.From("../people")));
        // What is saved already isn't looked at again, also where it leads nowhere by now
        await AssertStatus(HttpStatusCode.NoContent, await Client.DeleteAsync(Users.Alice, "/docs/people?listdef"));
        await AssertStatus(HttpStatusCode.OK, await SaveAsync("/docs/nested", ListDefinitions.From("../people") + "\n"));
        Assert.Contains("id=\"invalid-list-definition\"", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/nested")));
    }

    /// <summary>What the editor of the definition starts with.</summary>
    private async Task<string> OfferedAsync(string address, TestUser user)
    {
        HttpResponseMessage response = await Client.GetAsync(user, address + "?listdef");
        await AssertStatus(HttpStatusCode.OK, response);
        return WebUtility.HtmlDecode(await BodyOf(response)).Replace("\\u0022", "\"").Replace("\\\"", "\"");
    }

    [Fact]
    public async Task Directly_inside_of_a_list_its_fields_are_offered()
    {
        const string fromAbove = "\"fieldsFrom\": \"..\"";
        MakeLists();
        foreach (string directory in new[] { "docs/people/close/old", "docs/nested", "vault/list" })
            _ = Directory.CreateDirectory(Tree.Physical(directory));

        Assert.Contains(fromAbove, await OfferedAsync("/docs/people/close", Users.Alice));
        // Nothing is a list by that alone. Once it is one, it offers its fields in turn
        Assert.DoesNotContain(fromAbove, await OfferedAsync("/docs/people/close/old", Users.Alice));
        await AssertStatus(HttpStatusCode.OK, await SaveAsync("/docs/people/close", ListDefinitionSchema.DefinitionFromAbove));
        Assert.Contains(fromAbove, await OfferedAsync("/docs/people/close/old", Users.Alice));
        _ = Tree.File("docs/people/close/tom.md", "born:: 1\n");
        Assert.Contains("ordering.by=field:born", WebUtility.UrlDecode(WebUtility.HtmlDecode(await BodyOf(await Client.GetAsync(Users.Alice, "/docs/people/close")))));

        Assert.DoesNotContain(fromAbove, await OfferedAsync("/docs/nested", Users.Alice));
        Assert.DoesNotContain(fromAbove, await OfferedAsync("", Users.Admin));
    }

    private async Task<string> CreateDirectoryAsync(string address, TestUser user)
    {
        HttpResponseMessage response = await Client.PostAsync(user, address + "?create=directory");
        await AssertStatus(HttpStatusCode.Redirect, response);
        return response.Headers.Location!.ToString();
    }

    [Fact]
    public async Task A_directory_that_is_created_in_a_list_is_one_with_the_same_fields()
    {
        MakeLists();
        // (Bob may create here, but not change a definition)
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(configAllow: ["u:alice"], rwAllow: ["u:alice", "u:bob"], cdAllow: ["u:alice", "u:bob"])));
        string created = await CreateDirectoryAsync("/docs/people", Users.Bob);
        string below = await CreateDirectoryAsync(created, Users.Bob);

        foreach (string directory in new[] { created, below })
        {
            Assert.Equal(ListDefinitionSchema.DefinitionFromAbove, Tree.Read(directory[1..] + "/" + ListDefinitions.FileName));
            HttpResponseMessage item = await Client.PostAsync(Users.Bob, directory + "?create=file");
            Assert.Contains("born:: \nphone:: \n", Tree.Read(item.Headers.Location!.ToString()[1..].Split('?')[0]));
        }
        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Bob, created + "?listdef", Before));

        // The items in all of them follow a change, and nothing is wrong once the list is renamed
        await AssertStatus(HttpStatusCode.OK, await SaveAsync("/docs/people", After, query: "&items=change"));
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/people?rename=persons"));
        string page = await BodyOf(await Client.GetAsync(Users.Alice, below.Replace("people", "persons")));
        Assert.Contains("ordering.by=field:mobile", WebUtility.UrlDecode(WebUtility.HtmlDecode(page)));
    }

    [Fact]
    public async Task A_directory_that_is_created_elsewhere_or_in_an_invalid_list_is_an_ordinary_one()
    {
        _ = Tree.File("docs/broken/" + ListDefinitions.FileName, "{");
        foreach (string address in new[] { "/docs", "/docs/broken" })
            Assert.False(Tree.IsFile((await CreateDirectoryAsync(address, Users.Alice))[1..] + "/" + ListDefinitions.FileName));
    }

    [Fact]
    public async Task Whoever_may_open_the_list_sees_its_fields_but_no_link_to_a_list_they_may_not_open()
    {
        MakeLists();
        _ = Tree.File("team/private/" + ListDefinitions.FileName, ListDefinitions.Of("\"secretField\": \"line\""));
        _ = Tree.File("docs/nested/" + ListDefinitions.FileName, ListDefinitions.From("/team/private"));

        Assert.Contains("secretField", await BodyOf(await Client.GetAsync(Users.Bob, "/docs/nested")));
        string page = await BodyOf(await Client.GetAsync(Users.Bob, "/docs/nested?listdef"));
        Assert.DoesNotContain("id=\"fields-from\"", page);
        // Nor is a list named that uses the fields
        string source = await BodyOf(await Client.GetAsync(Users.Bob, "/docs/people?listdef"));
        Assert.DoesNotContain("friends", source);
    }

    [Fact]
    public async Task The_items_of_all_lists_with_the_fields_follow_a_change()
    {
        MakeLists();
        string dialog = await BodyOf(await Client.PostAsync(Users.Alice, "/docs/people?definitionChanges", After));
        Assert.Contains("data-renamed=\"mobile\" data-items=\"2\"", dialog);
        Assert.Contains("id=\"other-lists\"", dialog);
        Assert.Contains("data-list=\"team/friends\"", dialog);

        await AssertStatus(HttpStatusCode.OK, await SaveAsync("/docs/people", After, query: "&items=change"));
        Assert.Equal(After, Tree.Read(People));
        Assert.Equal("born:: 1990\nmobile:: 1\n", Tree.Read("docs/people/john.md"));
        Assert.Equal("born:: 2020\nmobile:: 2\n", Tree.Read("team/friends/rex.md"));
        Assert.Equal(ListDefinitions.From("/docs/people"), Tree.Read(Friends));
    }

    [Fact]
    public async Task Of_another_list_only_what_the_user_may_change_follows_and_what_they_do_not_know_of_is_not_named()
    {
        MakeLists();
        Tree.Config("team", Cfg.Folder(Cfg.Perms(inherit: false, rwAllow: ["u:carol"])));
        string dialog = await BodyOf(await Client.PostAsync(Users.Alice, "/docs/people?definitionChanges", After));
        Assert.Contains("data-items=\"1\"", dialog);
        Assert.DoesNotContain("friends", dialog);
        Assert.DoesNotContain("data-others", dialog);

        await AssertStatus(HttpStatusCode.OK, await SaveAsync("/docs/people", After, query: "&items=change"));
        Assert.Equal("born:: 1990\nmobile:: 1\n", Tree.Read("docs/people/john.md"));
        Assert.Equal("born:: 2020\nphone:: 2\n", Tree.Read("team/friends/rex.md"));
    }

    [Fact]
    public async Task If_an_item_of_one_can_not_be_changed_nothing_is_in_any()
    {
        MakeLists();
        App.Services.GetRequiredService<ItemsMigrator>().AllChecked = () => Tree.File("team/friends/rex.md", "born:: 2021 by hand\n");
        await AssertStatus(HttpStatusCode.Conflict, await SaveAsync("/docs/people", After, query: "&items=change"));
        Assert.Equal(Before, Tree.Read(People));
        Assert.Equal("born:: 1990\nphone:: 1\n", Tree.Read("docs/people/john.md"));
    }

    [Fact]
    public async Task While_they_are_changed_all_of_the_lists_are_locked()
    {
        MakeLists();
        ManualResetEventSlim release = Hold();
        ManualResetEventSlim isChecked = new();
        App.Services.GetRequiredService<ItemsMigrator>().AllChecked = () =>
        {
            isChecked.Set();
            _ = release.Wait(Timeout);
        };
        Task<HttpResponseMessage> saving = SaveAsync("/docs/people", After, query: "&items=change");
        await Eventually(() => isChecked.IsSet, "the items are checked");
        _ = await RefusedAsync(() => Client.PostAsync(Users.Alice, "/team/friends/rex.md", "x"));
        release.Set();
        await AssertStatus(HttpStatusCode.OK, await saving);
        Assert.Equal("born:: 2020\nmobile:: 2\n", Tree.Read("team/friends/rex.md"));
    }

    [Fact]
    public async Task Taking_the_fields_of_another_list_can_change_the_items_too()
    {
        MakeLists();
        _ = Tree.File("docs/nested/" + ListDefinitions.FileName, ListDefinitions.Of("\"born\": \"line\""));
        _ = Tree.File("docs/nested/b.md", "born:: 1\n");
        await AssertStatus(HttpStatusCode.OK, await SaveAsync("/docs/nested", ListDefinitions.From("/docs/people"), query: "&items=change"));
        Assert.Equal("born:: 1\nphone:: \n", Tree.Read("docs/nested/b.md"));
    }

    [Fact]
    public async Task A_list_that_is_zipped_has_the_fields_but_its_items_stay_and_the_dialog_says_so()
    {
        MakeLists();
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/team/friends?config",
            $$"""{ "version": "{{Cfg.Version}}", "gitignore": false, "archive": { "enabled": true }, "files": [] }"""));
        ArchivedFolders archives = App.Services.GetRequiredService<ArchivedFolders>();
        for (int attempt = 0; attempt < 10 && !archives.IsZipped(Tree.Physical("team/friends")); attempt++)
        {
            App.Time.Advance(TimeSpan.FromMinutes(App.Services.GetRequiredService<Config>().Archives.ZipAfterMinutes + 1));
            using IServiceScope scope = App.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ZipIdleArchivesJob>().RunAsync();
        }
        Assert.True(archives.IsZipped(Tree.Physical("team/friends")));

        string dialog = await BodyOf(await Client.PostAsync(Users.Alice, "/docs/people?definitionChanges", After));
        Assert.Contains("id=\"zipped-lists\"", dialog);
        Assert.Contains("data-renamed=\"mobile\" data-items=\"1\"", dialog);
        await AssertStatus(HttpStatusCode.OK, await SaveAsync("/docs/people", After, query: "&items=change"));
        Assert.Equal("born:: 1990\nmobile:: 1\n", Tree.Read("docs/people/john.md"));
        Assert.True(archives.IsZipped(Tree.Physical("team/friends")));

        // Unzipped, its items are changed where they are then
        await AssertStatus(HttpStatusCode.OK, await SaveAsync("/docs/people", Before.Replace("\"phone\": \"line\"", "\"phone\": { \"type\": \"line\", \"renamedFrom\": \"mobile\" }")));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/team/friends/rex.md"));
        await AssertStatus(HttpStatusCode.OK, await SaveAsync("/docs/people", After, query: "&items=change"));
        Assert.Contains("mobile:: 2", await BodyOf(await Client.GetAsync(Users.Alice, "/team/friends/rex.md?download")));
    }
}
