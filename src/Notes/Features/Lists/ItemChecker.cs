using Notes.Features.Lists.Fields;
using Notes.Features.Markdown.Fields;

namespace Notes.Features.Lists;

/// <summary>Why an item doesn't follow the definition of its list.</summary>
/// <param name="Line">The line it is about, counted from 1.</param>
/// <param name="Text">What is wrong, with names in backticks.</param>
public sealed record ItemProblem(int Line, string Text);

/// <summary>
/// Whether an item follows the definition of its list (docs/usage/lists.md, Items that don't follow the definition). That depends on the text
/// and the definition only, never on other entries, which not everyone may know of.
/// </summary>
public sealed class ItemChecker(ListDefinitionStore definitions, ListTexts texts)
{
    /// <summary>Everything that is wrong with the text as that of the file, by line. Null if the file is no item of a list.</summary>
    public IReadOnlyList<ItemProblem>? ProblemsOf(string physicalPath, string text)
        => definitions.ForItem(physicalPath) is { } definition ? ProblemsOf(text, definition) : null;

    /// <summary>Everything that is wrong, by line.</summary>
    public IReadOnlyList<ItemProblem> ProblemsOf(string text, ListDefinition definition) => ProblemsOf(FieldValue.AllIn(text), definition);

    /// <summary>The same for the fields of a text, which are all it depends on.</summary>
    public IReadOnlyList<ItemProblem> ProblemsOf(IReadOnlyList<FieldValue> written, ListDefinition definition)
    {
        List<ItemProblem> problems = [];
        Dictionary<string, FieldValue> firstOf = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> withValue = new(StringComparer.OrdinalIgnoreCase);
        foreach (FieldValue value in written)
        {
            if (definition.Find(value.Name) is not { } field)
            {
                problems.Add(new ItemProblem(value.Line, texts.IsNoField(value.Name)));
                continue;
            }
            if (!firstOf.TryAdd(field.Name, value) && !field.IsMany)
                problems.Add(new ItemProblem(value.Line, texts.IsThereTwice(field.Name)));
            if (value.IsEmpty)
                continue;
            _ = withValue.Add(field.Name);
            if (field.MisfitOf(value) is { } misfit)
                problems.Add(new ItemProblem(value.Line, texts.DoesNotFit(field.Name, texts.WhyNot(field, misfit))));
        }

        // (A field that isn't there is nowhere: its reason goes to the start of the file)
        foreach (ListField field in definition.Fields.Where(field => field.IsRequired && !withValue.Contains(field.Name)))
            problems.Add(firstOf.TryGetValue(field.Name, out FieldValue? empty)
                ? new ItemProblem(empty.Line, texts.HasNoValue(field.Name))
                : new ItemProblem(1, texts.IsMissing(field.Name)));
        return [.. problems.OrderBy(problem => problem.Line)];
    }
}
