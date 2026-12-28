using System.Net;
using LibGit2Sharp;

namespace Notes.Tests.Integration.History;

/// <summary>The definition of a list in the history: always kept, and as little shown there as a configuration (docs/administration/lists.md).</summary>
public sealed class ListDefinitionHistoryTests(NotesAppFactory app) : HistoryStateTest(app)
{
    [Fact]
    public async Task It_is_kept_and_its_changes_are_not_shown()
    {
        SetRoot(historyAllow: ["g:team"]);
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs?listdef", ListDefinitions.Of("\"born\": \"line\"")));
        _ = Tree.File("docs/a.md", "born:: 1990");
        DateTimeOffset asList = CommitNow();
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs?listdef", ListDefinitions.Of("")));
        _ = CommitNow();

        string changedDefinitionOnly;
        using (Repository repository = new(History.GitDirectory))
        {
            Assert.NotNull(repository.Head.Tip["docs/" + ListDefinitions.FileName]);
            changedDefinitionOnly = repository.Head.Tip.Sha;
        }
        foreach (TestUser user in new[] { Users.Alice, Users.Admin })
        {
            Assert.DoesNotContain(changedDefinitionOnly, await BodyOf(await Client.GetAsync(user, "/docs?commits")));
            string earlier = await BodyOf(await Client.GetAsync(user, "/docs?" + At(asList)));
            Assert.DoesNotContain(ListDefinitions.FileName, earlier);
            Assert.DoesNotContain("list-definition-button", earlier);
            Assert.NotEqual(HttpStatusCode.OK, (await Client.GetAsync(user, $"/docs/{ListDefinitions.FileName}?raw&" + At(asList))).StatusCode);
        }
        Assert.Contains(">born</dt>", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/a.md?" + At(asList))));
    }

    [Fact]
    public async Task The_items_that_follow_a_change_are_one_change_with_it()
    {
        SetRoot(historyAllow: ["g:team"]);
        _ = Tree.File("docs/" + ListDefinitions.FileName, ListDefinitions.Of("\"born\": \"line\""));
        _ = Tree.File("docs/a.md", "born:: 1990\n");
        _ = Tree.File("docs/b.md", "born:: 1991\n");
        _ = CommitNow();
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs?listdef&items=change",
            ListDefinitions.Of("\"birthday\": { \"type\": \"line\", \"renamedFrom\": \"born\" }")));
        _ = CommitNow();

        using Repository repository = new(History.GitDirectory);
        Commit last = repository.Head.Tip;
        Assert.Equal(["docs/" + ListDefinitions.FileName, "docs/a.md", "docs/b.md"],
            repository.Diff.Compare<TreeChanges>(last.Parents.Single().Tree, last.Tree).Select(change => change.Path).Order(StringComparer.Ordinal));
    }
}
