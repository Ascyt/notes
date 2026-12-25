using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Notes.Tests.Ui.Lists;

/// <summary>The table of a list in the browser (_EntryGroup.cshtml with the values of _ItemCells.cshtml).</summary>
public sealed class ItemTableUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private async Task OpenListAsync()
    {
        _ = Tree.File("docs/" + ListDefinitions.FileName, ListDefinitions.Of("""
            "born": { "type": "line", "title": "Birthday" }, "note": "line", "phone": "line", "street": "line", "city": "line", "pet": "line"
            """));
        _ = Tree.File("docs/a.md", "# John\n\nborn:: 1990\nnote:: $x^2$ and ./b.md\nphone:: 1\nstreet:: Long street 1\ncity:: Vienna\n");
        _ = Tree.File("docs/b.md", "# Jane\n\nborn:: 1985\n");
        _ = Tree.File("docs/c.txt", "c");
        await OpenAsync("/docs");
    }

    private ILocator Rows => Page.Locator("#items-group tr.entry-row");
    private ILocator Head(string title) => Page.Locator("#items-group th a", new() { HasTextString = title });
    private ILocator SelectAll => Page.Locator("#items-group .entry-select-all");

    [Fact]
    public async Task A_click_on_a_head_orders_by_it_and_another_turns_it_around_without_selecting()
    {
        await OpenListAsync();
        await Head("Birthday").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"ordering\.by=field(:|%3A)born&ordering\.direction=asc"));
        await Expect(Rows).ToHaveTextAsync([new Regex("Jane"), new Regex("John")]);

        await Head("Birthday").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("direction=desc"));
        await Expect(Rows).ToHaveTextAsync([new Regex("John"), new Regex("Jane")]);

        await Head("Name").ClickAsync();
        await Expect(Rows).ToHaveTextAsync([new Regex("Jane"), new Regex("John")]);
        await Expect(SelectAll).Not.ToBeCheckedAsync();
        await Expect(Page.Locator("#selection-bar")).ToBeHiddenAsync();
    }

    [Fact]
    public async Task The_box_of_the_items_selects_the_other_files_too()
    {
        await OpenListAsync();
        await SelectAll.CheckAsync();
        await Expect(Page.Locator("#selection-count")).ToHaveAttributeAsync("data-count", "3");
        await Expect(Page.Locator("tr[data-path='docs/c.txt'] .entry-select")).ToBeCheckedAsync();
    }

    [Fact]
    public async Task On_a_phone_the_table_scrolls_by_itself_and_the_names_stay()
    {
        await Page.SetViewportSizeAsync(375, 800);
        await OpenListAsync();
        ILocator name = Page.Locator("tr[data-path='docs/a.md'] td").First;
        float before = (await name.BoundingBoxAsync())!.X;

        float scrolled = await Page.Locator(".item-table-frame").EvaluateAsync<float>("frame => { frame.scrollLeft = 200; return frame.scrollLeft; }");
        Assert.True(scrolled > 100, "the table is wider than the phone");
        Assert.Equal(before, (await name.BoundingBoxAsync())!.X, 1f);
        Assert.False(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > document.documentElement.clientWidth"));
        // The names cover what scrolls below them
        Assert.DoesNotMatch(@"transparent|, 0\)$", await name.EvaluateAsync<string>("cell => getComputedStyle(cell).backgroundColor"));
    }

    [Fact]
    public async Task Formulas_and_references_in_the_values_work_as_in_a_file()
    {
        await OpenListAsync();
        await Expect(Page.Locator("tr[data-path='docs/a.md'] .katex").First).ToBeVisibleAsync();
        await Page.Locator("tr[data-path='docs/a.md'] a.reference").ClickAsync();
        await Page.WaitForURLAsync("**/docs/b.md");
    }

    [Fact]
    public async Task Shift_N_creates_an_item()
    {
        await OpenListAsync();
        await Page.Keyboard.PressAsync("Shift+N");
        await Page.WaitForURLAsync(url => url.Contains("?edit"));
        await WaitForEditorAsync();
        Assert.Contains("born:: ", await Page.EvaluateAsync<string>("() => window.editor.getValue()"));
    }
}
