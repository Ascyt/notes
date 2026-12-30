using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using Notes.Features.Auth;
using Notes.Features.Lists.Fields;
using Notes.Features.Markdown;
using Notes.Features.Markdown.Fields;
using Notes.Features.Markdown.Titles;

namespace Notes.Features.Lists.Table;

/// <summary>Makes the tables of lists, from the fields of the items that are kept in memory (<see cref="MarkdownFileIndex"/>).</summary>
public sealed partial class ItemTables(MarkdownFileIndex files, ItemChecker checker, MarkdownPreviews previews, AccessTree tree)
{
    private const string Ellipsis = "…";

    // What a value on one line is rendered as (FieldsRenderer.AddValuesOf)
    private const string ParagraphStart = "<p>";
    private const string ParagraphEnd = "</p>\n";

    /// <summary>(Quotes in a text are escaped, so this is only found where it is an attribute.)</summary>
    [GeneratedRegex(" id=\"[^\"]*\"")]
    private static partial Regex Id();

    /// <param name="items">The physical paths of the items, only those the user may read.</param>
    /// <param name="siteHost">The host the page is served from.</param>
    /// <remarks>Asked in the request of the user, as where the references in the values lead depends on it.</remarks>
    public async Task<ItemTable> OfAsync(ListDefinition definition, IEnumerable<string> items, ClaimsPrincipal user, string siteHost)
    {
        ListField[] columns = [.. definition.Fields.Where(field => field.IsColumn)];
        // (By names that nothing else in a text has)
        ListDefinition asColumns = new([.. columns.Select((column, i) => column with { Name = NameOf(i) })]);
        Dictionary<string, ItemRow> rows = new(StringComparer.OrdinalIgnoreCase);
        foreach (string path in items)
        {
            if (files.FieldsOf(path) is not { } fields)
                continue;
            IReadOnlyList<ItemProblem> problems = checker.ProblemsOf(fields, definition);
            if (problems.Count > 0 && !tree.GetAccess(user, path, isDirectory: false).CanWrite)
                problems = [];
            MarkdownPage page = new(path, user, siteHost) { OnlyPutsLinesInPlace = true, Definition = asColumns, Fields = fields };
            rows[path] = new ItemRow(await CellsOfAsync(fields, columns, page), problems);
        }
        return new ItemTable(columns, rows);
    }

    private async Task<IReadOnlyList<ItemCell>> CellsOfAsync(IReadOnlyList<FieldValue> fields, ListField[] columns, MarkdownPage page)
    {
        FieldValue[][] written = [.. columns.Select(column => fields
            .Where(value => string.Equals(value.Name, column.Name, StringComparison.OrdinalIgnoreCase)).ToArray())];
        FieldValue[][] values = [.. written.Select(ofColumn => ofColumn.Where(value => !value.IsEmpty).ToArray())];

        // All that are rendered at once, each column as a field of its own
        StringBuilder text = new();
        for (int i = 0; i < columns.Length; i++)
            foreach (FieldValue value in values[i].Where(value => IsRendered(columns[i], value)))
                _ = text.Append(FieldValue.Written(NameOf(i), Shown(value), value.IsLonger));
        IReadOnlyDictionary<string, List<string>>? rendered = text.Length == 0 ? null : (await previews.RenderAsync(text.ToString(), page)).FieldValues;

        return [.. columns.Select((column, i) => new ItemCell(
            ShownValuesOf(column, values[i], rendered?.GetValueOrDefault(NameOf(i)) ?? []),
            (values[i].FirstOrDefault() ?? written[i].FirstOrDefault())?.Place))];
    }

    private static string NameOf(int column) => $"column-{column}";

    /// <summary>
    /// Whether the value is rendered: not one that is shown as it is written or that doesn't fit its field, nor the start of one that isn't whole
    /// Markdown by itself (code that isn't closed any more).
    /// </summary>
    private static bool IsRendered(ListField column, FieldValue value)
        => column.DisplayOf(value) is ValueDisplay.Markdown or ValueDisplay.Reference && column.Fits(value)
            && (!value.IsCut || FieldValue.IsReadBack(value.Name, Shown(value), value.IsLonger));

    private static string Shown(FieldValue value) => value.IsCut ? value.Text + Ellipsis : value.Text;

    /// <param name="rendered">The HTML of those that are <see cref="IsRendered"/>, in order.</param>
    private static IReadOnlyList<ShownValue> ShownValuesOf(ListField column, FieldValue[] values, List<string> rendered)
    {
        // (Where it isn't as many, the text couldn't be rendered: all are shown as they are written)
        bool wasRendered = rendered.Count == values.Count(value => IsRendered(column, value));
        int next = 0;
        return [.. values.Select(value => new ShownValue(Shown(value),
            wasRendered && IsRendered(column, value) ? ForCell(rendered[next++]) : null, column.Fits(value),
            column.DisplayOf(value) == ValueDisplay.Switch, value.Place))];
    }

    /// <summary>Without the paragraph around a single line, and without ids, which only the page of the file itself may have.</summary>
    private static string ForCell(string html)
    {
        html = Id().Replace(html, "");
        return html.StartsWith(ParagraphStart, StringComparison.Ordinal) && html.IndexOf(ParagraphEnd, StringComparison.Ordinal) == html.Length - ParagraphEnd.Length
            ? html[ParagraphStart.Length..^ParagraphEnd.Length]
            : html;
    }
}
