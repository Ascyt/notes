using Notes.Features.Listing;
using Notes.Features.Lists;

namespace Notes.Tests.Unit.Listing;

/// <summary>The order of a list by a field (docs/usage/lists.md, Order).</summary>
public sealed class FieldOrderTests
{
    private static OrderedEntry Item(string name, string? value, bool fits = true, bool canRead = true)
        => new(name, name, IsDirectory: false, canRead, Info: null) { Value = value is null ? null : new OrderedValue(ListFieldType.Line, value, fits) };

    private static readonly OrderedEntry[] Items =
    [
        Item("unreadable", null, canRead: false), Item("a-empty", null), Item("wrong", "0", fits: false), Item("second", "b"), Item("z-empty", null),
        Item("third-2", "C"), Item("first", "a"), Item("third-1", "c")
    ];

    private static string[] InOrder(bool descending)
        => [.. new ListingOrder("field:x", descending).Apply(Items, item => item).Select(item => item.Name)];

    [Fact]
    public void Items_go_by_their_values_and_the_names_decide_between_the_same()
        => Assert.Equal(["first", "second", "third-1", "third-2", "wrong", "a-empty", "z-empty", "unreadable"], InOrder(descending: false));

    [Fact]
    public void Turned_around_what_has_no_value_that_fits_stays_last()
        => Assert.Equal(["third-2", "third-1", "second", "first", "wrong", "z-empty", "a-empty", "unreadable"], InOrder(descending: true));
}
