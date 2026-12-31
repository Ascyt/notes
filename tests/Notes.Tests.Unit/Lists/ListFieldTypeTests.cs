using System.Globalization;
using Notes.Features.Lists.Fields;
using Notes.Features.Markdown.Fields;

namespace Notes.Tests.Unit.Lists;

/// <summary>Which values each type has (docs/administration/lists.md, Types), and their order.</summary>
public sealed class ListFieldTypeTests
{
    private static ListField Field(string type, string more = "") => ListsInTest.Define($"\"x\": {{ \"type\": \"{type}\"{more} }}").Fields[0];

    private static FieldValue Value(string text, bool isLonger = false) => new("x", text, isLonger, 1, IsCut: false);

    [Theory]
    [InlineData("line", "*a* 1. b")]
    [InlineData("string", "*a*")]
    [InlineData("char", "ä")]
    [InlineData("sbyte", "-128")]
    [InlineData("byte", "255")]
    [InlineData("short", "-32768")]
    [InlineData("ushort", "65535")]
    [InlineData("int", "+5")]
    [InlineData("int", "007")]
    [InlineData("long", "9223372036854775807")]
    [InlineData("ulong", "18446744073709551615")]
    [InlineData("decimal", "19.99")]
    [InlineData("decimal", "-0.10")]
    [InlineData("double", "6.02e23")]
    [InlineData("double", "-1.5E-3")]
    [InlineData("float", "3")]
    [InlineData("bool", "true")]
    [InlineData("bool", "false")]
    [InlineData("DateOnly", "2024-02-29")]
    [InlineData("DateTime", "2026-12-13T10:42")]
    [InlineData("DateTime", "2026-12-13T10:42:15")]
    [InlineData("DateTime", "2026-12-13T10:42Z")]
    [InlineData("reference", "./rex.md")]
    [InlineData("reference", "/dogs/rex%20the%20dog.md#food:inplace")]
    [InlineData("reference", "@rex")]
    [InlineData("reference", "@rex#food")]
    [InlineData("reference", "< @rex:link >")]
    public void A_value_of_the_type(string type, string value) => Assert.Null(Field(type).MisfitOf(Value(value)));

    [Theory]
    [InlineData("char", "ab")]
    [InlineData("char", "😀")] // (two for C#)
    [InlineData("sbyte", "128")]
    [InlineData("byte", "-1")]
    [InlineData("int", "3.0")]
    [InlineData("int", "1,000")]
    [InlineData("int", "1 000")]
    [InlineData("int", "1e3")]
    [InlineData("int", "٣")] // (a digit of another script)
    [InlineData("int", "2147483648")]
    [InlineData("decimal", "19,99")]
    [InlineData("decimal", "$5")]
    [InlineData("decimal", "1e3")]
    [InlineData("double", "NaN")]
    [InlineData("double", "Infinity")]
    [InlineData("double", "∞")]
    [InlineData("double", "1e999")]
    [InlineData("float", "1e39")]
    [InlineData("bool", "True")]
    [InlineData("bool", "yes")]
    [InlineData("DateOnly", "2026-02-29")]
    [InlineData("DateOnly", "13.12.2026")]
    [InlineData("DateOnly", "2026-1-2")]
    [InlineData("DateOnly", "2026-12-13T10:42")]
    [InlineData("DateTime", "2026-12-13")]
    [InlineData("DateTime", "2026-12-13 10:42")]
    [InlineData("DateTime", "2026-12-13T10:42+01:00")]
    [InlineData("reference", "Rex the dog")]
    [InlineData("reference", "#rex#food")] // (no keyword starts with #)
    [InlineData("reference", "./rex.md, ./tom.md")]
    [InlineData("reference", "./rex.md.")]
    [InlineData("reference", "[Rex](./rex.md)")]
    [InlineData("reference", "https://example.com/")]
    public void No_value_of_the_type(string type, string value) => Assert.Equal(Misfit.NotOfTheType, Field(type).MisfitOf(Value(value)));

    [Fact]
    public void Only_a_text_has_several_lines()
    {
        foreach (ListFieldType type in ListFieldType.All)
            Assert.Equal(type == ListFieldType.Text ? null : Misfit.SeveralLines, new ListField("x", type).MisfitOf(Value("5", isLonger: true)));
    }

    [Fact]
    public void Limits_are_included_and_a_choice_is_exactly_one_of_its_values()
    {
        ListField size = Field("double", ", \"min\": 1, \"max\": 2.5");
        Assert.Equal([Misfit.TooSmall, null, null, Misfit.TooLarge], new[] { "0.99", "1.0", "2.50", "2.51" }.Select(value => size.MisfitOf(Value(value))));

        ListField status = Field("choice", ", \"values\": [\"family\", \"friend\"]");
        Assert.Equal([null, Misfit.NoneOfTheValues], new[] { "friend", "Friend" }.Select(value => status.MisfitOf(Value(value))));
    }

    [Theory]
    [InlineData("int", "-5", "2", "10")]
    [InlineData("decimal", "1.5", "1.50", "10")] // (the same: in the order they were in)
    [InlineData("double", "2", "1e2", "1e10")]
    [InlineData("DateOnly", "1999-12-31", "2000-01-01", "2000-01-02")]
    [InlineData("DateTime", "2026-12-13T10:42", "2026-12-13T10:42:01", "2026-12-14T00:00")]
    [InlineData("bool", "false", "true", "true")]
    [InlineData("string", "a", "B", "c")]
    [InlineData("char", "a", "B", "c")]
    [InlineData("reference", "./a.md", "./B.md", "./c.md")]
    [InlineData("choice", "small", "medium", "large")]
    public void The_order_is_that_of_the_type(string type, string first, string second, string third)
    {
        ListField field = Field(type, type == "choice" ? ", \"values\": [\"small\", \"medium\", \"large\"]" : "");
        object[] values = [.. new[] { first, second, third }.Select(value => field.OrderOf(Value(value))!)];

        Assert.Equal(values, new[] { values[2], values[0], values[1] }.OrderBy(value => value, Comparer<object>.Create(ListFieldType.Compare)));
        Assert.True(ListFieldType.Compare(values[0], values[2]) < 0);
        Assert.Null(field.OrderOf(Value("a b\n", isLonger: true)));
    }

    private static ListField Several(string types, string more = "") => ListsInTest.Define($"\"x\": {{ \"type\": [{types}]{more} }}").Fields[0];

    [Fact]
    public void Every_type_has_a_place_among_the_others()
        => Assert.Equal(ListFieldType.All.Count, ListFieldType.All.Select(type => type.Rank).Where(rank => rank >= 0).Distinct().Count());

    [Theory]
    [InlineData("\"DateOnly\", \"DateTime\"", "2026-12-13", "DateOnly")]
    [InlineData("\"DateOnly\", \"DateTime\"", "2026-12-13T10:42", "DateTime")]
    [InlineData("\"DateOnly\", \"DateTime\"", "soon", null)]
    [InlineData("\"line\", \"int\"", "5", "int")]
    [InlineData("\"line\", \"int\"", "5.5", "line")]
    [InlineData("\"reference\", \"DateOnly\"", "2026-12-13", "DateOnly")] // (which could be a keyword)
    [InlineData("\"line\", \"reference\"", "@rex", "reference")]
    [InlineData("\"line\", \"reference\"", "my neighbor", "line")]
    [InlineData("\"line\", \"string\"", "*a*", "string")]
    [InlineData("\"int\", \"decimal\"", "5", "int")]
    public void The_most_specific_type_counts_wherever_it_is_written(string types, string value, string? type)
    {
        Assert.Equal(type, Several(types).TypeOf(Value(value))?.Name);
        Assert.Equal(type is null ? Misfit.NotOfTheType : null, Several(types).MisfitOf(Value(value)));
        Assert.Equal(type, Several(string.Join(", ", types.Split(", ").Reverse())).TypeOf(Value(value))?.Name);
    }

    [Fact]
    public void A_choice_with_another_type_is_that_only_for_its_values()
    {
        ListField field = Several("\"line\", \"choice\"", ", \"values\": [\"a\"]");
        Assert.Equal(["choice", "line"], new[] { "a", "b" }.Select(value => field.TypeOf(Value(value))!.Name));
        Assert.Equal(Misfit.NotOfTheType, Several("\"int\", \"choice\"", ", \"values\": [\"a\"]").MisfitOf(Value("b")));
    }

    [Fact]
    public void Only_with_a_text_among_them_it_may_have_several_lines()
    {
        Assert.Equal("text", Several("\"int\", \"text\"").TypeOf(Value("5", isLonger: true))!.Name);
        Assert.Equal(Misfit.SeveralLines, Several("\"int\", \"line\"").MisfitOf(Value("5", isLonger: true)));
    }

    [Theory]
    [InlineData("2026-01-01", "2026-12-31", "2025-12-31T23:59 2026-01-01 2026-01-01T00:00 2026-12-31 2026-12-31T23:59:59 2027-01-01 2027-01-01T00:00", "<    >>")]
    [InlineData("2026-01-01T12:00", "2026-12-31T12:00", "2026-01-01 2026-01-01T12:00 2026-12-31 2026-12-31T12:01", "<  >")]
    [InlineData("0001-01-01", "9999-12-31", "0001-01-01 9999-12-31T23:59", "")]
    public void A_day_is_its_first_moment_but_as_the_largest_value_all_of_it(string min, string max, string values, string expected)
    {
        ListField field = Several("\"DateOnly\", \"DateTime\"", $", \"min\": \"{min}\", \"max\": \"{max}\"");
        string found = string.Concat(values.Split(' ').Select(value => field.MisfitOf(Value(value)) switch
        {
            null => " ", Misfit.TooSmall => "<", Misfit.TooLarge => ">", _ => "?"
        }));
        Assert.Equal(expected, found.TrimEnd());
    }

    [Fact]
    public void Limits_are_only_for_the_values_of_their_kind()
    {
        ListField field = Several("\"int\", \"decimal\", \"DateOnly\", \"line\"", ", \"min\": 1.5, \"max\": \"2026-12-31\"");
        Assert.Equal([Misfit.TooSmall, null, null, Misfit.TooLarge, null],
            new[] { "1", "2", "2020-01-01", "2027-01-01", "soon" }.Select(value => field.MisfitOf(Value(value))));
    }

    [Theory]
    [InlineData("\"DateOnly\", \"DateTime\"", "2026-12-12T23:59 2026-12-13 2026-12-13T10:42 2026-12-14")]
    [InlineData("\"int\", \"decimal\", \"double\"", "-1e30 -2 0.05 1e-1 0.11 1 1.5 9 1e1 1e300")]
    [InlineData("\"long\", \"decimal\"", "9007199254740992 9007199254740992.5 9007199254740993")]
    // In the groups of the types as they are written, what is ordered by the alphabet together
    [InlineData("\"DateOnly\", \"line\", \"int\", \"reference\"", "2026-01-01 2027-01-01 ./carl.md @anna Bert 5 10")]
    public void Values_of_several_types_have_one_order(string types, string inOrder)
    {
        ListField field = Several(types);
        string[] values = inOrder.Split(' ');
        Assert.Equal(values, values.Reverse().OrderBy(value => field.OrderOf(Value(value))!, Comparer<object>.Create(ListFieldType.Compare)));
    }

    [Fact]
    public void Times_with_and_without_a_zone_are_compared_as_the_moments_they_are()
    {
        ListField field = Field("DateTime");
        DateTime local = new(2026, 7, 1, 12, 0, 0, DateTimeKind.Local);
        string utc = local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm'Z'", CultureInfo.InvariantCulture);

        Assert.Equal(field.OrderOf(Value(utc)), field.OrderOf(Value("2026-07-01T12:00")));
    }

    [Fact]
    public void The_language_of_the_server_changes_nothing()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-AT");
            Assert.Equal(19.99m, Field("decimal").OrderOf(Value("19.99")));
            Assert.Null(Field("decimal").OrderOf(Value("19,99")));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
