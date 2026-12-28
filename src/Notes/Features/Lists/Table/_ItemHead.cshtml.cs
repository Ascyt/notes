namespace Notes.Features.Lists.Table;

/// <summary>What is in the head of a column of a list: its title, which orders the items by it.</summary>
public sealed class _ItemHead
{
    public required string Title { get; init; }

    /// <summary>What the field is for, or null.</summary>
    public string? Description { get; init; }

    /// <summary>Leads to the list ordered by the column, or null where the order can't be changed.</summary>
    public string? Href { get; init; }

    /// <summary>Whether that is the usual order of the list, no longer one by the column.</summary>
    public bool ClearsOrder { get; init; }

    /// <summary>Which way the items are ordered by it; null if they aren't.</summary>
    public bool? IsDescending { get; init; }

    public string? AriaSort => IsDescending switch { true => "descending", false => "ascending", null => null };
}
