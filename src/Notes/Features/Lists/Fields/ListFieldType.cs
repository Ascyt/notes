using System.Globalization;
using System.Numerics;
using Notes.Features.Markdown.References;

namespace Notes.Features.Lists.Fields;

// The types are specified in docs/administration/lists.md (Types). Keep the two in step.

/// <summary>How the values of a type are shown.</summary>
public enum ValueDisplay
{
    /// <summary>As the Markdown they are.</summary>
    Markdown,

    /// <summary>Exactly as they are written.</summary>
    AsWritten,

    /// <summary>As a check mark or a cross.</summary>
    Switch,

    /// <summary>As the entry they lead to (<see cref="ItemReferences"/>).</summary>
    Reference
}

/// <summary>The types whose values are ordered together.</summary>
public enum ValueKind
{
    /// <summary>By the alphabet, as they are written.</summary>
    Alphabet,
    Number,
    Time,
    Choice,
    Switch
}

/// <summary>The value of a field with several types, for its place among the others (<see cref="ListFieldType.Compare"/>).</summary>
/// <param name="Group">The place of its kind among those of the field.</param>
public sealed record GroupedValue(int Group, object Value);

/// <summary>What the values of a field are. Those that C# has a type for are read as values of that type.</summary>
public sealed class ListFieldType
{
    private readonly Func<string, object?> _read;

    private ListFieldType(string name, Func<string, object?> read) => (Name, _read) = (name, read);

    /// <summary>As it is written in a definition.</summary>
    public string Name { get; }

    public ValueDisplay Display { get; private init; } = ValueDisplay.AsWritten;

    public ValueKind Kind { get; private init; }

    /// <summary>
    /// Of the types that a value fits, the one with the lowest counts. (Nearly everything can be a keyword, also a number, so a reference comes
    /// after them.)
    /// </summary>
    public int Rank => Array.IndexOf(MostSpecificFirst, Name);

    private static readonly string[] MostSpecificFirst =
    [
        "choice", "bool", "DateOnly", "DateTime", "byte", "sbyte", "ushort", "short", "uint", "int", "ulong", "long", "decimal", "float", "double",
        "char", "reference", "string", "line", "text"
    ];

    /// <summary>Whether a value may have several lines.</summary>
    public bool TakesLongerValues { get; private init; }

    /// <summary>Whether its fields are columns of the table where they don't say so.</summary>
    public bool IsColumnByDefault { get; private init; } = true;

    /// <summary>Whether its fields can have a smallest and a largest value.</summary>
    public bool HasLimits { get; private init; }

    /// <summary>One line of Markdown.</summary>
    public static ListFieldType Line { get; } = new("line", text => text) { Display = ValueDisplay.Markdown };

    /// <summary>Markdown of any length.</summary>
    public static ListFieldType Text { get; } = new("text", text => text)
    {
        Display = ValueDisplay.Markdown, TakesLongerValues = true, IsColumnByDefault = false
    };

    /// <summary>One of the values that the field lists.</summary>
    public static ListFieldType Choice { get; } = new("choice", text => text) { Kind = ValueKind.Choice };

    /// <summary>A path or a keyword.</summary>
    public static ListFieldType Reference { get; } = new("reference", EntryReference.ParseWhole) { Display = ValueDisplay.Reference };

    private const NumberStyles WithPoint = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

    /// <summary>In the order they are offered.</summary>
    public static IReadOnlyList<ListFieldType> All { get; } =
    [
        Line, Text, new("string", text => text), new("char", text => text.Length == 1 ? text[0] : null), Choice,
        Number<int>("int"), Number<long>("long"), Number<short>("short"), Number<sbyte>("sbyte"),
        Number<uint>("uint"), Number<ulong>("ulong"), Number<ushort>("ushort"), Number<byte>("byte"),
        Number<decimal>("decimal", WithPoint),
        Number<double>("double", WithPoint | NumberStyles.AllowExponent), Number<float>("float", WithPoint | NumberStyles.AllowExponent),
        new("bool", text => text switch { "true" => true, "false" => false, _ => null }) { Display = ValueDisplay.Switch, Kind = ValueKind.Switch },
        new("DateOnly", ReadDate) { HasLimits = true, Kind = ValueKind.Time }, new("DateTime", ReadTime) { HasLimits = true, Kind = ValueKind.Time },
        Reference
    ];

    /// <summary>The value that is written (on one line, without space around it), or null if it is none of the type.</summary>
    public object? Read(string written) => _read(written);

    /// <summary>The value as one that can be compared with those of the other types of its kind.</summary>
    /// <param name="isMax">Whether it is a largest value: a day is all of it then, otherwise its first moment.</param>
    public object? ReadForSeveral(string written, bool isMax = false) => Read(written) switch
    {
        DateOnly day => day.ToDateTime(isMax ? TimeOnly.MaxValue : TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime(),
        // (By what is written, as 0.1 is not the same number for each type. The exact one decides where a double can't tell two apart)
        { } when Kind == ValueKind.Number => (double.Parse(written, NumberStyles.Float, CultureInfo.InvariantCulture),
            decimal.TryParse(written, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal exact) ? exact : 0),
        { } value => value,
        null => null
    };

    /// <summary>Which of two values of a field comes first.</summary>
    public static int Compare(object a, object b)
    {
        if (a is GroupedValue groupedA && b is GroupedValue groupedB)
            return groupedA.Group != groupedB.Group ? groupedA.Group.CompareTo(groupedB.Group) : Compare(groupedA.Value, groupedB.Value);
        (a, b) = (Comparable(a), Comparable(b));
        return a is string textA && b is string textB ? StringComparer.OrdinalIgnoreCase.Compare(textA, textB) : Comparer<object>.Default.Compare(a, b);

        // (Text by the alphabet, a reference by how it is written)
        static object Comparable(object value) => value switch { char c => c.ToString(), EntryReference reference => reference.Text, _ => value };
    }

    private static ListFieldType Number<T>(string name, NumberStyles styles = NumberStyles.AllowLeadingSign) where T : struct, INumber<T>
        // (.NET reads a number that is too large for a floating-point one as infinity, and leaves out NULs at the end)
        => new(name, text => T.TryParse(text, styles, CultureInfo.InvariantCulture, out T number) && T.IsFinite(number) && !text.Contains('\0') ? number : null)
        {
            HasLimits = true, Kind = ValueKind.Number
        };

    private static object? ReadDate(string text)
        => DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date) ? date : null;

    private static readonly string[] LocalTimes = ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss"];
    private static readonly string[] UtcTimes = [.. LocalTimes.Select(format => format + "'Z'")];

    /// <summary>In UTC, so that times with and without a <c>Z</c> can be compared.</summary>
    private static object? ReadTime(string text)
    {
        bool isUtc = text.EndsWith('Z');
        DateTimeStyles zone = isUtc ? DateTimeStyles.AssumeUniversal : DateTimeStyles.AssumeLocal;
        return DateTime.TryParseExact(text, isUtc ? UtcTimes : LocalTimes, CultureInfo.InvariantCulture, zone | DateTimeStyles.AdjustToUniversal,
            out DateTime time) ? time : null;
    }
}
