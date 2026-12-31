using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Notes.Tests.Ui.Interface;

/// <summary>The cards of entries outside of a text (reference-cards.ts): at their names in a listing, and how little they ask the server for.</summary>
public sealed class EntryCardUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator Card => Page.Locator("#reference-card");
    private ILocator LinkTo(string address) => Page.Locator($"main a[data-card][href='{address}']");

    [Fact]
    public async Task Pointing_at_a_name_in_a_listing_shows_what_is_in_the_entry()
    {
        Tree.File("docs/cards/john.md", "# John Doe\n\nGardener, $x^2$");
        Tree.File("docs/cards/family/ann.md", "# Ann");
        File.WriteAllBytes(Tree.File("docs/cards/dot.png", ""), Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
        await OpenAsync("/docs/cards");

        // The file name is in the card, instead of in a tooltip over it, which is back afterwards
        await LinkTo("/docs/cards/john.md").HoverAsync();
        await Expect(Card).ToContainTextAsync("Gardener");
        await Expect(Card.Locator(".katex")).ToHaveCountAsync(1);
        await Expect(Card.Locator(".reference-card-title")).ToHaveTextAsync("john.md");
        Assert.Null(await LinkTo("/docs/cards/john.md").GetAttributeAsync("title"));
        await Page.Mouse.MoveAsync(1, 1);
        await Expect(Card).ToHaveCountAsync(0);
        await Expect(LinkTo("/docs/cards/john.md")).ToHaveAttributeAsync("title", "john.md");

        await LinkTo("/docs/cards/family").HoverAsync();
        await Expect(Card.Locator("li")).ToHaveTextAsync(["Ann"]);
        await LinkTo("/docs/cards/dot.png").HoverAsync();
        await Expect(Card.Locator("> img")).ToHaveAttributeAsync("src", new Regex("/docs/cards/dot\\.png\\?raw$"));

        await LinkTo("/docs/cards/john.md").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/docs/cards/john\\.md$"));
    }

    [Fact]
    public async Task A_redirect_has_the_card_of_where_it_leads()
    {
        Tree.File("docs/target.md", "# Target\n\nwhat it leads to");
        JsonObject config = JsonNode.Parse(Tree.ReadConfig("docs") ?? Cfg.Folder())!.AsObject();
        config["options"] = JsonNode.Parse("""{ "redirects": { "short": { "to": "target.md?edit", "listed": true }, "away": { "to": "https://example.com/", "listed": true } } }""");
        Tree.Config("docs", config.ToJsonString());
        await OpenAsync("/docs");

        await LinkTo("/docs/target.md?edit").HoverAsync();

        await Expect(Card).ToContainTextAsync("what it leads to");
        await Expect(Card.Locator(".reference-card-title")).ToContainTextAsync("target.md");
        await Page.Locator("main a[href='https://example.com/']").HoverAsync();
        await Expect(Card).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task A_link_in_a_file_and_the_breadcrumb_have_it_too()
    {
        Tree.File("docs/john.md", "# John\n\nGardener");
        Tree.File("docs/page.md", "[a link](./john.md)");
        await OpenAsync("/docs/page.md");

        await Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "a link" }).HoverAsync();
        await Expect(Card).ToContainTextAsync("Gardener");
        await Page.Locator(".breadcrumb-parent a[href='/docs']").HoverAsync();
        await Expect(Card.Locator("li").Filter(new LocatorFilterOptions { HasText = "John" })).ToHaveCountAsync(1);

        await Page.Locator("#up-button").HoverAsync();
        await Expect(Card.Locator(".reference-card-title")).ToContainTextAsync("Go to the directory above");
        await Expect(Card.Locator("li").Filter(new LocatorFilterOptions { HasText = "John" })).ToHaveCountAsync(1);
        await OpenAsync("/docs/john.md?preferences");
        await Page.Locator("#back-button").HoverAsync();
        await Expect(Card).ToContainTextAsync("Gardener");
    }

    [Fact]
    public async Task The_preview_button_shows_the_file_as_it_is_saved_now()
    {
        Tree.File("docs/john.md", "Gardener");
        await OpenAsync("/docs/john.md?edit");
        ILocator preview = Page.Locator("#preview-button");
        await preview.HoverAsync();
        await Expect(Card).ToContainTextAsync("Gardener");
        await Page.Mouse.MoveAsync(1, 1);
        await Expect(Card).ToHaveCountAsync(0);

        Tree.File("docs/john.md", "Baker");
        await preview.HoverAsync();

        await Expect(Card).ToContainTextAsync("Baker");
    }

    [Fact]
    public async Task In_a_narrow_breadcrumb_the_name_is_in_the_card()
    {
        Tree.File("docs/a-rather-long-name/another-rather-long-name/one-more-rather-long-name/page.md", "x");
        await Page.SetViewportSizeAsync(420, 700);
        await OpenAsync("/docs/a-rather-long-name/another-rather-long-name/one-more-rather-long-name/page.md");

        ILocator dot = Page.Locator(".breadcrumb-dot:visible").Last;
        string name = (await dot.GetAttributeAsync("title"))!;
        await dot.HoverAsync();
        await Expect(Card.Locator(".reference-card-title")).ToHaveTextAsync(name);
        Assert.Null(await dot.GetAttributeAsync("title"));
        await Page.Mouse.MoveAsync(1, 600);
        await Expect(dot).ToHaveAttributeAsync("title", name);
    }

    [Fact]
    public async Task Moving_over_many_names_asks_for_few_cards_and_shows_the_last()
    {
        for (int i = 10; i < 30; i++)
            Tree.File($"docs/many/{i}.md", $"text of {i}");
        List<string> asked = [];
        await Page.RouteAsync("**/docs/many/*?card=", async route =>
        {
            asked.Add(route.Request.Url);
            await Task.Delay(100);
            await route.ContinueAsync();
        });
        await OpenAsync("/docs/many");

        // (All in the page, as the mouse of the test takes longer from one to the next than one that is moved quickly)
        await Page.EvaluateAsync("""
            () => {
                const links = [...document.querySelectorAll('main a[data-card="true"][href^="/docs/many/"]')];
                for (const [i, link] of links.entries()) {
                    link.dispatchEvent(new PointerEvent('pointerover', { bubbles: true, pointerType: 'mouse', clientX: 50, clientY: 50 }));
                    if (i < links.length - 1)
                        link.dispatchEvent(new PointerEvent('pointerout', { bubbles: true, pointerType: 'mouse' }));
                }
            }
            """);

        await Expect(Card).ToContainTextAsync("text of 10");
        await Expect(Card).ToHaveCountAsync(1);
        // The first, which was asked for at once, and the last
        Assert.Equal(2, asked.Count);
    }

    [Fact]
    public async Task A_card_that_takes_long_does_not_keep_the_next_one_waiting()
    {
        Tree.File("docs/slow.md", "slow one");
        Tree.File("docs/quick.md", "quick one");
        await Page.RouteAsync("**/docs/slow.md?card=", async route =>
        {
            await Task.Delay(8000);
            try
            {
                await route.ContinueAsync();
            }
            catch (PlaywrightException) { } // (given up on)
        });
        await OpenAsync("/docs");

        await LinkTo("/docs/slow.md").HoverAsync();
        await LinkTo("/docs/quick.md").HoverAsync();

        await Expect(Card).ToContainTextAsync("quick one", new LocatorAssertionsToContainTextOptions { Timeout = 3000 });
    }

    [Fact]
    public async Task On_a_touch_screen_a_tap_opens_the_entry_at_once()
    {
        Tree.File("docs/john.md", "# John");
        await using IBrowserContext phone = await Fixture.Browser!.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = Fixture.BaseUrl, HasTouch = true, IsMobile = true, ViewportSize = new ViewportSize { Width = 375, Height = 700 },
            ExtraHTTPHeaders = new Dictionary<string, string> { [TestUser.HeaderName] = User.ToHeader()! }
        });
        IPage page = await phone.NewPageAsync();
        _ = await page.GotoAsync("/docs");

        await page.Locator("main a[href='/docs/john.md']").TapAsync();

        await page.WaitForURLAsync("**/docs/john.md");
    }

    [Fact]
    public async Task A_listing_can_be_printed_without_its_cards()
    {
        Tree.File("docs/john.md", "# John");
        await OpenAsync("/docs");
        await LinkTo("/docs/john.md").HoverAsync();
        await Expect(Card).ToBeVisibleAsync();

        await Page.EmulateMediaAsync(new PageEmulateMediaOptions { Media = Microsoft.Playwright.Media.Print });

        await Expect(Card).ToBeHiddenAsync();
        await Expect(LinkTo("/docs/john.md")).ToBeVisibleAsync();
    }
}
