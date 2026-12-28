using Notes.Features.Lists.Fields;

namespace Notes.Features.Lists;

// What a definition means is specified in docs/administration/lists.md. Keep the two in step.

/// <summary>What a list says about the fields of its items, in its own <c>.listdef.json</c> or in that of the list it takes them from.</summary>
/// <param name="fields">In the order they are shown and written into a new item, each with a name of its own (case doesn't count).</param>
public sealed class ListDefinition(IReadOnlyList<ListField> fields)
{
    private readonly Dictionary<string, ListField> _byName = fields.ToDictionary(field => field.Name, StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<ListField> Fields { get; } = fields;

    public ListField? Find(string name) => _byName.GetValueOrDefault(name);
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
