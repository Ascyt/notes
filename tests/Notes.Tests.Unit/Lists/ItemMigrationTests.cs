using Notes.Features.Lists;
using Notes.Features.Lists.Changes;

namespace Notes.Tests.Unit.Lists;

/// <summary>What items become when the definition of their list changes (docs/usage/lists.md, When the definition changes).</summary>
public sealed class ItemMigrationTests
{
    private static string? Migrated(string before, string after, string item, params string[] deletedValues)
    {
        (ListDefinition old, ListDefinition changed) = (ListsInTest.Define(before), ListsInTest.Define(after));
        return new ItemMigration(changed, ListDefinitionChange.Between(old, changed), new HashSet<string>(deletedValues, StringComparer.OrdinalIgnoreCase))
            .TextFor(item);
    }

    // ---- Which fields changed

    [Theory]
    [InlineData("\"a\": \"line\"", "\"a\": \"int\"", "", "", "")]
    [InlineData("\"a\": \"line\"", "\"A\": \"line\"", "", "", "")]
    [InlineData("\"a\": \"line\"", "\"b\": \"line\"", "", "b", "a")]
    [InlineData("\"a\": \"line\"", "\"b\": { \"type\": \"line\", \"renamedFrom\": \"A\" }", "A>b", "", "")]
    // Followed already, or about something that isn't there
    [InlineData("\"b\": \"line\"", "\"b\": { \"type\": \"line\", \"renamedFrom\": \"a\" }", "", "", "")]
    [InlineData("\"c\": \"line\"", "\"b\": { \"type\": \"line\", \"renamedFrom\": \"a\" }", "", "b", "c")]
    [InlineData("\"a\": \"line\", \"b\": \"line\"", "\"b\": { \"type\": \"line\", \"renamedFrom\": \"a\" }", "", "", "a")]
    public void The_fields_that_changed(string before, string after, string renamed, string added, string removed)
    {
        ListDefinitionChange change = ListDefinitionChange.Between(ListsInTest.Define(before), ListsInTest.Define(after));
        Assert.Equal(renamed, string.Join(",", change.Renamed.Select(field => field.From + ">" + field.To.Name)));
        Assert.Equal(added, string.Join(",", change.Added.Select(field => field.Name)));
        Assert.Equal(removed, string.Join(",", change.Removed.Select(field => field.Name)));
    }

    // ---- Renaming

    [Fact]
    public void A_renamed_field_keeps_its_values_and_everything_around_it()
        => Assert.Equal("# John\r\n\r\nmobile::  1 \r\nText phone:: 2\r\n```\r\nphone:: 3\r\n```\r\nmobile::\r\n\r\n::  \r\n\\phone:: 4",
            Migrated("\"phone\": { \"type\": \"text\", \"many\": true }",
                "\"mobile\": { \"type\": \"text\", \"many\": true, \"renamedFrom\": \"phone\" }",
                "# John\r\n\r\nphone::  1 \r\nText phone:: 2\r\n```\r\nphone:: 3\r\n```\r\nPhone::\r\n\r\n::  \r\n\\phone:: 4"));

    // ---- Adding

    private const string Abc = "\"a\": \"line\", \"b\": \"line\", \"c\": \"line\"";

    [Theory]
    // After the field before it in the definition, wherever the item has that
    [InlineData("# X\n\na:: 1\nc:: 3\n", "# X\n\na:: 1\nb:: \nc:: 3\n")]
    [InlineData("c:: 3\nText\na:: 1", "c:: 3\nText\na:: 1\nb:: \n")]
    // Otherwise before the one after it
    [InlineData("# X\n\nText\nc:: 3\n", "# X\n\nText\nb:: \nc:: 3\n")]
    // An item without any field
    [InlineData("# X\n\nText\n", "# X\n\nb:: \n\nText\n")]
    [InlineData("# X", "# X\n\nb:: \n")]
    [InlineData("Text", "b:: \n\nText")]
    [InlineData("", "b:: \n")]
    [InlineData("a:: 1\r\nc:: 3\r\n", "a:: 1\r\nb:: \r\nc:: 3\r\n")]
    public void A_new_field_goes_where_the_definition_has_it(string item, string expected)
        => Assert.Equal(expected, Migrated("\"a\": \"line\", \"c\": \"line\"", Abc, item));

    [Fact]
    public void Several_new_fields_are_in_the_order_of_the_definition()
        => Assert.Equal("x:: \na:: 1\nb:: \nc:: \n", Migrated("\"a\": \"line\"", "\"x\": \"line\", " + Abc, "a:: 1\n"));

    [Fact]
    public void A_new_field_has_its_defaults()
        => Assert.Equal("a:: 1\nb:: x\nb:: y\n", Migrated("\"a\": \"line\"",
            "\"a\": \"line\", \"b\": { \"type\": \"line\", \"many\": true, \"default\": [\"x\", \"y\"] }", "a:: 1\n"));

    [Fact]
    public void Longer_values_are_set_apart()
    {
        Assert.Equal("a:: 1\n\nb::\nOne\n\nTwo\n::\n\nc:: 3\n", Migrated("\"a\": \"line\", \"c\": \"line\"",
            "\"a\": \"line\", \"b\": { \"type\": \"text\", \"default\": \"One\\n\\nTwo\" }, \"c\": \"line\"", "a:: 1\nc:: 3\n"));
        Assert.Equal("a::\nLong\n::\n\nb:: \n\nc:: 3\n", Migrated("\"a\": \"text\", \"c\": \"line\"",
            "\"a\": \"text\", \"b\": \"line\", \"c\": \"line\"", "a::\nLong\n::\n\nc:: 3\n"));
    }

    [Fact]
    public void An_item_is_left_alone_where_a_field_would_be_read_differently()
        // (The "::" is only text now, but would end the new field)
        => Assert.Null(Migrated("\"a\": \"line\"", "\"a\": \"line\", \"b\": \"line\"", "a:: 1\nText\n::\n"));

    // ---- Removing

    [Fact]
    public void Of_a_removed_field_only_the_empty_ones_go_unless_the_values_are_to_be_deleted()
    {
        const string before = "\"a\": \"line\", \"b\": { \"type\": \"text\", \"many\": true }, \"c\": \"line\"";
        const string after = "\"a\": \"line\", \"c\": \"line\"";
        const string item = "a:: 1\nb:: \n\nb::\nLong\n::\n\nc:: 3\nb:: 2\n\nb::\n\n::\n";
        Assert.Equal("a:: 1\n\nb::\nLong\n::\n\nc:: 3\nb:: 2\n", Migrated(before, after, item));
        Assert.Equal("a:: 1\n\nc:: 3\n", Migrated(before, after, item, "B"));
    }

    [Fact]
    public void A_field_that_stays_is_not_read_differently_without_another()
        // (Without b, the "::" would end a)
        => Assert.Null(Migrated("\"a\": \"line\", \"b\": \"line\"", "\"a\": \"line\"", "a::\nb:: 1\nText\n::\n", "b"));

    [Fact]
    public void All_at_once()
        => Assert.Equal("# John\n\nborn:: 1990\nemail:: none\nmobile:: 1\n\nabout::\nText\n::\n", Migrated(
            "\"born\": \"line\", \"phone\": \"line\", \"fax\": \"line\", \"about\": \"text\"",
            "\"born\": \"line\", \"email\": { \"type\": \"line\", \"default\": \"none\" }, \"mobile\": { \"type\": \"line\", \"renamedFrom\": \"phone\" }, \"about\": \"text\"",
            "# John\n\nborn:: 1990\nphone:: 1\nfax:: \n\nabout::\nText\n::\n"));
}
