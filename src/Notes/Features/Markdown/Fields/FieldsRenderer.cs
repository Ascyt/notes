using System.Text;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;

namespace Notes.Features.Markdown.Fields;

/// <summary>Shows fields as a list of names with their values (docs/usage/fields.md, How a field is shown).</summary>
internal sealed class FieldsRenderer : HtmlObjectRenderer<FieldsBlock>
{
    protected override void Write(HtmlRenderer renderer, FieldsBlock fields)
    {
        // (An empty field is only there in the editor)
        List<IGrouping<string, FieldBlock>> names = [.. fields.OfType<FieldBlock>().Where(field => field.HasValue).GroupBy(field => field.Key)];
        if (names.Count == 0)
            return;
        _ = renderer.EnsureLine();
        _ = renderer.Write("<dl class=\"markdown-fields\"").WriteAttributes(fields).WriteLine(">");
        foreach (IGrouping<string, FieldBlock> values in names)
        {
            FieldBlock first = values.First();
            _ = renderer.Write("<dt").WriteAttributes(first).Write('>');
            WriteName(renderer, first);
            _ = renderer.WriteLine("</dt>");
            foreach (FieldBlock field in values)
                WriteValue(renderer, field);
        }
        _ = renderer.WriteLine("</dl>");
    }

    /// <summary>In a list, the title of the field, with its description as a tooltip.</summary>
    private static void WriteName(HtmlRenderer renderer, FieldBlock field)
    {
        string name = field.InList?.Title ?? field.Written.Name;
        if (field.InList?.Description is { } description)
            _ = renderer.Write("<abbr title=\"").WriteEscape(description).Write("\">").WriteEscape(name).Write("</abbr>");
        else
            _ = renderer.WriteEscape(name);
    }

    private static void WriteValue(HtmlRenderer renderer, FieldBlock field)
    {
        StringBuilder? html = (renderer.Writer as StringWriter)?.GetStringBuilder();
        if (field.Written.IsLonger)
        {
            _ = renderer.WriteLine(field.Written.IsPutIn ? "<dd class=\"markdown-longer-field markdown-field-in-place\">" : "<dd class=\"markdown-longer-field\">");
            int start = html?.Length ?? 0;
            renderer.WriteChildren(field);
            _ = renderer.EnsureLine();
            field.InHtml = start..(html?.Length ?? 0);
        }
        else
        {
            ParagraphBlock value = (ParagraphBlock)field[0];
            _ = renderer.Write("<dd").WriteAttributes(value).Write('>');
            int start = html?.Length ?? 0;
            _ = renderer.WriteLeafInline(value);
            field.InHtml = start..(html?.Length ?? 0);
        }
        _ = renderer.WriteLine("</dd>");
    }

    /// <summary>Adds the HTML of each value on its own, by the name of its section, once the fields were written into <paramref name="html"/>.</summary>
    public static void AddValuesOf(FieldsBlock fields, StringBuilder html, Dictionary<string, List<string>> values)
    {
        foreach (FieldBlock field in fields.OfType<FieldBlock>())
        {
            if (field is not { SectionName: { } name, InHtml: { } range })
                continue;
            if (!values.TryGetValue(name, out List<string>? ofName))
                values[name] = ofName = [];
            (int start, int length) = range.GetOffsetAndLength(html.Length);
            string value = html.ToString(start, length);
            ofName.Add(field.Written.IsLonger ? value : $"<p>{value}</p>\n");
        }
    }
}
