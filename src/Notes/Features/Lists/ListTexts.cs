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

    public virtual string FieldTwice(string where) => $"{where}: is there more than once (case is ignored).";
    public virtual string TooManyFields(string where, int max) => $"{where}: has more than {max} fields.";
    public virtual string NotAField(string where) => $"{where}: must be the type of the field, or an object with its \"type\".";

    public virtual string NotAType(string where, IEnumerable<string> types)
        => $"{where}: must be one of {string.Join(", ", types.Select(type => $"\"{type}\""))}.";

    public virtual string NotATitle(string where, int maxLength)
        => $"{where}: must be a text of at most {maxLength} characters, not only spaces, without control or invisible characters.";

    public virtual string OnlyOneDefault(string where) => $"{where}: must be a single value, as the field doesn't have \"many\".";
    public virtual string DefaultHasSeveralLines(string where, string type) => $"{where}: has several lines, which a \"{type}\" can't have.";

    public virtual string DefaultCantBeWritten(string where)
        => $"{where}: has a line in it that ends the field (another field, or code that isn't closed), so it can't be written into an item.";

    // Saving and deleting a definition

    public virtual string CantChange => "You can't change the definition of this list.";
    public virtual string NoDefinition => "This directory has no definition.";
    public virtual string CantBeRead => "The definition can't be read.";

    /// <summary>Said to whoever may change it, on the page of the directory and above the editor; why comes below.</summary>
    public virtual string SavedIsInvalid => "The definition of this list is not valid, so it is shown as an ordinary directory:";

    // The field in the comments of the definition that a directory without one is offered. The name has to be one that a field can have.

    public virtual string DefaultFieldName => "born";
    public virtual string DefaultFieldTitle => "Birthday";
    public virtual string DefaultFieldDescription => "When the person was born";

    // What each part means, in the editor

    public virtual string SchemaVersion => "The version of the format of this file. It is kept up to date.";

    public virtual string SchemaFields
        => "The fields of each Markdown file in this directory, by name, in the order they are shown and written into a new one.";

    public virtual string SchemaType => "What the values are:";
    public virtual string SchemaTypeLine => "One line of Markdown.";
    public virtual string SchemaTypeText => "Markdown of any length.";
    public virtual string SchemaTitle => "What the field is called where it is shown. Without it: its name.";
    public virtual string SchemaDescription => "What the field is for, as the tooltip of its title.";
    public virtual string SchemaRequired => "true: an item without a value doesn't follow the definition. It is saved all the same.";
    public virtual string SchemaMany => "true: the field may have several values.";
    public virtual string SchemaDefault => "What a new item has, written as in a file. With \"many\", it may be a list of values.";
    public virtual string SchemaColumn => "Whether the field is a column of the table. Without it: true, for a \"text\" false.";

    // What keeps an item from following the definition

    /// <summary>The head of a column, whose link orders the items by it.</summary>
    public virtual string OrderBy(string title) => $"Order by {title}";

    public virtual string DoesNotFollow => "This item doesn't follow the definition of the list:";
    public virtual string AtLine(int line, string reason) => $"Line {line}: {reason}";
    public virtual string MoreReasons(int count) => count == 1 ? "and 1 more" : $"and {count} more";
    public virtual string HasNoValue(string field) => $"`{field}` has no value";
    public virtual string IsMissing(string field) => $"`{field}` is missing";
    public virtual string HasSeveralLines(string field, string type) => $"`{field}` has several lines, which a `{type}` can't have";
    public virtual string IsThereTwice(string field) => $"`{field}` may have only one value";
    public virtual string IsNoField(string field) => $"`{field}` is no field of the list";
}
