using Notes.Features.Keywords;
using Notes.Features.Markdown.Fields;

namespace Notes.Features.Lists.Fields;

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

    /// <summary>
    /// The name it had before, for the items that still have that (<see cref="Changes.ListDefinitionChange"/>), or null. No other field has it.
    /// </summary>
    public string? RenamedFrom { get; init; }

    /// <summary>Whether it is a column of the table.</summary>
    public bool IsColumn { get; init; } = Type.IsColumnByDefault;

    /// <summary>How wide its column is, in percent of the table (above 0, at most 100), or null for as wide as its values need.</summary>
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

    /// <summary>Why the value (not an empty one) is none that the field can have, or null if it is one.</summary>
    public Misfit? MisfitOf(FieldValue value)
    {
        if (value.IsLonger)
            return Type.TakesLongerValues ? null : Misfit.SeveralLines;
        if (Type == ListFieldType.Choice)
            return Values.Contains(value.Text) ? null : Misfit.NoneOfTheValues;
        if (Type.Read(value.Text) is not { } read)
            return Misfit.NotOfTheType;
        return Min is not null && ListFieldType.Compare(read, Min.Value) < 0 ? Misfit.TooSmall
            : Max is not null && ListFieldType.Compare(read, Max.Value) > 0 ? Misfit.TooLarge : null;
    }

    public bool Fits(FieldValue value) => MisfitOf(value) is null;

    /// <summary>
    /// What a list is ordered by where it is by this field (<see cref="ListFieldType.Compare"/>): the value, or the place of a choice among its
    /// values. Null for one that doesn't fit.
    /// </summary>
    public object? OrderOf(FieldValue value)
        => !Fits(value) ? null : Type == ListFieldType.Choice ? Values.Index().First(choice => choice.Item == value.Text).Index : Type.Read(value.Text);
}

/// <summary>The smallest or the largest value of a field.</summary>
/// <param name="Written">As it is written in the definition.</param>
public sealed record FieldLimit(string Written, object Value);

/// <summary>Why a value is none that its field can have.</summary>
public enum Misfit { SeveralLines, NotOfTheType, NoneOfTheValues, TooSmall, TooLarge }
