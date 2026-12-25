using Notes.Features.Markdown.Fields;

namespace Notes.Features.Lists;

// What a definition means is specified in docs/administration/lists.md. Keep the two in step.

/// <summary>What a list says about the fields of its items: a valid <c>.listdef.json</c>.</summary>
/// <param name="fields">In the order they are shown and written into a new item, each with a name of its own (case doesn't count).</param>
public sealed class ListDefinition(IReadOnlyList<ListField> fields)
{
    private readonly Dictionary<string, ListField> _byName = fields.ToDictionary(field => field.Name, StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<ListField> Fields { get; } = fields;

    public ListField? Find(string name) => _byName.GetValueOrDefault(name);
}

/// <summary>A field that the items of a list have.</summary>
public sealed record ListField(string Name, ListFieldType Type)
{
    /// <summary>What it is called where it is shown, or null for its name.</summary>
    public string? Title { get; init; }

    /// <summary>What it is for, or null.</summary>
    public string? Description { get; init; }

    /// <summary>Whether an item without a value doesn't follow the definition.</summary>
    public bool IsRequired { get; init; }

    /// <summary>Whether it may have several values.</summary>
    public bool IsMany { get; init; }

    /// <summary>The values of a new item, as they are written in a file; none for an empty field.</summary>
    public IReadOnlyList<string> Defaults { get; init; } = [];

    /// <summary>Whether it is a column of the table.</summary>
    public bool IsColumn { get; init; } = true;
}

/// <summary>What the values of a field are.</summary>
/// <param name="Name">As it is written in a definition.</param>
/// <param name="TakesLongerValues">Whether a value may have several lines.</param>
/// <param name="IsColumnByDefault">Whether its fields are columns of the table where they don't say so.</param>
public sealed record ListFieldType(string Name, bool TakesLongerValues, bool IsColumnByDefault)
{
    /// <summary>One line of Markdown.</summary>
    public static ListFieldType Line { get; } = new("line", TakesLongerValues: false, IsColumnByDefault: true);

    /// <summary>Markdown of any length.</summary>
    public static ListFieldType Text { get; } = new("text", TakesLongerValues: true, IsColumnByDefault: false);

    public static IReadOnlyList<ListFieldType> All { get; } = [Line, Text];

    /// <summary>Whether the value (not an empty one) is one of the type.</summary>
    public bool Fits(FieldValue value) => TakesLongerValues || !value.IsLonger;

    /// <summary>Which of two values that fit comes first where a list is ordered by them.</summary>
    public int Compare(string a, string b) => StringComparer.OrdinalIgnoreCase.Compare(a, b);
}

/// <summary>What a directory says about being a list.</summary>
/// <param name="Definition">Null for a directory that is none, or whose definition can't be used.</param>
/// <param name="Errors">Why the definition that is there can't be used; empty if it is valid or there is none.</param>
public sealed record ListDefinitionState(ListDefinition? Definition, IReadOnlyList<string> Errors)
{
    /// <summary>The directory has no definition.</summary>
    public static ListDefinitionState Missing { get; } = new(null, []);

    public bool IsMissing => Definition is null && Errors.Count == 0;

    public bool IsInvalid => Errors.Count > 0;
}
