using Notes.Features.Lists.Fields;

namespace Notes.Features.Lists;

/// <summary>
/// The texts of lists: what is wrong with a definition (<see cref="ListDefinitionReader"/>), what each part of it means in the editor (<see
/// cref="ListDefinitionSchema"/>), and what keeps an item from following it (<see cref="ItemChecker"/>). A site with texts of its own derives
/// from this class and registers it in place of this one, as for <see cref="Components.Toolbar.ToolbarTexts"/>. An error starts with where it
/// is in the file (<c>fields.born.type</c>), which is passed in as it is.
/// </summary>
public class ListTexts
{
    // What is wrong with a definition

    public virtual string NotAFieldName(string where, int maxLength)
        => $"{where}: is not a name a field can have. It starts with a letter and has only letters, digits, - and _, at most {maxLength} characters.";

    public virtual string EitherFieldsOrFieldsFrom(string fields, string fieldsFrom)
        => $"The definition needs either \"{fields}\", or \"{fieldsFrom}\" with the path of a list that has them, and not both.";

    /// <summary>Said whatever is wrong with the path, as it may lead to something that the user must not know of.</summary>
    public virtual string NoListToTakeFrom(string where, string path)
        => $"{where}: \"{path}\" is no list that you may open and that has fields to take. It may also not take its own from this list.";

    /// <summary>The same of a definition that is saved already.</summary>
    public virtual string FieldsNotFound(string where, string path)
        => $"{where}: there are no fields to take at \"{path}\" now. That directory is gone, is no list any more, has a definition that isn't valid, or is in an archived directory that is zipped.";

    public virtual string FieldTwice(string where) => $"{where}: is there more than once (case is ignored).";
    public virtual string TooManyFields(string where, int max) => $"{where}: has more than {max} fields.";
    public virtual string NotAField(string where) => $"{where}: must be the type of the field, a list of types, or an object with its \"type\".";

    public virtual string NotAType(string where, IEnumerable<string> types)
        => $"{where}: must be one of {string.Join(", ", types.Select(type => $"\"{type}\""))}.";

    public virtual string NotATitle(string where, int maxLength)
        => $"{where}: must be a text of at most {maxLength} characters, not only spaces, without control or invisible characters.";

    public virtual string OnlyOneDefault(string where) => $"{where}: must be a single value, as the field doesn't have \"many\".";

    /// <summary>A default or a limit that isn't one of the values of the field.</summary>
    /// <param name="why">As <see cref="WhyNot"/> says it, with names in backticks.</param>
    public virtual string NotAValue(string where, string why) => $"{where}: {why.Replace('`', '"')}.";

    public virtual string NotForTheType(string where, IReadOnlyList<string> types)
        => $"{where}: is nothing that a {OneOf(types).Replace('`', '"')} can have.";
    public virtual string MinAboveMax(string where) => $"{where}: is above \"max\".";
    public virtual string NotAPercentage(string where) => $"{where}: must be a number above 0 and at most 100.";
    public virtual string WidthsAboveAll(string where, string key) => $"{where}: the \"{key}\" of all columns together must be at most 100.";
    public virtual string NeedsValues(string where) => $"{where}: needs \"values\", the list of what can be chosen.";
    public virtual string EmptyList(string where) => $"{where}: has nothing in it.";
    public virtual string ListedTwice(string where) => $"{where}: is there more than once.";

    public virtual string NotAChoice(string where, int maxLength)
        => $"{where}: must be a text of one line, at most {maxLength} characters, without space around it and without control or invisible characters.";

    public virtual string NotADirectory(string where)
        => $"{where}: must be the path of a directory, from the root (\"/dogs\") or from this one (\"./dogs\", \"../dogs\").";

    public virtual string DefaultCantBeWritten(string where)
        => $"{where}: has a line in it that ends the field (another field, or code that isn't closed), so it can't be written into an item.";

    public virtual string NotAnOverflow(string where, IEnumerable<string> values)
        => $"{where}: must be one of {string.Join(", ", values.Select(value => $"\"{value}\""))}.";

    public virtual string RenamedFromAField(string where, string name)
        => $"{where}: \"{name}\" is a field of its own here, so it can't be told which of the two the items mean. Leave one of them out.";

    public virtual string RenamedFromTheSame(string where, string name) => $"{where}: another field was \"{name}\" before, too.";

    // Saving and deleting a definition

    public virtual string CantChange => "You can't change the definition of this list.";

    /// <summary>What was asked for depends on the definition that was there, which someone else saved meanwhile.</summary>
    public virtual string ChangedMeanwhile => "The definition was changed by someone else meanwhile, so nothing was saved. Copy your text, load the page again and put it in there.";

    /// <summary>While the items of all lists that use the definition were about to be changed.</summary>
    public virtual string AnotherListUsesIt => "Another list just began to use this definition, so nothing was saved. Try again.";

    public virtual string CanBeSavedWithoutItems => "The definition can still be saved without changing the items.";
    public virtual string ItemsCancelled => "Changing the items was cancelled. Nothing was changed, and the definition wasn't saved.";

    public virtual string ItemsNotChanged
        => "The items could not be changed, as one of them is in use on the server or can't be written. Nothing was changed, and the definition wasn't saved.";

    /// <summary>For who was told already that it is saved, wherever they are now.</summary>
    /// <param name="why">Such as <see cref="ItemsCancelled"/>.</param>
    public virtual string PutBack(string address, string why) => $"The definition of {address} is as it was before. {why}";

    /// <summary>A request that no page sends.</summary>
    public virtual string NoRemovedField(string name) => $"'{name}' is not a field that the new definition removes. Nothing was saved.";

    public virtual string NoDefinition => "This directory has no definition.";
    public virtual string CantBeRead => "The definition can't be read.";

    /// <summary>Said to whoever may change it, on the page of the directory and above the editor; why comes below.</summary>
    public virtual string SavedIsInvalid => "The definition of this list is not valid, so it is shown as an ordinary directory:";

    // What each part means, in the editor

    public virtual string SchemaVersion => "The version of the format of this file. It is kept up to date.";

    public virtual string SchemaFields
        => "The fields of each Markdown file in this directory, by name, in the order they are shown and written into a new one. Either this or \"fieldsFrom\" is needed.";

    public virtual string SchemaFieldsFrom
        => "In place of \"fields\": the directory of another list, whose fields this one has too, from the root (\"/people\") or from this directory (\"./people\", \"../people\").";

    public virtual string SchemaField => "A field, by its name: only its type (or a list of several), or an object with its type and more.";
    public virtual string SchemaType => "What the values are. A list of several types: each value is one of them, and the most specific one it fits counts.";
    public virtual string SchemaTypeLine => "One line of Markdown.";
    public virtual string SchemaTypeText => "Markdown of any length.";
    public virtual string SchemaTypeString => "One line, shown exactly as it is written.";
    public virtual string SchemaTypeChar => "A single character.";
    public virtual string SchemaTypeChoice => "One of the values that \"values\" lists.";
    public virtual string SchemaTypeWholeNumber(string min, string max) => $"A whole number from {min} to {max}.";
    public virtual string SchemaTypeDecimal => "A number with a decimal point, exact to 28 digits: 19.99";
    public virtual string SchemaTypeFloatingPoint(int digits) => $"A floating-point number with about {digits} exact digits: 6.02e23";
    public virtual string SchemaTypeBool => "true or false.";
    public virtual string SchemaTypeDateOnly => "A day: 2026-12-13";
    public virtual string SchemaTypeDateTime => "A day and a time: 2026-12-13T10:42, with a Z at the end for UTC.";
    public virtual string SchemaTypeReference => "A path or a keyword that leads to an entry.";
    public virtual string SchemaTitle => "What the field is called where it is shown. Without it: its name.";
    public virtual string SchemaDescription => "What the field is for, as the tooltip of its title.";
    public virtual string SchemaRequired => "true: an item without a value doesn't follow the definition. It is saved all the same.";
    public virtual string SchemaMany => "true: the field may have several values.";
    public virtual string SchemaDefault => "What a new item has, written as in a file. With \"many\", it may be a list of values.";

    public virtual string SchemaRenamedFrom
        => "The name the field had before. Saving the definition then renames it in the items too, if you want that, and takes this out of the definition.";

    public virtual string SchemaColumn => "Whether the field is a column of the table. Without it: true.";
    public virtual string SchemaOverflow => "What happens to a value that is wider than its column. Without it: \"cut\".";

    public virtual string SchemaOverflowValue(Overflow overflow) => overflow switch
    {
        Overflow.Wrap => "It has as many lines as it needs.",
        Overflow.Scroll => "It is on one line, which scrolls sideways.",
        _ => "It is on one line, which ends with \"…\"."
    };

    public virtual string SchemaFixedWidthPercent => "How wide its column is, in percent of the width that is seen of the table, at most 100 for all columns together. Without it: as wide as its values need.";
    public virtual string SchemaMin => "The smallest value. Only for numbers, DateOnly and DateTime.";
    public virtual string SchemaMax => "The largest value. Only for numbers, DateOnly and DateTime. If both of these are types of the field, a day is all of it.";
    public virtual string SchemaValues => "What can be chosen, in the order the items are ordered by. Only for a \"choice\", which needs it.";

    public virtual string SchemaTo
        => "The directories the entry may be in, from the root (\"/dogs\") or from the one of the list (\"./dogs\", \"../dogs\"). Without it: any. Only for a \"reference\".";

    public virtual string SchemaReferenceType
        => "How the reference is shown: \"default\" (with a card), \"link\" (without it) or \"inplace\" (what is in the entry), or an object with more. Only for a \"reference\".";

    public virtual string SchemaReferenceTitle => "What the reference is shown as. null, and without it: the title of the entry.";

    // What keeps an item from following the definition

    /// <summary>The head of a column, whose link orders the items by it.</summary>
    public virtual string OrderBy(string title) => $"Order by {title}";

    /// <summary>The same where the items are ordered by the column already, and the link takes that back.</summary>
    public virtual string ClearOrder => "Back to the usual order";

    public virtual string DoesNotFollow => "This item doesn't follow the definition of the list:";
    public virtual string AtLine(int line, string reason) => $"Line {line}: {reason}";
    public virtual string MoreReasons(int count) => count == 1 ? "and 1 more" : $"and {count} more";
    public virtual string HasNoValue(string field) => $"`{field}` has no value";
    public virtual string IsMissing(string field) => $"`{field}` is missing";

    /// <param name="why">As <see cref="WhyNot"/> says it.</param>
    public virtual string DoesNotFit(string field, string why) => $"`{field}` {why}";

    /// <summary>Why a value is none of the field, as the end of a sentence about it, with names and values in backticks.</summary>
    public string WhyNot(ListField field, Misfit misfit) => misfit switch
    {
        Misfit.SeveralLines => HasSeveralLines(NamesOf(field)),
        Misfit.NoneOfTheValues => IsNoneOf(field.Values),
        Misfit.TooSmall => IsBelow(field.Min!.Written),
        Misfit.TooLarge => IsAbove(field.Max!.Written),
        _ => IsNotA(NamesOf(field))
    };

    private static IReadOnlyList<string> NamesOf(ListField field) => [.. field.Types.Select(type => type.Name)];

    /// <summary>Types or examples in backticks: <c>`int` or `line`</c>.</summary>
    protected virtual string OneOf(IEnumerable<string> names) => string.Join(" or ", names.Select(name => $"`{name}`"));

    public virtual string HasSeveralLines(IReadOnlyList<string> types) => $"has several lines, which a {OneOf(types)} can't have";
    public virtual string IsBelow(string min) => $"is below `{min}`";
    public virtual string IsAbove(string max) => $"is above `{max}`";

    public virtual string IsNoneOf(IReadOnlyList<string> values)
    {
        const int most = 10;
        string named = string.Join(", ", values.Take(most).Select(value => $"`{value}`"));
        return $"is none of {named}" + (values.Count > most ? $" and {values.Count - most} more" : "");
    }

    /// <summary>For what is written another way than most would guess, with an example.</summary>
    public virtual string IsNotA(IReadOnlyList<string> types)
    {
        if (types is ["bool"])
            return "is not a valid `bool`, which is `true` or `false`";
        if (types is ["reference"])
            return "is not a valid `reference`, which is a path (`./rex.md`) or a keyword";
        string[] examples = [.. types.Select(ExampleOf).OfType<string>()];
        return $"is not a valid {OneOf(types)}" + (examples.Length > 0 ? ", such as " + OneOf(examples) : "");

        static string? ExampleOf(string type) => type switch
        {
            "bool" => "true",
            "DateOnly" => "2026-12-13",
            "DateTime" => "2026-12-13T10:42",
            "reference" => "./rex.md",
            _ => null
        };
    }

    public virtual string IsThereTwice(string field) => $"`{field}` may have only one value";
    public virtual string IsNoField(string field) => $"`{field}` is no field of the list";
}
