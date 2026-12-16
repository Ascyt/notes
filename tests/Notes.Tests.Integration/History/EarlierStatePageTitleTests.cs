using Notes.Features.HistoryViewing.Requests;
using Notes.Pages.Shared.AppLayout;
using Notes.Tests.Integration.Entries;

namespace Notes.Tests.Integration.History;

/// <summary>The title of an earlier state starts with its time (in UTC, which the page puts into the browser's time zone).</summary>
public sealed class EarlierStatePageTitleTests(NotesAppFactory app) : HistoryStateTest(app)
{
    private static readonly LayoutTexts Texts = new();

    [Fact]
    public async Task An_earlier_state_starts_the_title_with_its_time()
    {
        DateTimeOffset then = CommitNow();

        string directory = PageTitleTests.TitleIn(await BodyOf(await Client.GetAsync(Users.Admin, "/docs?" + At(then))));
        string file = PageTitleTests.TitleIn(await BodyOf(await Client.GetAsync(Users.Admin, "/readme.md?edit&" + At(then))));

        string state = Texts.EarlierState(EarlierStateTime.Format(then), showsChanges: false);
        Assert.Equal(Texts.PageTitle("docs", null, "Notes", state), directory);
        // (Not "Editing" as well: an earlier state can't be changed)
        Assert.StartsWith(state + ":", file);
    }
}
