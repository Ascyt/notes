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
    public async Task Clicks_on_a_head_order_by_it_turn_it_around_and_clear_it_without_selecting()
    {
        await OpenListAsync();
        await Head("Birthday").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"ordering\.by=field(:|%3A)born&ordering\.direction=asc"));
        await Expect(Rows).ToHaveTextAsync([new Regex("Jane"), new Regex("John")]);

        await Head("Birthday").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("direction=desc"));
        await Expect(Rows).ToHaveTextAsync([new Regex("John"), new Regex("Jane")]);

        await Head("Birthday").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/docs/?\??$"));
        await Expect(Page.Locator("#items-group th[aria-sort]")).ToHaveCountAsync(0);

        await Head("Name").ClickAsync();
        await Expect(Rows).ToHaveTextAsync([new Regex("Jane"), new Regex("John")]);
        await Expect(SelectAll).Not.ToBeCheckedAsync();
        await Expect(Page.Locator("#selection-bar")).ToBeHiddenAsync();
    }

    [Theory]
    [InlineData(1280)]
    [InlineData(844)]
    [InlineData(375)]
    public async Task A_column_is_as_wide_as_the_definition_says_also_on_a_phone(int width)
    {
        await Page.SetViewportSizeAsync(width, 800);
        _ = Tree.File("docs/" + ListDefinitions.FileName, ListDefinitions.Of("""
            "born": { "type": "line", "fixedWidthPercent": 12.5 }, "note": { "type": "line", "fixedWidthPercent": 50 }, "city": "line"
            """));
        _ = Tree.File("docs/a.md", "# John\n\nborn:: A long text that would need much more room than there is\nnote:: 1\ncity:: Vienna\n");
        await OpenAsync("/docs");
        float seen = (await Page.Locator(".item-table-frame").BoundingBoxAsync())!.Width;
        ILocator heads = Page.Locator("#items-group th");
        Assert.Equal(0.125, (await heads.Nth(1).BoundingBoxAsync())!.Width / seen, 0.01);
        Assert.Equal(0.5, (await heads.Nth(2).BoundingBoxAsync())!.Width / seen, 0.01);
    }

    [Fact]
    public async Task Items_have_no_icon_and_the_other_files_do()
    {
        await OpenListAsync();
        await Expect(Rows.First.Locator("td").First.Locator("i")).ToHaveCountAsync(0);
        await Expect(Page.Locator("tr[data-path='docs/c.txt'] td").First.Locator("i")).ToHaveCountAsync(1);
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

    /// <summary>Alt and a click on the character of the text in the cell.</summary>
    private async Task AltClickAsync(ILocator cell, string text)
    {
        float[] place = await cell.EvaluateAsync<float[]>("""
            (cell, text) => {
                const walker = document.createTreeWalker(cell, NodeFilter.SHOW_TEXT);
                while (walker.nextNode()) {
                    const at = walker.currentNode.data.indexOf(text);
                    if (at < 0)
                        continue;
                    const range = document.createRange();
                    range.setStart(walker.currentNode, at);
                    range.setEnd(walker.currentNode, at + 1);
                    const box = range.getBoundingClientRect();
                    return [box.left + 1, box.top + box.height / 2];
                }
            }
            """, text);
        await Page.Keyboard.DownAsync("Alt");
        await Page.Mouse.ClickAsync(place[0], place[1]);
        await Page.Keyboard.UpAsync("Alt");
    }

    private async Task<string> CursorAsync()
    {
        await WaitForEditorAsync();
        return await Page.EvaluateAsync<string>("() => { const place = window.editor.getPosition(); return place.lineNumber + ':' + place.column; }");
    }

    [Fact]
    public async Task Alt_and_a_click_on_a_value_opens_the_editor_there()
    {
        _ = Tree.File("docs/" + ListDefinitions.FileName, ListDefinitions.Of("\"born\": \"line\", \"friend\": \"line\", \"about\": { \"type\": \"text\", \"overflow\": \"wrap\" }"));
        _ = Tree.File("docs/a.md", "# John\n\nborn:: in **Old** Vienna\nfriend::\nabout::\n\nFirst\n\n- Second line\n::\n");
        ILocator cells = Page.Locator("tr[data-path='docs/a.md'] td.item-value");
        foreach ((int column, string text, string place) in new[] { (0, "Vienna", "3:19"), (0, "ld", "3:14"), (2, "line", "9:10") })
        {
            await OpenAsync("/docs");
            await AltClickAsync(cells.Nth(column), text);
            await Page.WaitForURLAsync("**/docs/a.md?edit");
            Assert.Equal(place, await CursorAsync());
        }
        // In an empty cell, at the field
        await OpenAsync("/docs");
        await cells.Nth(1).ClickAsync(new() { Modifiers = [KeyboardModifier.Alt] });
        await Page.WaitForURLAsync("**/docs/a.md?edit");
        Assert.Equal("4:9", await CursorAsync());
    }

    [Fact]
    public async Task What_does_not_fit_is_cut_wrapped_or_scrolls_as_the_definition_says()
    {
        string field = "{ \"type\": \"text\", \"overflow\": \"X\" }";
        _ = Tree.File("docs/" + ListDefinitions.FileName, ListDefinitions.Of($"\"a\": \"text\", \"b\": {field.Replace("X", "wrap")}, \"c\": {field.Replace("X", "scroll")}"));
        string text = "::\n# One\n\n- two\n- three\n\n" + string.Concat(Enumerable.Repeat("many words ", 30)) + "\n::\n";
        _ = Tree.File("docs/a.md", $"a{text}b{text}c{text}");
        await OpenAsync("/docs");
        ILocator values = Page.Locator("tr[data-path='docs/a.md'] td.item-value > div");
        float[] heights = [.. await Task.WhenAll(Enumerable.Range(0, 3).Select(async i => (await values.Nth(i).BoundingBoxAsync())!.Height))];
        Assert.InRange(heights[0], 10, 40);
        Assert.True(heights[1] > 100, "the wrapped one has several lines");
        Assert.InRange(heights[2], 10, 50);
        Assert.True(await values.Nth(2).EvaluateAsync<bool>("value => { value.scrollLeft = 50; return value.scrollLeft === 50; }"));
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
