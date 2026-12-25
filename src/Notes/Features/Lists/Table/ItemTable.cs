using Notes.Features.Lists.Fields;

namespace Notes.Features.Lists.Table;

/// <summary>What the page of a list shows of its items next to their names (docs/usage/lists.md, The page of a list), for who looks at it.</summary>
/// <param name="Columns">The fields that are columns, in the order of the definition.</param>
/// <param name="Rows">By the physical paths of the items, only those the user may read.</param>
public sealed record ItemTable(IReadOnlyList<ListField> Columns, IReadOnlyDictionary<string, ItemRow> Rows)
{
    /// <summary>The styles of the table, by their path in the library (see <see cref="Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Features/Lists/Table/_ItemCells.css";

    /// <summary>Whether any value is more than plain text, so that the page needs what rendered Markdown needs.</summary>
    public bool HasMarkup { get; } = Rows.Values.Any(row => row.Cells.Any(cell => cell.Any(value => value.Html?.Contains('<') == true)));

    /// <summary>How the item is put into the table; without values if nothing is known of it yet.</summary>
    public ItemRow RowOf(string physicalPath) => Rows.GetValueOrDefault(physicalPath) ?? new ItemRow([.. Columns.Select(_ => Array.Empty<ShownValue>())], []);
}

/// <param name="Cells">The values of each column.</param>
/// <param name="Problems">Why the item doesn't follow the definition; empty if it does, and for whoever can't change it.</param>
public sealed record ItemRow(IReadOnlyList<IReadOnlyList<ShownValue>> Cells, IReadOnlyList<ItemProblem> Problems);

/// <summary>A value in a cell.</summary>
/// <param name="Text">As it is written.</param>
/// <param name="Html">What it is rendered as; null where it is shown as it is written.</param>
/// <param name="Fits">Whether it is one of the type of its field.</param>
/// <param name="IsSwitch">Whether its field is a <c>bool</c>.</param>
public sealed record ShownValue(string Text, string? Html, bool Fits, bool IsSwitch);
