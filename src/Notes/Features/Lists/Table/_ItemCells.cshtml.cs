using Notes.Features.Lists.Fields;

namespace Notes.Features.Lists.Table;

/// <summary>What an item has in the columns of its list.</summary>
public sealed class _ItemCells
{
    public required IReadOnlyList<ListField> Columns { get; init; }

    public required ItemRow Row { get; init; }

    /// <summary>The classes of a cell of the column: what is done with values that don't fit into it (_ItemCells.scss), and its width.</summary>
    public static string ClassesOf(ListField column) => string.Join(' ', new[]
    {
        "item-value",
        column.Overflow switch { Overflow.Wrap => "item-value-wrap", Overflow.Scroll => "item-value-scroll", _ => "item-value-cut" },
        WidthClassOf(column)
    }.Where(name => name is not null));

    /// <summary>The class of the cells of a column whose width is set, its head included.</summary>
    public static string? WidthClassOf(ListField column) => column.FixedWidthPercent is null ? null : "item-column-of-fixed-width";
}
