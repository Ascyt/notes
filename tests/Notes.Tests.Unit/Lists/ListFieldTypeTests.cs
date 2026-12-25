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
    [InlineData("reference", "#rex#food")]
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
