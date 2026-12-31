using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Notes.Features.History;
using Notes.Features.HistoryViewing.Requests;

namespace Notes.Tests.Ui.Runner;

/// <summary>The runner: Space opens it, Enter goes where the query leads, Escape closes it; a query that leads nowhere says so.</summary>
public sealed class RunnerUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator Runner => Page.Locator("#runner");
    private ILocator Input => Page.Locator("#runner-input");

    [Fact]
    public async Task Space_opens_it_and_Enter_goes_where_the_query_leads()
    {
        _ = Tree.File("docs/runner/usage/viewing.md", "# Viewing and editing");

        await OpenAsync("/docs");
        await Expect(Runner).ToBeHiddenAsync();
        await Page.Keyboard.PressAsync("Space");
        await Expect(Input).ToBeFocusedAsync();
        await Input.FillAsync("run/us/view");
        await Input.PressAsync("Enter");

        await Expect(Page).ToHaveURLAsync(new Regex("/docs/runner/usage/viewing\\.md$"));
    }

    [Fact]
    public async Task A_redirect_typed_exactly_is_chosen_and_Enter_goes_to_its_target()
    {
        JsonObject config = JsonNode.Parse(Tree.ReadConfig("docs") ?? Cfg.Folder())!.AsObject();
        config["options"] = JsonNode.Parse("""{ "redirects": { "nest": { "to": "a.md?edit", "title": "Edit A" } } }""");
        Tree.Config("docs", config.ToJsonString());

        await OpenAsync("/docs");
        await Page.Keyboard.PressAsync("Space");
        await Input.FillAsync("nest");
        ILocator chosen = Page.Locator(".runner-result.chosen");
        await Expect(chosen).ToContainTextAsync("Edit A");
        await Expect(chosen).ToContainTextAsync("→ /docs/a.md?edit");
        await Expect(Page.Locator(".runner-result")).ToHaveCountAsync(2);
        await Input.PressAsync("Enter");

        await Expect(Page).ToHaveURLAsync(new Regex("/docs/a\\.md\\?edit$"));
    }

    [Fact]
    public async Task On_a_file_it_starts_from_the_files_folder()
    {
        _ = Tree.File("docs/runner/one.md", "one");
        _ = Tree.File("docs/runner/two.md", "two");

        await OpenAsync("/docs/runner/one.md");
        await Page.Keyboard.PressAsync("Space");
        await Input.FillAsync("two");
        await Input.PressAsync("Enter");

        await Expect(Page).ToHaveURLAsync(new Regex("/docs/runner/two\\.md$"));
    }

    [Fact]
    public async Task A_query_that_leads_nowhere_says_so_and_Escape_closes_it()
    {
        await OpenAsync("/docs");
        await Page.Keyboard.PressAsync("Space");
        await Input.FillAsync("does-not-exist");
        await Input.PressAsync("Enter");

        await Expect(Page.Locator("#runner-message")).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/docs$"));

        await Input.PressAsync("Escape");
        await Expect(Runner).ToBeHiddenAsync();
    }

    [Fact]
    public async Task What_the_query_matches_is_listed_and_the_arrow_keys_choose_where_Enter_goes()
    {
        _ = Tree.File("docs/runner/beta.md", "beta");
        _ = Tree.File("docs/runner/alpha.md", "alpha");

        await OpenAsync("/docs");
        await Page.Keyboard.PressAsync("Space");
        await Input.PressSequentiallyAsync("run/.md");

        // In the listing's order (the largest name first), the first chosen
        ILocator results = Page.Locator("#runner-results .runner-result");
        await Expect(results).ToHaveCountAsync(2);
        await Expect(results.Nth(0)).ToHaveAttributeAsync("href", "/docs/runner/beta.md");
        await Expect(results.Nth(0)).ToHaveAttributeAsync("aria-selected", "true");

        await Input.PressAsync("ArrowDown");
        await Expect(results.Nth(1)).ToHaveAttributeAsync("aria-selected", "true");
        await Input.PressAsync("Enter");

        await Expect(Page).ToHaveURLAsync(new Regex("/docs/runner/alpha\\.md$"));
    }

    [Fact]
    public async Task Tab_puts_the_path_of_the_chosen_result_in_the_field()
    {
        _ = Tree.File("docs/runner/inner/x.md", "x");

        await OpenAsync("/docs");
        await Page.Keyboard.PressAsync("Space");
        await Input.PressSequentiallyAsync("run");
        await Expect(Page.Locator("#runner-results .runner-result")).ToHaveCountAsync(1);
        await Input.PressAsync("Tab");

        // A directory gets a slash after it, which lists what is in it
        await Expect(Input).ToHaveValueAsync("/docs/runner/");
        await Expect(Input).ToBeFocusedAsync();
        await Expect(Page.Locator("#runner-results .runner-result").First).ToHaveAttributeAsync("href", "/docs/runner/inner");
    }

    [Fact]
    public async Task Clicking_a_result_goes_there()
    {
        _ = Tree.File("docs/runner/one.md", "one");

        await OpenAsync("/docs");
        await Page.Keyboard.PressAsync("Space");
        await Input.PressSequentiallyAsync("run/one");
        await Page.Locator("#runner-results .runner-result").First.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/docs/runner/one\\.md$"));
    }

    [Fact]
    public async Task The_chosen_result_has_its_card_at_the_right_which_the_list_does_not_wait_for()
    {
        _ = Tree.File("docs/runner/beta.md", "# Beta\n\nsecond letter");
        _ = Tree.File("docs/runner/alpha.md", "# Alpha\n\nfirst letter");
        _ = Tree.File("docs/runner/code.cs", "x");
        TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await Page.RouteAsync("**/beta.md?card=", async route =>
        {
            await answered.Task;
            await route.ContinueAsync();
        });
        ILocator card = Page.Locator("#reference-card"), results = Page.Locator("#runner-results .runner-result");

        await OpenAsync("/docs");
        await Page.Keyboard.PressAsync("Space");
        await Input.PressSequentiallyAsync("run/");
        await Expect(results).ToHaveCountAsync(3);
        await Expect(results.Nth(0)).ToHaveAttributeAsync("href", "/docs/runner/code.cs");
        await Expect(card).ToHaveCountAsync(0); // (a file of code has none)
        await Input.PressAsync("ArrowDown");
        await Expect(results.Nth(1)).ToHaveClassAsync(new Regex("chosen"));
        await Expect(card).ToHaveCountAsync(0);
        answered.SetResult();
        await Expect(card).ToContainTextAsync("second letter");

        LocatorBoundingBoxResult panel = (await Page.Locator("#runner-panel").BoundingBoxAsync())!, box = (await card.BoundingBoxAsync())!,
            chosen = (await results.Nth(1).BoundingBoxAsync())!;
        Assert.True(panel.X < 20, "at the left of the page");
        Assert.True(box.X >= panel.X + panel.Width, "at the right of the list");
        Assert.Equal(chosen.Y, box.Y, tolerance: 1);

        // The next one takes its place, also where the mouse chooses it
        await Input.PressAsync("ArrowDown");
        await Expect(card).ToContainTextAsync("first letter");
        await Expect(card).ToHaveCountAsync(1);
        await results.Nth(1).HoverAsync();
        await Expect(card).ToContainTextAsync("second letter");
        await results.Nth(0).HoverAsync();
        await Expect(card).ToHaveCountAsync(0);

        await results.Nth(1).HoverAsync();
        await Expect(card).ToBeVisibleAsync();
        await Input.PressAsync("Escape");
        await Expect(Runner).ToBeHiddenAsync();
        await Expect(card).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Without_room_at_its_right_there_is_no_card()
    {
        _ = Tree.File("docs/runner/beta.md", "# Beta");
        int asked = 0;
        await Page.RouteAsync("**/*?card=", route =>
        {
            asked++;
            return route.ContinueAsync();
        });
        await Page.SetViewportSizeAsync(500, 800);
        await OpenAsync("/docs");
        await Page.Keyboard.PressAsync("Space");
        await Input.PressSequentiallyAsync("run/beta");
        await Expect(Page.Locator(".runner-result.chosen")).ToBeVisibleAsync();
        await Page.WaitForTimeoutAsync(300);

        await Expect(Page.Locator("#reference-card")).ToHaveCountAsync(0);
        Assert.Equal(0, asked);
    }

    [Fact]
    public async Task It_is_not_offered_in_an_earlier_state()
    {
        App.Services.GetRequiredService<HistoryService>().CommitPending(CommitReason.Idle);
        DateTimeOffset during = App.Time.GetUtcNow().AddSeconds(30);
        App.Time.Advance(TimeSpan.FromMinutes(1));
        // (Changed since, so that what is shown is an earlier state, not the directory as it is)
        _ = Tree.File("docs/a.md", "changed since");
        App.Services.GetRequiredService<HistoryService>().CommitPending(CommitReason.Idle);

        // (Admins have the history everywhere)
        IPage admin = await (await NewContextAsync(Users.Admin)).NewPageAsync();
        _ = await admin.GotoAsync(Fixture.BaseUrl + "/docs?before=" + EarlierStateTime.Format(during));

        await Expect(admin.Locator("#history-card")).ToHaveCountAsync(1);
        await Expect(admin.Locator("#runner")).ToHaveCountAsync(0);
    }
}
