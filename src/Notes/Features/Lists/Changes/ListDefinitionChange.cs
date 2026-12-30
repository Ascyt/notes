using Notes.Features.Lists.Fields;

namespace Notes.Features.Lists.Changes;

/// <summary>A field that has another name than before.</summary>
public sealed record RenamedField(string From, ListField To);

/// <summary>
/// Which fields another definition of a list has than the one before it, for the items to follow (docs/usage/lists.md, When the definition
/// changes). A field that only means something else now (another type, now required) is none of them: a value is never converted.
/// </summary>
public sealed record ListDefinitionChange(IReadOnlyList<RenamedField> Renamed, IReadOnlyList<ListField> Added, IReadOnlyList<ListField> Removed)
{
    public bool IsEmpty => Renamed.Count == 0 && Added.Count == 0 && Removed.Count == 0;

    public static ListDefinitionChange Between(ListDefinition before, ListDefinition after)
    {
        // (A "renamedFrom" that was followed already does nothing: the field had its new name before, too. Saving takes them out, but one may
        // have been written by hand)
        List<RenamedField> renamed = [.. after.Fields
            .Where(field => field.RenamedFrom is { } from && before.Find(from) is not null && before.Find(field.Name) is null)
            .Select(field => new RenamedField(field.RenamedFrom!, field))];
        HashSet<string> renamedFrom = new(renamed.Select(field => field.From), StringComparer.OrdinalIgnoreCase);
        return new ListDefinitionChange(renamed,
            [.. after.Fields.Where(field => before.Find(field.Name) is null && renamed.All(other => other.To != field))],
            [.. before.Fields.Where(field => after.Find(field.Name) is null && !renamedFrom.Contains(field.Name))]);
    }
}
