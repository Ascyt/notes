using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Notes.Features.Lists;
using Notes.Features.Lists.Fields;
using Notes.Features.Markdown.References;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown.Fields;

/// <summary>Shows the values of the items of a list by the types of their fields (docs/administration/lists.md, Types).</summary>
internal static class ItemValues
{
    /// <summary>Finds what the lists say about each field, and shows the values that aren't Markdown as what they are.</summary>
    /// <param name="lists">By the directories of the files that the text is from.</param>
    public static void ShowByType(MarkdownDocument document, MarkdownSource source, IReadOnlyDictionary<string, ListDefinition>? lists)
    {
        if (lists is not { Count: > 0 })
            return;
        foreach (FieldBlock field in document.Descendants<FieldBlock>().ToList())
        {
            field.InList = lists.GetValueOrDefault(source.PartAt(field.Written.Start).File.Directory)?.Find(field.Written.Name);
            if (field.InList is not { IsMarkdown: false } known || !field.HasValue || field.Written.IsPutIn)
                continue;
            FieldValue value = ValueOf(field, source);
            field.Display = known.DisplayOf(value);
            if (field.Display is not (ValueDisplay.Markdown or ValueDisplay.Reference))
                Show(field, value.Text, known.Fits(value));
        }
    }

    /// <summary>The field of the type <c>reference</c> that the reference is the value of, or null.</summary>
    public static ListField? FieldOf(ReferenceInline reference)
        => reference.Parent?.ParentBlock?.Parent is FieldBlock { Display: ValueDisplay.Reference } field ? field.InList : null;

    /// <summary>
    /// Shows in red what leads nowhere in a field of the type <c>reference</c>, once the references are looked up: also what is no keyword for
    /// the reader, which is ordinary text anywhere else.
    /// </summary>
    public static void ShowMissing(MarkdownDocument document, MarkdownSource source, IReadOnlyDictionary<string, ListDefinition>? lists)
    {
        if (lists is not { Count: > 0 })
            return;
        foreach (FieldBlock field in document.Descendants<FieldBlock>().ToList())
            if (field is { Display: ValueDisplay.Reference }
                && (field[0] as ParagraphBlock)?.Inline is not { FirstChild: ReferenceInline { Target: not null, NextSibling: null } })
            {
                FieldValue value = ValueOf(field, source);
                field.Display = field.InList!.DisplayWithoutReference(value) ?? ValueDisplay.Reference;
                if (field.Display != ValueDisplay.Markdown)
                    Show(field, value.Text, fits: field.Display != ValueDisplay.Reference);
            }
    }

    private static FieldValue ValueOf(FieldBlock field, MarkdownSource source)
        => new(field.Written.Name, source.Text[field.Written.Value.Start..field.Written.Value.End].Trim(), field.Written.IsLonger, Line: 0, IsCut: false);

    /// <summary>Shows only the text as the value.</summary>
    private static void Show(FieldBlock field, string text, bool fits)
    {
        if (field is not [ParagraphBlock shown])
        {
            shown = new ParagraphBlock { Line = field.Line, Span = new SourceSpan(field.Written.Value.Start, field.Written.Value.End - 1), IsOpen = false };
            field.Clear();
            field.Add(shown);
        }
        shown.Inline = new ContainerInline().AppendChild(new WrittenValueInline(text, fits, isSwitch: fits && field.Display == ValueDisplay.Switch));
    }

    /// <summary>The HTML of a <c>bool</c>: a check mark or a cross, read out as it is written.</summary>
    public static string SwitchHtml(string written)
        => $"""<i class="fa-solid {(written == "true" ? "fa-check" : "fa-xmark")}" role="img" aria-label="{written}" title="{written}"></i>""";

    public sealed class Renderer : HtmlObjectRenderer<WrittenValueInline>
    {
        protected override void Write(HtmlRenderer renderer, WrittenValueInline value)
        {
            if (value.IsSwitch)
                _ = renderer.Write(SwitchHtml(value.Text));
            else
                _ = renderer.Write(value.Fits ? "<span class=\"value-as-written\">" : "<span class=\"value-as-written value-that-does-not-fit\">")
                    .WriteEscape(value.Text).Write("</span>");
        }
    }
}

/// <summary>A value that is no Markdown, exactly as it is written.</summary>
/// <param name="fits">Whether it is one that its field can have. (Otherwise it is red.)</param>
/// <param name="isSwitch">Whether it is shown as a check mark or a cross.</param>
internal sealed class WrittenValueInline(string text, bool fits, bool isSwitch) : LeafInline
{
    public string Text { get; } = text;
    public bool Fits { get; } = fits;
    public bool IsSwitch { get; } = isSwitch;
}
