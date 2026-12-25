using Notes.Features.Configuration;
using Notes.Features.Lists;

namespace Notes.Tests.Unit.Lists;

/// <summary>Reading a <c>.listdef.json</c> (docs/administration/lists.md, The file).</summary>
public sealed class ListDefinitionReaderTests
{
    [Fact]
    public void Fields_are_in_their_order_with_what_they_say()
    {
        ListDefinition definition = ListsInTest.Define("""
            // the name isn't among them
            "phone": "line",
            "born": { "type": "line", "title": "Birthday", "description": "Of the person", "required": true, "column": false },
            "about": { "type": "text" },
            "pets": { "type": "line", "many": true, "default": ["Rex", "Tom"] },
            "größe": { "type": "text", "column": true, "default": "One\n\nTwo" }
            """);

        Assert.Equal(["phone", "born", "about", "pets", "größe"], definition.Fields.Select(field => field.Name));
        ListField phone = definition.Fields[0], born = definition.Find("BORN")!;
        Assert.Equal((ListFieldType.Line, null, false, false, true), (phone.Type, phone.Title, phone.IsRequired, phone.IsMany, phone.IsColumn));
        Assert.Equal(("Birthday", "Of the person", true, false), (born.Title, born.Description, born.IsRequired, born.IsColumn));
        Assert.False(definition.Find("about")!.IsColumn);
        Assert.Equal(["Rex", "Tom"], definition.Find("pets")!.Defaults);
        Assert.Equal((true, "One\n\nTwo"), (definition.Find("größe")!.IsColumn, definition.Find("größe")!.Defaults[0]));
        Assert.Null(definition.Find("name"));
    }

    [Fact]
    public void A_definition_may_have_no_fields_yet()
        => Assert.Empty(ListsInTest.Define("").Fields);

    [Fact]
    public void The_definition_that_is_offered_is_valid_and_what_its_comments_show_too()
    {
        string offered = new ListDefinitionSchema(new ListTexts()).EmptyDefinition();
        Assert.Empty(ListsInTest.Reader.Read(offered).Value!.Fields);

        // Without its outer comments, it has the field
        string uncommented = string.Join('\n', offered.Split('\n').Select(line => line.StartsWith("        // ") ? line["        // ".Length..] : line));
        ParseResult<ListDefinition> read = ListsInTest.Reader.Read(uncommented);
        Assert.Empty(read.Errors);
        Assert.Equal("Birthday", Assert.Single(read.Value!.Fields).Title);
    }

    [Theory]
    [InlineData("\"born\": \"markdown\"", "fields.born")]
    [InlineData("\"born\": \"Line\"", "fields.born")]
    [InlineData("\"born\": 5", "fields.born")]
    [InlineData("\"born\": {}", "fields.born.type")]
    [InlineData("\"born\": { \"type\": \"line\", \"min\": \"1\" }", "fields.born.min")]
    [InlineData("\"born\": { \"type\": \"line\", \"type\": \"text\" }", "fields.born.type")]
    [InlineData("\"born\": \"line\", \"Born\": \"line\"", "fields.Born")]
    [InlineData("\"date of birth\": \"line\"", "fields.date of birth")]
    [InlineData("\"1st\": \"line\"", "fields.1st")]
    [InlineData("\"\": \"line\"", "fields.")]
    [InlineData("\"born\": { \"type\": \"line\", \"title\": \" \" }", "fields.born.title")]
    [InlineData("\"born\": { \"type\": \"line\", \"title\": null }", "fields.born.title")]
    [InlineData("\"born\": { \"type\": \"line\", \"required\": \"yes\" }", "fields.born.required")]
    [InlineData("\"born\": { \"type\": \"line\", \"default\": 5 }", "fields.born.default")]
    [InlineData("\"born\": { \"type\": \"line\", \"default\": [\"a\"] }", "fields.born.default")]
    [InlineData("\"born\": { \"type\": \"line\", \"many\": true, \"default\": [\"a\", 5] }", "fields.born.default[1]")]
    [InlineData("\"born\": { \"type\": \"line\", \"default\": \"a\\nb\" }", "fields.born.default")]
    // It would end the field in the new item
    [InlineData("\"born\": { \"type\": \"text\", \"default\": \"a\\n::\\nb\" }", "fields.born.default")]
    [InlineData("\"born\": { \"type\": \"text\", \"default\": \"a\\nother:: b\" }", "fields.born.default")]
    [InlineData("\"born\": { \"type\": \"text\", \"default\": \"```\\na\" }", "fields.born.default")]
    public void What_is_wrong_is_said_with_where_it_is(string fields, string where)
    {
        ParseResult<ListDefinition> read = ListsInTest.Reader.Read(ListDefinitions.Of(fields));

        Assert.Null(read.Value);
        Assert.StartsWith(where + ":", Assert.Single(read.Errors));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{ \"version\": \"1.0.0\" }")]
    [InlineData("{ \"fields\": {} }")] // (which version it is written for can't be told)
    [InlineData("{ \"version\": \"99.0.0\", \"fields\": {} }")]
    [InlineData("{ \"version\": \"1.0.0\", \"fields\": [] }")]
    [InlineData("{ \"version\": \"1.0.0\", \"fields\": {}, \"more\": 1 }")]
    public void What_is_no_definition_is_refused(string text)
        => Assert.NotEmpty(ListsInTest.Reader.Read(text).Errors);

    [Fact]
    public void There_are_only_so_many_fields()
    {
        static string Many(int count) => ListDefinitions.Of(string.Join(",", Enumerable.Range(1, count).Select(number => $"\"f{number}\": \"line\"")));

        Assert.Empty(ListsInTest.Reader.Read(Many(ListDefinitionReader.MaxFields)).Errors);
        _ = Assert.Single(ListsInTest.Reader.Read(Many(ListDefinitionReader.MaxFields + 1)).Errors);
    }
}
