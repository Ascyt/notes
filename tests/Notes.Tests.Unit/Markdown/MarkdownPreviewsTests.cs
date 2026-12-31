using System.Diagnostics;
using System.Security.Claims;
using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Helpers;
using Notes.Features.Markdown;
using Notes.Features.Markdown.CommonMark;
using Notes.Features.Markdown.Preview;

namespace Notes.Tests.Unit.Markdown;

/// <summary>Rendering what someone else wrote (<see cref="MarkdownPreviews"/>): it ends, whatever the text is, and keeps to itself.</summary>
[Collection(nameof(TimedTests))]
public sealed class MarkdownPreviewsTests : IDisposable
{
    private readonly MarkdownPreviews _previews = PreviewsWith(new LimitsConfig());

    private static readonly MarkdownPage Page = new("a.md", new ClaimsPrincipal(), "notes.example");

    public void Dispose() => _previews.Dispose();

    public static MarkdownPreviews PreviewsWith(LimitsConfig limits)
        => new(limits, new MarkdownTexts(), NullLogger<MarkdownPreviews>.Instance);

    private static string Repeated(string text, int times) => string.Concat(Enumerable.Repeat(text, times));

    private static void AssertShownAsSource(string reason, RenderedMarkdown rendered)
    {
        Assert.Contains($"data-shown-as-source=\"{reason}\"", rendered.Html);
        Assert.Equal(rendered.Html, string.Concat(rendered.Blocks));
    }

    [Fact]
    public async Task An_ordinary_text_is_rendered()
    {
        RenderedMarkdown rendered = await _previews.RenderAsync("# Title\n\n```csharp\nint x;\n```", Page);

        Assert.DoesNotContain("data-shown-as-source", rendered.Html);
        Assert.Contains("<h1", rendered.Html);
        Assert.Contains("class=\"keyword\"", rendered.Html);
    }

    [Fact]
    public async Task A_text_nested_too_deeply_is_shown_as_its_source_escaped()
    {
        RenderedMarkdown rendered = await _previews.RenderAsync(Repeated("> ", 300) + "<script>", Page);

        AssertShownAsSource("not-renderable", rendered);
        Assert.Contains("&lt;script&gt;", rendered.Html);
        Assert.DoesNotContain("<script>", rendered.Html);
    }

    [Fact]
    public async Task A_text_larger_than_the_limit_is_shown_as_its_source()
    {
        using MarkdownPreviews previews = PreviewsWith(new LimitsConfig { MaxRenderedMarkdownBytes = 10 });

        AssertShownAsSource("too-large", await previews.RenderAsync("# ééééé", Page));
        Assert.Contains("<h1", (await previews.RenderAsync("# éééé", Page)).Html);
    }

    public static TheoryData<string, string> SlowTexts => new()
    {
        { "links", Repeated("[a](", 200_000) },
        { "the same heading", Repeated("# a\n\n", 100_000) },
        { "lists with gaps", Repeated("- a\n\n", 60_000) },
        { "brackets", Repeated("[", 300_000) },
        { "emphasis", Repeated("a**b_c", 100_000) },
        { "css", "```css\n" + Repeated("a{", 100_000) + "\n```" },
        { "markdown", "```markdown\n" + Repeated("*a", 100_000) + "\n```" },
        { "css in html", "```html\n<style>" + Repeated("a{", 100_000) + "</style>\n```" },
        { "many blocks", Repeated("```css\n" + Repeated("a{", 5_000) + "\n```\n\n", 20) }
    };

    [Theory]
    [MemberData(nameof(SlowTexts))]
    public async Task No_text_keeps_a_processor_busy_for_long(string kind, string markdown)
    {
        Stopwatch watch = Stopwatch.StartNew();
        _ = await _previews.RenderAsync(markdown, Page);

        // (Far more than it may take, for slow machines; without the limit these take minutes)
        Assert.True(watch.Elapsed < 4 * MarkdownPreviews.MostTime, $"{kind} took {watch.Elapsed}");
        TestContext.Current.TestOutputHelper?.WriteLine($"{kind}: {watch.ElapsedMilliseconds} ms");
    }

    public static TheoryData<string, string> SlowTranslations => new()
    {
        { "numbers", Repeated(". a\n", 100_000) },
        { "lists in lists", string.Concat(Enumerable.Range(0, 60).Select(i => new string(' ', 2 * i) + ". a\n")) + Repeated(new string(' ', 118) + "b\n", 3_000) },
        { "boxes in boxes", string.Concat(Enumerable.Range(0, 60).Select(i => new string(':', 70 - i) + "a\n")) + Repeated("b\n", 100_000) },
        { "abbreviations", "*[A]: " + new string('x', 100_000) + "\n\n" + Repeated("A ", 100_000) },
        { "definitions of abbreviations", Repeated("*[A]: b\n", 50_000) + "\nA" },
        { "backslashes", new string('\\', 200_000) + "<b>" + Repeated("\\<", 100_000) },
        { "words with backslashes", Repeated("\\a \\a\\a\\\\\\a ", 30_000) + new string('\\', 100_001) + "a" }
    };

    [Theory]
    [MemberData(nameof(SlowTexts))]
    [MemberData(nameof(SlowTranslations))]
    public async Task No_translation_keeps_a_processor_busy_for_long(string kind, string markdown)
    {
        Stopwatch watch = Stopwatch.StartNew();
        MarkdownTranslation translation = await _previews.TranslateAsync(markdown, Page, "https://notes.example");

        Assert.True(watch.Elapsed < 4 * MarkdownPreviews.MostTime, $"{kind} took {watch.Elapsed}");
        TestContext.Current.TestOutputHelper?.WriteLine($"{kind}: {watch.ElapsedMilliseconds} ms, {translation.WhyNone ?? "translated"}");
    }

    [Fact]
    public async Task One_that_would_be_larger_than_a_text_may_be_is_not_translated()
    {
        using MarkdownPreviews previews = PreviewsWith(new LimitsConfig { MaxTextBytes = 100 });

        Assert.NotNull((await previews.TranslateAsync("*[A]: " + new string('x', 50) + "\n\nA", Page, "https://notes.example")).Text);
        Assert.Contains("larger", (await previews.TranslateAsync("*[A]: " + new string('x', 50) + "\n\nA A A", Page, "https://notes.example")).WhyNone);
    }

    [Fact]
    public async Task Texts_rendered_at_the_same_time_keep_their_code_to_themselves()
    {
        // Highlighted long enough for the renderings to overlap
        static string TextOf(string name, int i) => $"```csharp\n{Repeated($"int {name} = {i};\n", 40)}```";

        await Parallel.ForAsync(0, 400, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = TestContext.Current.CancellationToken },
            (i, _) =>
            {
                (string mine, string other) = i % 2 == 0 ? ("ofAlice", "ofBob") : ("ofBob", "ofAlice");
                string html = MarkdownRenderer.Render(TextOf(mine, i), "notes.example").Html;
                Assert.DoesNotContain(other, html);
                Assert.Equal(40, html.Split(mine).Length - 1);
                return ValueTask.CompletedTask;
            });
    }
}
