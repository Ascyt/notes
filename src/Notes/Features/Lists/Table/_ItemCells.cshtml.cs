using Notes.Features.Lists.Fields;

namespace Notes.Features.Lists.Table;

/// <summary>What an item has in the columns of its list.</summary>
public sealed class _ItemCells
{
    public required IReadOnlyList<ListField> Columns { get; init; }

    public required ItemRow Row { get; init; }

    /// <summary>The class of the cells of a column whose width is set, its head included.</summary>
    public static string? WidthClassOf(ListField column) => column.FixedWidthPercent is null ? null : "item-column-of-fixed-width";
}
