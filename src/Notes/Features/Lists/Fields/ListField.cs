using Notes.Features.Keywords;
using Notes.Features.Markdown.Fields;
using Notes.Features.Markdown.References;

namespace Notes.Features.Lists.Fields;

/// <summary>What happens to a value that is wider than its column (docs/administration/lists.md, Longer values in the table).</summary>
public enum Overflow
{
    /// <summary>One line, which ends with "…".</summary>
    Cut,

    /// <summary>As many lines as it needs.</summary>
    Wrap,

    /// <summary>One line, which scrolls sideways.</summary>
    Scroll
}

/// <summary>A field that the items of a list have.</summary>
/// <param name="Types">At least one, each once, as they are written. A value has to fit one of them.</param>
public sealed record ListField(string Name, params IReadOnlyList<ListFieldType> Types)
{
    private readonly IReadOnlyList<ListFieldType> _mostSpecificFirst = [.. Types.OrderBy(type => type.Rank)];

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

    /// <summary>
    /// The name it had before, for the items that still have that (<see cref="Changes.ListDefinitionChange"/>), or null. No other field has it.
    /// </summary>
    public string? RenamedFrom { get; init; }

    /// <summary>Whether it is a column of the table.</summary>
    public bool IsColumn { get; init; } = true;

    /// <summary>What happens to a value in the table that is wider than its column.</summary>
    public Overflow Overflow { get; init; } = Overflow.Cut;

    /// <summary>How wide its column is, in percent of what is seen of the table (above 0, at most 100), or null for as wide as its values need.</summary>
    public double? FixedWidthPercent { get; init; }

    /// <summary>The smallest value, or null for no limit.</summary>
    public FieldLimit? Min { get; init; }

    /// <summary>The largest value, or null for no limit.</summary>
    public FieldLimit? Max { get; init; }

    /// <summary>The values there are of a <see cref="ListFieldType.Choice"/>, in order.</summary>
    public IReadOnlyList<string> Values { get; init; } = [];

    /// <summary>Which directories a <see cref="ListFieldType.Reference"/> leads into, as they are written; none for any.</summary>
    public IReadOnlyList<string> To { get; init; } = [];

    /// <summary>What the definition says about how a <see cref="ListFieldType.Reference"/> is shown.</summary>
    public KeywordStyle ReferenceStyle { get; init; } = new();

    public bool Has(ListFieldType type) => Types.Contains(type);

    /// <summary>The type that counts for the value (not an empty one): the most specific one it fits, whatever the limits. Null if there is none.</summary>
    public ListFieldType? TypeOf(FieldValue value) => TypesOf(value).FirstOrDefault();

    /// <summary>All types that the value fits, the most specific one first.</summary>
    private IEnumerable<ListFieldType> TypesOf(FieldValue value)
        => _mostSpecificFirst.Where(type => value.IsLonger ? type.TakesLongerValues
            : type == ListFieldType.Choice ? Values.Contains(value.Text) : type.Read(value.Text) is not null);

    /// <summary>How the value is shown. One that doesn't fit is as it is written, but text stays text, however many lines it has.</summary>
    public ValueDisplay DisplayOf(FieldValue value) => TypeOf(value)?.Display
        ?? (Types.Any(type => type.Display == ValueDisplay.Markdown) ? ValueDisplay.Markdown : ValueDisplay.AsWritten);

    /// <summary>The same for one that turned out to be no reference: a word that is no keyword for who reads it, which may be another type.</summary>
    public ValueDisplay? DisplayWithoutReference(FieldValue value)
        => EntryReference.ParseWhole(value.Text) is { IsKeyword: true } ? TypesOf(value).FirstOrDefault(type => type != ListFieldType.Reference)?.Display : null;

    /// <summary>Whether every value is Markdown, so that there is no need to look at them.</summary>
    public bool IsMarkdown => Types.All(type => type.Display == ValueDisplay.Markdown);

    /// <summary>Why the value (not an empty one) is none that the field can have, or null if it is one.</summary>
    public Misfit? MisfitOf(FieldValue value)
    {
        if (TypeOf(value) is not { } type)
            return value.IsLonger ? Misfit.SeveralLines : Types is [var only] && only == ListFieldType.Choice ? Misfit.NoneOfTheValues : Misfit.NotOfTheType;
        if (value.IsLonger || !type.HasLimits)
            return null;
        object read = Read(type, value.Text)!;
        return Min?.Kind == type.Kind && ListFieldType.Compare(read, Min.Value) < 0 ? Misfit.TooSmall
            : Max?.Kind == type.Kind && ListFieldType.Compare(read, Max.Value) > 0 ? Misfit.TooLarge : null;
    }

    public bool Fits(FieldValue value) => MisfitOf(value) is null;

    /// <summary>
    /// What a list is ordered by where it is by this field (<see cref="ListFieldType.Compare"/>): the value, or the place of a choice among its
    /// values. Null for one that doesn't fit.
    /// </summary>
    public object? OrderOf(FieldValue value)
    {
        if (!Fits(value))
            return null;
        ListFieldType type = TypeOf(value)!;
        object read = type == ListFieldType.Choice ? Values.Index().First(choice => choice.Item == value.Text).Index : Read(type, value.Text)!;
        return Types.Count == 1 ? read : new GroupedValue(Types.Index().First(other => other.Item.Kind == type.Kind).Index, read);
    }

    /// <summary>What is written as the smallest or the largest value, or null if it is none of a type that has them.</summary>
    public FieldLimit? LimitOf(string written, bool isMax)
        => _mostSpecificFirst.FirstOrDefault(type => type.HasLimits && type.Read(written) is not null) is { } type
            ? new FieldLimit(written, type.Kind, Read(type, written, isMax)!) : null;

    private object? Read(ListFieldType type, string written, bool isMax = false)
        => Types.Count == 1 ? type.Read(written) : type.ReadForSeveral(written, isMax);

    /// <summary>
    /// Whether the value (as it is written, may be empty) is on lines of its own in a new item: always for a text, but where one line would do
    /// as well only if it needs them.
    /// </summary>
    public bool IsWrittenLonger(string value) => Types.All(type => type.TakesLongerValues) || value.Contains('\n');
}

/// <summary>The smallest or the largest value of a field.</summary>
/// <param name="Written">As it is written in the definition.</param>
/// <param name="Kind">Of the values it is for.</param>
public sealed record FieldLimit(string Written, ValueKind Kind, object Value);

/// <summary>Why a value is none that its field can have.</summary>
public enum Misfit { SeveralLines, NotOfTheType, NoneOfTheValues, TooSmall, TooLarge }
