using Microsoft.Playwright;

namespace Notes.Tests.Ui.Markdown;

/// <summary>The card of a reference in the browser (reference-cards.ts): when it opens and closes, and where it is.</summary>
public sealed class ReferenceCardUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator Card => Page.Locator("#reference-card");
    private ILocator Reference(string text = "./john.md") => Page.Locator("a.reference", new PageLocatorOptions { HasTextString = text });

    private async Task OpenPageAsync(string text = "Ask ./john.md about it.\n\nsomething else")
    {
        Tree.File("docs/john.md", "# John Doe\n\nGardener, $x^2$\n\n![pic](./sub/pic.png)\n\n## Phone\n\n123");
        Tree.File("docs/page.md", text);
        await OpenAsync("/docs/page.md");
    }

    private async Task<(float X, float Y)> PointAtAsync(ILocator reference)
    {
        LocatorBoundingBoxResult box = (await reference.BoundingBoxAsync())!;
        (float x, float y) = (box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await Page.Mouse.MoveAsync(x, y);
        return (x, y);
    }

    [Fact]
    public async Task Pointing_at_a_reference_shows_what_is_in_it_and_moving_away_hides_it()
    {
        await OpenPageAsync();
        (float x, float y) = await PointAtAsync(Reference());

        await Expect(Card).ToContainTextAsync("Gardener");
        await Expect(Card.Locator(".katex")).ToHaveCountAsync(1);
        // The addresses in it lead from the file it shows, and no id of it can be mistaken for one of the page
        await Expect(Card.Locator("img")).ToHaveAttributeAsync("src", new System.Text.RegularExpressions.Regex("^http.*/docs/sub/pic\\.png\\?raw$"));
        await Expect(Card.Locator("[id]")).ToHaveCountAsync(0);

        LocatorBoundingBoxResult box = (await Card.BoundingBoxAsync())!;
        Assert.True(box.X > x && box.Y > y, "at the bottom right of the mouse");
        await Page.Mouse.MoveAsync(x + 10, y + 2);
        LocatorBoundingBoxResult moved = (await Card.BoundingBoxAsync())!;
        Assert.Equal((box.X + 10, box.Y + 2), (moved.X, moved.Y));

        await Page.Mouse.MoveAsync(x, y + 60);
        await Expect(Card).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Where_there_is_no_room_it_is_at_the_other_side_and_always_inside_the_window()
    {
        await Page.SetViewportSizeAsync(900, 600);
        Tree.File("docs/long.md", string.Concat(Enumerable.Range(0, 100).Select(i => $"a line {i} that is quite a bit longer than the others are, so that the card is wide\n\n")));
        await OpenPageAsync("./long.md");
        // Into each corner
        foreach ((string side, string css) in new[] { ("bottom right", "bottom: 5px; right: 5px"), ("top right", "top: 5px; right: 5px"), ("bottom left", "bottom: 5px; left: 5px") })
        {
            await Reference("long").EvaluateAsync("(link, css) => link.style.cssText = 'position: fixed; z-index: 5000;' + css", css);
            (float x, float y) = await PointAtAsync(Reference("long"));
            await Expect(Card).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("is-cut-off"));

            LocatorBoundingBoxResult box = (await Card.BoundingBoxAsync())!;
            Assert.Equal(side.Contains("right"), box.X + box.Width < x);
            Assert.Equal(side.Contains("bottom"), box.Y + box.Height < y);
            Assert.True(box.X >= 0 && box.Y >= 0 && box.X + box.Width <= 900 && box.Y + box.Height <= 600, side);
            await Page.Mouse.MoveAsync(450, 300);
            await Expect(Card).ToHaveCountAsync(0);
        }
    }

    [Fact]
    public async Task The_keyboard_opens_it_too_and_escape_closes_only_the_card()
    {
        await OpenPageAsync();
        // (Something before it, so that the browser takes the focus for one of the keyboard)
        for (int i = 0; i < 60 && !await Reference().EvaluateAsync<bool>("link => link === document.activeElement"); i++)
            await Page.Keyboard.PressAsync("Tab");
        await Expect(Card).ToContainTextAsync("Gardener");

        await Page.Keyboard.PressAsync("Escape");
        await Expect(Card).ToHaveCountAsync(0);
        Assert.EndsWith("/docs/page.md", Page.Url);

        await Page.Keyboard.PressAsync("Enter");
        await Page.WaitForURLAsync("**/docs/john.md");
    }

    [Fact]
    public async Task A_click_opens_the_entry_and_shift_the_peek()
    {
        await OpenPageAsync();
        _ = await PointAtAsync(Reference());
        await Expect(Card).ToBeVisibleAsync();
        await Reference().ClickAsync(new LocatorClickOptions { Modifiers = [KeyboardModifier.Shift] });
        await Expect(Page.Locator("#peek-modal")).ToBeVisibleAsync();
        await Expect(Card).ToHaveCountAsync(0);
        await Page.Locator("#peek-modal .btn-close").ClickAsync();
        await Expect(Page.Locator("#peek-modal")).ToHaveCountAsync(0);

        await Reference().ClickAsync();
        await Page.WaitForURLAsync("**/docs/john.md");
    }

    [Fact]
    public async Task A_section_shows_only_that()
    {
        await OpenPageAsync("./john.md#phone");
        _ = await PointAtAsync(Reference());

        await Expect(Card).ToContainTextAsync("123");
        await Expect(Card).Not.ToContainTextAsync("Gardener");
    }

    [Fact]
    public async Task What_can_not_be_shown_any_more_is_said_and_asks_for_nothing()
    {
        await OpenPageAsync();
        // (The live preview takes the reference out once its file is gone or locked, so the refusal is made up here)
        int asked = 0;
        await Page.RouteAsync("**/docs/john.md?card=", route =>
        {
            asked++;
            return route.FulfillAsync(new RouteFulfillOptions { Status = 403, Headers = new Dictionary<string, string> { ["X-Notes-Password-Required"] = "/docs/john.md" } });
        });

        _ = await PointAtAsync(Reference());

        await Expect(Card).ToContainTextAsync("can't be shown");
        await Expect(Page.Locator(".modal.show")).ToHaveCountAsync(0);
        Assert.Equal(1, asked);
    }

    [Fact]
    public async Task On_a_touch_screen_a_tap_shows_it_and_a_second_one_opens_the_entry()
    {
        await using IBrowserContext phone = await Fixture.Browser!.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = Fixture.BaseUrl, HasTouch = true, IsMobile = true, ViewportSize = new ViewportSize { Width = 375, Height = 700 },
            ExtraHTTPHeaders = new Dictionary<string, string> { [TestUser.HeaderName] = User.ToHeader()! }
        });
        await OpenPageAsync();
        IPage page = await phone.NewPageAsync();
        _ = await page.GotoAsync("/docs/page.md");
        ILocator card = page.Locator("#reference-card"), reference = page.Locator("a.reference");

        await reference.TapAsync();
        await Expect(card).ToContainTextAsync("Gardener");
        LocatorBoundingBoxResult box = (await card.BoundingBoxAsync())!;
        Assert.True(box.X >= 0 && box.X + box.Width <= 375);
        await page.GetByText("something else").TapAsync(new LocatorTapOptions { Force = true });
        await Expect(card).ToHaveCountAsync(0);
        Assert.EndsWith("/docs/page.md", page.Url);

        await reference.TapAsync();
        await Expect(card).ToBeVisibleAsync();
        await reference.TapAsync();
        await page.WaitForURLAsync("**/docs/john.md");
    }

    [Fact]
    public async Task It_goes_with_a_reference_that_is_taken_out_of_the_text()
    {
        await OpenPageAsync();
        _ = await PointAtAsync(Reference());
        await Expect(Card).ToBeVisibleAsync();

        await Reference().EvaluateAsync("link => link.closest('p').remove()");
        await Expect(Card).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task It_is_not_printed()
    {
        await OpenPageAsync();
        _ = await PointAtAsync(Reference());
        await Expect(Card).ToBeVisibleAsync();

        await Page.EmulateMediaAsync(new PageEmulateMediaOptions { Media = Microsoft.Playwright.Media.Print });

        // (Going over to printing closes it if the browser says that the page gets another size, which it doesn't always. Otherwise it is there, but
        // not shown, as one is that is put there now)
        await Expect(Card).ToBeHiddenAsync();
        await Page.EvaluateAsync("""
            () => {
                document.getElementById('reference-card')?.remove();
                const card = document.createElement('div');
                card.id = 'reference-card';
                card.className = 'markdown-body';
                document.body.append(card);
            }
            """);
        await Expect(Card).ToHaveCSSAsync("display", "none");
        await Expect(Reference()).ToBeVisibleAsync();
    }
}
