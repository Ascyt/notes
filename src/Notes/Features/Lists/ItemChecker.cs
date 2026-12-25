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
    public IReadOnlyList<ItemProblem> ProblemsOf(string text, ListDefinition definition)
    {
        List<ItemProblem> problems = [];
        Dictionary<string, WrittenField> firstOf = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> withValue = new(StringComparer.OrdinalIgnoreCase);
        foreach (WrittenField written in new WrittenFields(text).InOrder)
        {
            int line = written.FirstLine + 1;
            bool hasValue = !text.AsSpan(written.Value.Start, written.Value.End - written.Value.Start).IsWhiteSpace();
            if (definition.Find(written.Name) is not { } field)
            {
                problems.Add(new ItemProblem(line, texts.IsNoField(written.Name)));
                continue;
            }
            if (!firstOf.TryAdd(field.Name, written) && !field.IsMany)
                problems.Add(new ItemProblem(line, texts.IsThereTwice(field.Name)));
            if (!hasValue)
                continue;
            _ = withValue.Add(field.Name);
            if (written.IsLonger && !field.Type.TakesLongerValues)
                problems.Add(new ItemProblem(line, texts.HasSeveralLines(field.Name, field.Type.Name)));
        }

        // (A field that isn't there is nowhere: its reason goes to the start of the file)
        foreach (ListField field in definition.Fields.Where(field => field.IsRequired && !withValue.Contains(field.Name)))
            problems.Add(firstOf.TryGetValue(field.Name, out WrittenField? empty)
                ? new ItemProblem(empty.FirstLine + 1, texts.HasNoValue(field.Name))
                : new ItemProblem(1, texts.IsMissing(field.Name)));
        return [.. problems.OrderBy(problem => problem.Line)];
    }
}
