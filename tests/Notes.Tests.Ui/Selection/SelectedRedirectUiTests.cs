using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Notes.Tests.Ui.Selection;

/// <summary>Redirects in the selection: their boxes, and what the card offers with them (_SelectionBar.ts).</summary>
public sealed partial class SelectedRedirectUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator Card => Page.Locator("#selection-bar");
    private ILocator Count => Page.Locator("#selection-count");
    private ILocator RedirectRow(string path) => Page.Locator($"tr.redirect-row[data-path='{path}']");
    private ILocator SelectAll => Page.Locator("#redirects-group .entry-select-all");

    [GeneratedRegex(@"\S")]
    private static partial Regex Something();

    /// <summary>/docs has two redirects for everyone; Alice may change the configuration of the directories that are named.</summary>
    private void SetUp(params string[] changeable)
    {
        foreach (string directory in new[] { "docs", "team" })
        {
            JsonObject config = JsonNode.Parse(Cfg.Folder(Cfg.Perms(configAllow: changeable.Contains(directory) ? ["u:alice"] : null)))!.AsObject();
            if (directory == "docs")
                config["options"] = JsonNode.Parse("""{ "redirects": { "plan": { "to": "a.md", "listed": true }, "up": { "to": "/team", "listed": true } } }""");
            Tree.Config(directory, config.ToJsonString());
        }
    }

    /// <summary>Once the server's answer is there, the buttons have their shortcuts, which the page listens to once all of it is loaded.</summary>
    private async Task WaitForAnswerAsync()
    {
        await Expect(Page.Locator("#selection-clear")).ToHaveAttributeAsync("key", Something());
        await Page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
    }

    [Fact]
    public async Task They_are_selected_with_entries_and_counted_first()
    {
        SetUp("docs");
        await OpenAsync("/docs");
        await RedirectRow("docs/plan").Locator(".entry-select").CheckAsync();
        await WaitForAnswerAsync();
        await Expect(SelectAll).ToHaveJSPropertyAsync("indeterminate", true);
        await SelectAll.ClickAsync(); // (unselects, as some are selected)
        await Expect(Card).ToBeHiddenAsync();

        await SelectAll.CheckAsync();
        await Page.Locator("tr.entry-row[data-path='docs/a.md'] .entry-select").CheckAsync();
        await Expect(Count).ToHaveAttributeAsync("data-count", "3");
        await Expect(Count).ToHaveAttributeAsync("data-redirects", "2");
        await WaitForAnswerAsync();
        await Expect(Page.Locator("#selection-download")).ToBeHiddenAsync();
        await Expect(Page.Locator("#selection-delete")).ToBeVisibleAsync();

        // The dash of the directory above says that something in it is selected
        await OpenAsync("/");
        await Expect(Page.Locator("tr.entry-row[data-path='docs'] .entry-select")).ToHaveJSPropertyAsync("indeterminate", true);
    }

    [Fact]
    public async Task A_click_on_the_row_selects_it_and_it_can_be_pinned_and_deleted_by_keyboard()
    {
        SetUp("docs");
        await OpenAsync("/docs");
        await RedirectRow("docs/plan").Locator("td").ClickAsync(new() { Position = new() { X = 400, Y = 10 } });
        await WaitForAnswerAsync();

        await Page.Keyboard.PressAsync("Shift+P");
        await Expect(Page.Locator("#pinned-group tr.redirect-row[data-path='docs/plan'] .entry-select")).ToBeCheckedAsync();
        await WaitForAnswerAsync();

        await Page.Keyboard.PressAsync("Delete");
        await Expect(Page.Locator("#selection-delete-count")).ToHaveAttributeAsync("data-redirects", "1");
        await Page.Keyboard.PressAsync("Enter");
        await Expect(ToastOf("success")).ToBeVisibleAsync();
        await Expect(RedirectRow("docs/plan")).ToHaveCountAsync(0);
        await Expect(RedirectRow("docs/up")).ToHaveCountAsync(1);
        Assert.True(File.Exists(Tree.Physical("docs/a.md")));
    }

    [Fact]
    public async Task Copying_asks_who_is_to_have_them()
    {
        SetUp("team");
        await OpenAsync("/docs");
        await RedirectRow("docs/plan").Locator(".entry-select").CheckAsync();
        await WaitForAnswerAsync();
        await ExpectDisabledWithReason(Page.Locator("#selection-delete"));

        await OpenAsync("/team");
        await ExpectDisabledWithReason(Page.Locator("#selection-move-menu"));
        await Page.Keyboard.PressAsync("v");
        await Expect(Page.Locator("#selection-copy-group [data-choice=everyone]")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("ArrowDown");
        await Page.Keyboard.PressAsync("Enter");

        await Expect(RedirectRow("team/plan")).ToHaveCountAsync(1);
        await Expect(Card).ToBeHiddenAsync();
        Assert.DoesNotContain("plan", Tree.ReadConfig("team")!);
    }

    [Fact]
    public async Task Without_the_permission_they_are_copied_only_for_the_user()
    {
        SetUp();
        await OpenAsync("/docs");
        await RedirectRow("docs/up").Locator(".entry-select").CheckAsync();
        await WaitForAnswerAsync();
        await OpenAsync("/team");
        await Expect(Page.Locator("#selection-copy-menu")).ToBeHiddenAsync();

        await Page.Locator("#selection-copy").ClickAsync();

        await Expect(RedirectRow("team/up")).ToHaveCountAsync(1);
    }
}
