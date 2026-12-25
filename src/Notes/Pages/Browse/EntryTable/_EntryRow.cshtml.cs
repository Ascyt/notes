using Notes.Features.Lists.Table;

namespace Notes.Pages.Browse.EntryTable;

/// <summary>An entry as a row of one of the tables of a listing: its box, number, icon and name, the marks after it, and an item's values.</summary>
public sealed class _EntryRow
{
    public required _EntryGroup Group { get; init; }

    public required EntryRow Row { get; init; }

    /// <summary>What the other columns have, in the table of a list; otherwise null.</summary>
    public ItemRow? Values => Group.Table?.RowOf(Row.Entry.Path);
}
