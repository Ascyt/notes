using System.Net;
using LibGit2Sharp;

namespace Notes.Tests.Integration.History;

/// <summary>The keywords in the history: kept, but neither shown nor changed in an earlier state (docs/administration/keywords.md).</summary>
public sealed class KeywordsHistoryTests(NotesAppFactory app) : HistoryStateTest(app)
{
    [Fact]
    public async Task They_are_kept_and_an_earlier_state_has_no_dialog()
    {
        SetRoot(historyAllow: ["g:team"]);
        Tree.Perms("docs", Cfg.PermsText(Cfg.Perms(keywordsAllow: ["u:alice"])));
        DateTimeOffset before = CommitNow();
        await AssertStatus(HttpStatusCode.OK, await Client.PostJsonAsync(Users.Alice, "/docs/a.md?keyword-parts", new { keywords = "[{ \"name\": \"first\" }]" }));
        _ = CommitNow();

        using (Repository repository = new(History.GitDirectory))
        {
            Assert.NotNull(repository.Head.Tip["docs/.keywords.json"]);
            Assert.Contains("alice", repository.Head.Tip.Author.Name + repository.Head.Tip.Message, StringComparison.OrdinalIgnoreCase);
        }
        foreach (string address in new[] { "/docs", "/docs/a.md" })
            foreach (TestUser user in new[] { Users.Alice, Users.Admin })
            {
                Assert.Contains("keywords-button", await BodyOf(await Client.GetAsync(user, address)));
                HttpResponseMessage earlier = await Client.GetAsync(user, address + "?" + At(before));
                await AssertStatus(HttpStatusCode.OK, earlier);
                Assert.DoesNotContain("keywords-button", await BodyOf(earlier));
                Assert.NotEqual(HttpStatusCode.OK, (await Client.GetAsync(user, address + "?fragment=keywords&" + At(before))).StatusCode);
                await AssertStatus(HttpStatusCode.BadRequest, await Client.PostJsonAsync(user, address + "?keyword-parts&" + At(before), new { keywords = "" }));
            }
    }
}
