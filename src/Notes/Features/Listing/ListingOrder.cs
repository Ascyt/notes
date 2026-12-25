using Notes.Features.Lists.Fields;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;

namespace Notes.Features.Listing;

// The order of a listing is specified in docs/preferences/listing.md (Order). Keep the two in step.

/// <summary>What an entry of a listing is ordered by.</summary>
/// <param name="Name">Its name (for a bridge, the name it is mounted as).</param>
/// <param name="ShownName">What the listing shows: its title, its Markdown title, or its name.</param>
/// <param name="CanRead">Whether the user may read it: those they may not are ordered by name only, after the others.</param>
/// <param name="Info">What the disk knows of it (dates, size); null where that isn't known (an earlier state), which then orders by name.</param>
public sealed record OrderedEntry(string Name, string ShownName, bool IsDirectory, bool CanRead, FileSystemInfo? Info)
{
    /// <summary>For an item of a list that is ordered by a field: its value; null where it has none, and for anything that is no item.</summary>
    public OrderedValue? Value { get; init; }
}

/// <summary>What an item is ordered by where that is a field: the first value it has.</summary>
/// <param name="Value">What it is by its type (<see cref="ListField.OrderOf"/>), or null if it is none its field can have: those come after the
/// others, by their names.</param>
public sealed record OrderedValue(object? Value);

/// <summary>
/// The order of one part of a listing (<c>ordering</c>: by what, which way). Every part is ordered on its own (directories, files, media, and the
/// pinned of each), so entries of different kinds are never compared.
/// </summary>
public sealed record ListingOrder(string By, bool Descending)
{
    /// <summary>By name, descending: names that start with a date have the newest first.</summary>
    public static ListingOrder Default { get; } = new("name", Descending: true);

    public static ListingOrder Of(ResolvedOptions options) => new(options.OrderingBy, options.OrderingDescending);

    /// <summary>What <see cref="By"/> is for the field of the name.</summary>
    public static string ByField(string name) => OptionSetting.FieldPrefix + name;

    /// <summary>The name of the field it is by (<c>field:born</c>), or null.</summary>
    public string? Field => By.StartsWith(OptionSetting.FieldPrefix, StringComparison.Ordinal) ? By[OptionSetting.FieldPrefix.Length..] : null;

    /// <summary>
    /// The entries in this order: those the user may read first, by <see cref="By"/> (where two are the same by it, by their names), then the
    /// others by their names only, as an order by size or date would tell something about them beyond their name and kind.
    /// </summary>
    public IEnumerable<T> Apply<T>(IEnumerable<T> entries, Func<T, OrderedEntry> keyOf)
    {
        List<(T Entry, OrderedEntry Key)> keyed = [.. entries.Select(entry => (entry, keyOf(entry)))];
        // (A stable sort: the comparison decides everything but entries that are the same in all, which only bridges could be)
        return keyed.OrderBy(pair => pair.Key, Comparer<OrderedEntry>.Create(Compare)).Select(pair => pair.Entry);
    }

    private int Compare(OrderedEntry a, OrderedEntry b)
    {
        if (a.CanRead != b.CanRead)
            return a.CanRead ? -1 : 1;

        // (Last in either direction: turning the order around isn't to put all that is empty first)
        if (RankOf(a.Value) != RankOf(b.Value))
            return RankOf(a.Value).CompareTo(RankOf(b.Value));

        int byWhat = a.CanRead ? CompareBy(a, b) : 0;
        if (byWhat == 0)
            byWhat = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
        return Descending ? -byWhat : byWhat;
    }

    private static int RankOf(OrderedValue? value) => value switch
    {
        { Value: not null } => 0,
        { Value: null } => 1,
        null => 2
    };

    /// <summary>The comparison of what <see cref="By"/> names; 0 where it doesn't tell them apart (or doesn't apply), and the names decide.</summary>
    private int CompareBy(OrderedEntry a, OrderedEntry b) => By switch
    {
        "title" => StringComparer.OrdinalIgnoreCase.Compare(a.ShownName, b.ShownName),
        "modified" when a.Info is not null && b.Info is not null => a.Info.LastWriteTimeUtc.CompareTo(b.Info.LastWriteTimeUtc),
        // (Where the file system doesn't know when it was made, .NET gives the last change)
        "created" when a.Info is not null && b.Info is not null => a.Info.CreationTimeUtc.CompareTo(b.Info.CreationTimeUtc),
        // Directories have no size of their own (it would mean adding up all that is in them): by their names
        "size" when a.Info is FileInfo fileA && b.Info is FileInfo fileB => fileA.Length.CompareTo(fileB.Length),
        "type" when !a.IsDirectory && !b.IsDirectory
            => StringComparer.OrdinalIgnoreCase.Compare(Path.GetExtension(a.Name), Path.GetExtension(b.Name)),
        _ when a.Value is { Value: { } valueA } && b.Value is { Value: { } valueB } => ListFieldType.Compare(valueA, valueB),
        _ => 0
    };
}
