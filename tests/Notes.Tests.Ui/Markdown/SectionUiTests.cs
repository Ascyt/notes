using Microsoft.Playwright;

namespace Notes.Tests.Ui.Markdown;

/// <summary>Sections of a markdown file in the browser (markdown-sections.ts): going to the one the address names, and the link after a heading.</summary>
public sealed class SectionUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private static readonly string Long = string.Concat(Enumerable.Range(1, 60).Select(i => $"line {i}\n\n"));

    private void MakeFile()
    {
        _ = Tree.File("docs/sections.md", $"# Top\n\n[down](#prices)\n\n{Long}## Prices now {{#prices}}\n\n{Long}## Ünd so\n\n{Long}");
        _ = Tree.File("docs/from.md", "[there](./sections.md#prices) ./sections.md#prices");
    }

    private ILocator Heading(string text) => Page.Locator("#markdown-preview").GetByRole(AriaRole.Heading, new LocatorGetByRoleOptions { Name = text });

    private Task WaitUntilAtTopAsync(string id)
        // (Below the navbar and the toolbar, which stay at the top)
        => Page.WaitForFunctionAsync(@"id => {
            const covered = [...document.querySelectorAll('#site-header, .sticky-breadcrumb, .toolbar')].reduce((sum, part) => sum + part.getBoundingClientRect().height, 0);
            const top = (document.getElementById(id)?.getBoundingClientRect().top ?? -1000) - covered;
            return top > -2 && top < 20;
        }", id, new PageWaitForFunctionOptions { Timeout = 5000 });

    private Task WaitForHashAsync(string hash) => Page.WaitForFunctionAsync("hash => decodeURIComponent(location.hash) === hash", hash);

    [Fact]
    public async Task An_address_with_a_section_opens_there()
    {
        MakeFile();
        await OpenAsync("/docs/sections.md#prices");
        await WaitUntilAtTopAsync("user-content-prices");

        // As it is in the page, it is shortened
        await OpenAsync("/docs/a.md");
        await OpenAsync("/docs/sections.md#user-content-prices");
        await WaitUntilAtTopAsync("user-content-prices");
        await WaitForHashAsync("#prices");
    }

    [Fact]
    public async Task Links_from_other_files_and_within_the_file_go_there()
    {
        MakeFile();
        await OpenAsync("/docs/from.md");
        await Page.GetByText("there").ClickAsync();
        await WaitUntilAtTopAsync("user-content-prices");
        await Page.GoBackAsync();
        await Page.Locator("a.reference").ClickAsync();
        await WaitUntilAtTopAsync("user-content-prices");

        // Within, also a second time, when the address has it already
        for (int i = 0; i < 2; i++)
        {
            await Page.EvaluateAsync("() => window.scrollTo(0, 0)");
            await Page.GetByText("down").ClickAsync();
            await WaitUntilAtTopAsync("user-content-prices");
            await WaitForHashAsync("#prices");
        }
    }

    [Fact]
    public async Task A_field_is_a_section_with_a_link_after_its_name()
    {
        _ = Tree.File("docs/fields.md", $"{Long}Phone:: 123\nborn:: 1990\n\n{Long}");
        await OpenAsync("/docs/fields.md#phone");
        await WaitUntilAtTopAsync("user-content-phone");
        await Page.Locator("dt", new PageLocatorOptions { HasText = "born" }).HoverAsync();
        await Page.Locator("dt:has-text('born') .markdown-section-link").ClickAsync();
        await WaitForHashAsync("#born");
    }

    [Fact]
    public async Task A_section_in_the_address_wins_over_where_the_file_was_left_but_not_when_going_back()
    {
        MakeFile();
        await OpenAsync("/docs/sections.md#prices");
        await WaitUntilAtTopAsync("user-content-prices");
        await Page.EvaluateAsync("() => document.getElementById('user-content-und-so').scrollIntoView()");
        await OpenAsync("/docs/a.md");

        _ = await Page.GoBackAsync();
        await WaitUntilAtTopAsync("user-content-und-so");

        await OpenAsync("/docs/a.md");
        await OpenAsync("/docs/sections.md#prices");
        await WaitUntilAtTopAsync("user-content-prices");
    }

    [Fact]
    public async Task Every_heading_has_a_link_that_puts_its_section_into_the_address()
    {
        MakeFile();
        await OpenAsync("/docs/sections.md");
        await Expect(Page.Locator(".markdown-section-link")).ToHaveCountAsync(3);
        ILocator link = Heading("Prices now").Locator(".markdown-section-link");
        await Expect(link).ToHaveCSSAsync("opacity", "0");

        await Heading("Prices now").HoverAsync();
        await Expect(link).ToHaveCSSAsync("opacity", "1");
        double before = await Page.EvaluateAsync<double>("() => scrollY");
        int entries = await Page.EvaluateAsync<int>("() => history.length");
        await link.ClickAsync();

        await WaitForHashAsync("#prices");
        Assert.Equal(before, await Page.EvaluateAsync<double>("() => scrollY"));
        Assert.Equal(entries, await Page.EvaluateAsync<int>("() => history.length"));

        // Without a name of its own, by its text
        await Heading("Top").Locator(".markdown-section-link").ClickAsync();
        await WaitForHashAsync("#top");
    }

    [Fact]
    public async Task A_tapped_heading_shows_its_link()
    {
        MakeFile();
        await OpenAsync("/docs/sections.md");

        await Heading("Prices now").DispatchEventAsync("click");
        await Expect(Heading("Prices now")).ToHaveClassAsync("is-tapped");
        await Page.GetByText("line 1", new PageGetByTextOptions { Exact = true }).First.DispatchEventAsync("click");
        await Expect(Heading("Prices now")).Not.ToHaveClassAsync("is-tapped");
    }
}
