namespace Notes.Tests.Ui.Editor;

/// <summary>
/// What the markup of the editor toolbar does to a text (MarkdownMarkup/*.ts), without an editor: "|" is the cursor, and "‹" and "›" are around
/// what is selected. All cases of a test run in one page, as opening one takes far longer than they do.
/// </summary>
public sealed class MarkdownMarkupUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private const string Toggle = """
        ([tool, marked]) => {
            const at = c => marked.indexOf(c);
            const text = marked.replace(/[|‹›]/g, '');
            const selection = at('|') !== -1 ? { start: at('|'), end: at('|') } : { start: at('‹'), end: at('›') - 1 };
            const marks = ['bold', 'italic', 'underline', 'strikethrough', 'highlight', 'code', 'subscript', 'superscript'];
            const change = marks.includes(tool) ? markdownMarks.toggle(text, selection, tool)
                : /^(heading-\d|.*-list|quote|code-block)$/.test(tool) ? markdownLines.toggle(text, selection, tool)
                : tool === 'link' ? markdownInsert.link(text, selection) : markdownInsert.insert(text, selection, tool);
            const result = change.edits.reduceRight((rest, edit) => rest.slice(0, edit.from) + edit.text + rest.slice(edit.to), text);
            const { start, end } = change.selection;
            return start === end ? result.slice(0, start) + '|' + result.slice(start)
                : result.slice(0, start) + '‹' + result.slice(start, end) + '›' + result.slice(end);
        }
        """;

    private const string Active = """
        marked => {
            const text = marked.replace('|', '');
            const selection = { start: marked.indexOf('|'), end: marked.indexOf('|') };
            return [...markdownMarks.activeAt(text, selection), ...markdownLines.activeAt(text, selection)].sort().join(' ');
        }
        """;

    private async Task CheckAsync(params (string Tool, string Before, string After)[] cases)
    {
        await OpenAsync("/docs/a.md?edit&editor=simple");
        foreach ((string tool, string before, string after) in cases)
            Assert.Equal($"{tool}: {before} → {after}", $"{tool}: {before} → {await Page.EvaluateAsync<string>(Toggle, new[] { tool, before })}");
    }

    [Fact]
    public Task Marks_at_the_cursor() => CheckAsync(
        // Nothing there: both marks around the cursor, and away again, also within others
        ("bold", "a | b", "a **|** b"),
        ("bold", "a **|** b", "a | b"),
        ("italic", "a **|** b", "a ***|*** b"),
        ("bold", "a ***|*** b", "a *|* b"),
        ("highlight", "**|**", "**==|==**"),
        ("bold", "**==|==**", "==|=="),
        // A word
        ("bold", "some wo|rd here", "some **wo|rd** here"),
        ("bold", "some **wo|rd** here", "some wo|rd here"),
        ("bold", "some __wo|rd__ here", "some wo|rd here"),
        ("code", "a `b|c` d", "a b|c d"),
        // At the end of it, out of the marks and back in
        ("bold", "some **word|** here", "some **word**| here"),
        ("bold", "some **word**| here", "some **word|** here"),
        ("bold", "a **b *c|*** d", "a **b *c***| d"),
        ("italic", "a **b *c|*** d", "a **b *c*|** d"),
        ("bold", "# he|ad", "# **he|ad**"));

    [Fact]
    public Task Marks_around_a_selection() => CheckAsync(
        ("bold", "a ‹word› b", "a ‹**word**› b"),
        ("bold", "a ‹**word**› b", "a ‹word› b"),
        ("bold", "a **‹word›** b", "a ‹word› b"),
        ("italic", "a ‹**word**› b", "a ‹***word***› b"),
        ("bold", "a ‹***word***› b", "a ‹*word*› b"),
        // Not next to a space, where they would only be text, and no pair within a pair or across another
        ("bold", "a ‹word ›b", "a ‹**word**› b"),
        ("bold", "‹one **two** three›", "‹**one two three**›"),
        ("bold", "a *b ‹c* d› e", "a ‹***b c* d**› e"),
        // Each paragraph and item for itself
        ("bold", "‹one\n\ntwo›", "‹**one**\n\n**two**›"),
        ("bold", "‹**one**\n\n**two**›", "‹one\n\ntwo›"),
        ("bold", "‹- one\n- two›", "- ‹**one**\n- **two**›"),
        // Code with backticks in it
        ("code", "a ‹b`c› d", "a ‹``b`c``› d"),
        ("code", "a ‹``b`c``› d", "a ‹b`c› d"));

    [Fact]
    public Task Lines() => CheckAsync(
        ("heading-2", "hea|d", "## hea|d"),
        ("heading-3", "## hea|d", "### hea|d"),
        ("heading-3", "### hea|d", "hea|d"),
        ("numbered-list", "‹a\nb\n\nc›", ". ‹a\n. b\n\n. c›"),
        ("numbered-list", "‹a\n    b\n    c\nd›", ". ‹a\n    . b\n    . c\n. d›"),
        ("numbered-list", "1. a\nb|", "1. a\n. b|"),
        ("numbered-list", "‹3. a\nb›", "‹3. a\n. b›"),
        ("numbered-list", ". a|", "a|"),
        ("task-list", "‹- [x] a\nb›", "‹- [x] a\n- [ ] b›"),
        ("bullet-list", "|", "- |"),
        ("bullet-list", "- ‹a\n- b›", "‹a\nb›"),
        ("bullet-list", "> a|", "> - a|"),
        ("task-list", "- a|", "- [ ] a|"),
        ("task-list", "- [x] a|", "a|"),
        ("quote", "> - a|", "- a|"),
        ("quote", "‹a\n\nb›", "> ‹a\n>\n> b›"),
        ("quote", "> ‹a\n>\n> b›", "‹a\n\nb›"),
        ("code-block", "‹a\nb›", "```\n‹a\nb›\n```"),
        ("code-block", "x\n```js\na|\n```\ny", "x\na|\ny"));

    [Fact]
    public Task Links_and_what_is_inserted() => CheckAsync(
        ("link", "a | b", "a [|]() b"),
        ("link", "a wo|rd", "a [word](|)"),
        ("link", "a ‹https://x.y› b", "a [|](https://x.y) b"),
        ("link", "a [te|xt](x) b", "a te|xt b"),
        // On lines of their own, as "---" right below a text would make a heading of it
        ("line", "a|", "a\n\n---\n\n|"),
        ("alert", "‹a\nb›", "> [!NOTE]\n> a\n> b\n\n|"),
        ("footnote", "a[^1] b|\n\n[^1]: x", "a[^1] b[^2]\n\n[^1]: x\n\n[^2]: |"),
        ("abbreviation", "the ‹HTML› x", "the HTML x\n\n*[HTML]: |"),
        ("field", "|", "|:: "),
        ("field", "a ‹1990 › b", "a \n|:: 1990\n b"),
        ("field", "‹a\nb›", "|::\na\nb\n::"),
        ("longer-field", "a|\nb", "a\n|::\n\n::\nb"),
        ("in-place", "|", "<./|:inplace>"));

    [Fact]
    public async Task Lists_that_count_themselves_and_fields_are_colored()
    {
        _ = Tree.File("docs/colors.md", ". item\nborn:: 1990\nstd::vector\n::\n");
        await OpenAsync("/docs/colors.md?edit&editor=code");
        await WaitForEditorAsync();

        // (Once Monaco has loaded what it knows of the language)
        foreach (string colored in new[] { ".", "born::", "::" })
            _ = await Page.WaitForFunctionAsync("text => [...document.querySelectorAll('#editor .view-line span span')].some(span => span.textContent.trim() === text)", colored);
    }

    [Fact]
    public async Task What_the_cursor_is_in()
    {
        await OpenAsync("/docs/a.md?edit&editor=simple");
        foreach ((string marked, string expected) in new[]
        {
            ("a **b *c|*** d", "bold italic"), ("a __b|__", "bold"), ("a **b**| c", ""), ("==a ++b|++==", "highlight underline"),
            // Only text
            ("a snake_ca|se_name", ""), ("a \\*b|\\*", ""), ("5 * 3| * 2", ""), ("a `**b|**`", "code"),
            ("a [te|xt](x) c", "link"), ("$x|^2$", "math"),
            ("> - [ ] a|", "quote task-list"), ("## hea|d", "heading-2"), ("```js\na| **b**\n```", "code-block")
        })
            Assert.Equal($"{marked}: {expected}", $"{marked}: {await Page.EvaluateAsync<string>(Active, marked)}");
    }
}
