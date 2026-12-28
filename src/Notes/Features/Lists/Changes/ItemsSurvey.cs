using System.Security.Claims;
using Notes.Features.Lists.Fields;
using Notes.Features.Markdown.Fields;

namespace Notes.Features.Lists.Changes;

/// <summary>What the items would become if they followed a change of the definition, for the dialog that asks whether they should.</summary>
/// <param name="Renamed">With how many items have the field.</param>
/// <param name="Added">With how many items get it.</param>
/// <param name="Removed">With how many items have a value in it, and how many have it empty.</param>
/// <param name="LeftAlone">Items that stay as they are, as they don't follow the definition now, or can't be read or changed.</param>
/// <param name="Others">Items that the user can't change.</param>
/// <param name="NotFollowing">Items that won't follow the new definition, although all of this was done and the values were deleted.</param>
public sealed record ItemsSurvey(IReadOnlyList<(RenamedField Field, int Items)> Renamed, IReadOnlyList<(ListField Field, int Items)> Added,
    IReadOnlyList<(ListField Field, int WithValue, int Empty)> Removed, int LeftAlone, int Others, int NotFollowing)
{
    /// <summary>Whether any item could change.</summary>
    public bool IsEmpty => Renamed.All(renamed => renamed.Items == 0) && Added.All(added => added.Items == 0)
                           && Removed.All(removed => removed.WithValue + removed.Empty == 0);
}

/// <summary>Makes the <see cref="ItemsSurvey"/>. Nothing is changed or locked.</summary>
public sealed class ItemsSurveyor(ItemsOfUser items, ItemChecker checker)
{
    /// <param name="lists">The directories (physical) of all lists that have the definition.</param>
    public async Task<ItemsSurvey> SurveyAsync(ClaimsPrincipal user, IReadOnlyList<string> lists, ListDefinition before, ListDefinition after,
        CancellationToken cancelled)
    {
        ListDefinitionChange change = ListDefinitionChange.Between(before, after);
        ItemMigration migration = new(after, change, new HashSet<string>(change.Removed.Select(field => field.Name), StringComparer.OrdinalIgnoreCase));
        Dictionary<string, int> having = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> withValue = new(StringComparer.OrdinalIgnoreCase);
        List<string> changeable = [];
        int others = 0;
        foreach (string list in lists)
        {
            (IReadOnlyList<string> changeableThere, int othersThere) = items.In(user, list);
            changeable.AddRange(changeableThere);
            others += othersThere;
        }
        (int leftAlone, int following, int notFollowing) = (0, 0, 0);
        foreach (string path in changeable)
        {
            cancelled.ThrowIfCancellationRequested();
            if (await items.ReadAsync(path) is not { } item
                || FieldValue.AllIn(item.Text) is not { } fields
                || checker.ProblemsOf(fields, before).Count > 0
                || migration.TextFor(item.Text) is not { } text)
            {
                leftAlone++;
                continue;
            }
            following++;
            if (checker.ProblemsOf(text, after).Count > 0)
                notFollowing++;
            foreach (IGrouping<string, FieldValue> field in fields.GroupBy(field => field.Name, StringComparer.OrdinalIgnoreCase))
            {
                having[field.Key] = having.GetValueOrDefault(field.Key) + 1;
                if (field.Any(value => !value.IsEmpty))
                    withValue[field.Key] = withValue.GetValueOrDefault(field.Key) + 1;
            }
        }
        return new ItemsSurvey(
            [.. change.Renamed.Select(field => (field, having.GetValueOrDefault(field.From)))],
            [.. change.Added.Select(field => (field, following))],
            [.. change.Removed.Select(field => (field, withValue.GetValueOrDefault(field.Name),
                having.GetValueOrDefault(field.Name) - withValue.GetValueOrDefault(field.Name)))],
            leftAlone, others, notFollowing);
    }
}
