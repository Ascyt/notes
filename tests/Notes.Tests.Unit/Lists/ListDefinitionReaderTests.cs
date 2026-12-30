using Notes.Features.Configuration;
using Notes.Features.Lists;
using Notes.Features.Lists.Fields;
using Notes.Features.Markdown.References;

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
        Assert.Equal((ListFieldType.Line, null, false, false, true), (phone.Types[0], phone.Title, phone.IsRequired, phone.IsMany, phone.IsColumn));
        Assert.Equal(("Birthday", "Of the person", true, false), (born.Title, born.Description, born.IsRequired, born.IsColumn));
        Assert.True(definition.Find("about")!.IsColumn);
        Assert.Equal(["Rex", "Tom"], definition.Find("pets")!.Defaults);
        Assert.Equal((true, "One\n\nTwo"), (definition.Find("größe")!.IsColumn, definition.Find("größe")!.Defaults[0]));
        Assert.Null(definition.Find("name"));
    }

    [Fact]
    public void The_widths_of_the_columns_are_read_and_are_at_most_all_together()
    {
        ListDefinition definition = ListsInTest.Define("""
            "a": { "type": "line", "fixedWidthPercent": 12.5 }, "b": { "type": "line", "fixedWidthPercent": 87.5 }, "c": "line",
            "d": { "type": "line", "fixedWidthPercent": 50, "column": false }
            """);
        Assert.Equal([12.5, 87.5, null, 50], definition.Fields.Select(field => field.FixedWidthPercent));

        Assert.StartsWith("fields:", Assert.Single(ListsInTest.Reader.Read(ListDefinitions.Of("""
            "a": { "type": "line", "fixedWidthPercent": 60 }, "b": { "type": "line", "fixedWidthPercent": 41 }
            """)).Errors));
    }

    [Fact]
    public void A_former_name_is_that_of_one_field_only()
    {
        Assert.Equal("phone", ListsInTest.Define("\"mobile\": { \"type\": \"line\", \"renamedFrom\": \"phone\" }").Fields[0].RenamedFrom);
        foreach (string fields in new[]
                 {
                     "\"mobile\": { \"type\": \"line\", \"renamedFrom\": \"phone\" }, \"Phone\": \"line\"",
                     "\"mobile\": { \"type\": \"line\", \"renamedFrom\": \"Mobile\" }",
                     "\"phone\": { \"type\": \"line\", \"renamedFrom\": \"fax\" }, \"mobile\": { \"type\": \"line\", \"renamedFrom\": \"Fax\" }"
                 })
            Assert.StartsWith("fields.mobile.renamedFrom:", Assert.Single(ListsInTest.Reader.Read(ListDefinitions.Of(fields)).Errors));
    }

    [Fact]
    public void A_definition_may_have_no_fields_yet()
        => Assert.Empty(ListsInTest.Define("").Fields);

    [Theory]
    [InlineData("\"fieldsFrom\": \"/people\"", "/people")]
    [InlineData("\"fieldsFrom\": \"../people\"", "../people")]
    [InlineData("\"fieldsFrom\": \"people?x\"", null)]
    [InlineData("\"fieldsFrom\": \"\"", null)]
    [InlineData("\"fieldsFrom\": null", null)]
    [InlineData("\"fieldsFrom\": [\"/people\"]", null)]
    [InlineData("\"fieldsFrom\": \"/people\", \"fields\": {}", null)]
    [InlineData("\"x\": 1", null)]
    public void It_has_either_fields_or_the_path_of_a_list_that_has_them(string properties, string? path)
    {
        ParseResult<WrittenDefinition> read = ListsInTest.Reader.Read($"{{ \"version\": \"{ListDefinitionVersions.Current}\", {properties} }}");
        Assert.Equal((path is not null, path), (read.IsValid, read.Value?.FieldsFrom));
    }

    [Fact]
    public void The_definition_that_is_offered_is_valid_and_has_no_fields()
        => Assert.Empty(ListsInTest.Reader.Read(ListDefinitionSchema.EmptyDefinition()).Value!.Own!.Fields);

    [Fact]
    public void A_field_may_have_several_types()
    {
        ListDefinition definition = ListsInTest.Define("""
            "met": ["DateOnly", "DateTime"],
            "same": ["line"],
            "owner": { "type": ["reference", "text"], "to": ["/people"], "default": "somebody" },
            "size": { "type": ["choice", "int"], "values": ["small", "7"], "min": 5, "default": 6 }
            """);
        Assert.Equal(["DateOnly", "DateTime"], definition.Find("met")!.Types.Select(type => type.Name));
        Assert.Equal([ListFieldType.Line], definition.Find("same")!.Types);
        Assert.Equal([true, true], new[] { "met", "owner" }.Select(name => definition.Find(name)!.IsColumn));
        Assert.Equal("6", definition.Find("size")!.Defaults[0]);
        // A default that needs no lines of its own has none
        Assert.Contains("\nowner:: somebody\n", NewItem.TextFor(definition));
    }

    [Theory]
    [InlineData("\"type\": []", ".type")]
    [InlineData("\"type\": [\"int\", \"int\"]", ".type[1]")]
    [InlineData("\"type\": [\"int\", \"number\"]", ".type[1]")]
    [InlineData("\"type\": [\"int\", [\"line\"]]", ".type[1]")]
    [InlineData("\"type\": [\"line\", \"choice\"]", "")]
    [InlineData("\"type\": [\"line\", \"string\"], \"min\": 1", ".min")]
    [InlineData("\"type\": [\"int\", \"line\"], \"min\": \"a\"", ".min")]
    [InlineData("\"type\": [\"DateOnly\", \"DateTime\"], \"min\": \"2026-01-02\", \"max\": \"2026-01-01T10:00\"", ".min")]
    [InlineData("\"type\": [\"DateOnly\", \"DateTime\"], \"default\": \"soon\"", ".default")]
    public void Wrong_types_are_refused_where_they_are(string properties, string where)
        => Assert.StartsWith("fields.x" + where + ":", Assert.Single(ListsInTest.Reader.Read(ListDefinitions.Of($"\"x\": {{ {properties} }}")).Errors));

    [Fact]
    public void Every_field_is_a_column_that_cuts_its_values_unless_it_says_otherwise()
    {
        ListDefinition definition = ListsInTest.Define("\"a\": \"text\", \"b\": { \"type\": \"line\", \"column\": false, \"overflow\": \"wrap\" }, "
            + "\"c\": { \"type\": \"int\", \"overflow\": \"scroll\" }, \"d\": { \"type\": \"int\", \"overflow\": \"cut\" }");
        Assert.Equal([(true, Overflow.Cut), (false, Overflow.Wrap), (true, Overflow.Scroll), (true, Overflow.Cut)],
            definition.Fields.Select(field => (field.IsColumn, field.Overflow)));
    }

    [Fact]
    public void What_belongs_to_a_type_is_read_by_it()
    {
        ListDefinition definition = ListsInTest.Define("""
            "size": { "type": "decimal", "min": 0, "max": "9.50", "default": 1.50 },
            "born": { "type": "DateOnly", "min": "1900-01-01", "default": "1990-04-12" },
            "status": { "type": "choice", "values": ["family", "a friend"], "default": "a friend" },
            "done": { "type": "bool", "default": false },
            "pets": { "type": "reference", "to": ["/dogs", "../cats", "."], "referenceType": "inplace", "many": true, "default": ["./rex.md:link", "@tom"] },
            "job": { "type": "reference", "referenceType": { "type": "default", "title": "Job", "editorColor": "#aabbcc", "previewColor": null } }
            """);

        ListField size = definition.Find("size")!, pets = definition.Find("pets")!, job = definition.Find("job")!;
        Assert.Equal((0m, 9.50m, "1.50"), (size.Min!.Value, size.Max!.Value, size.Defaults[0]));
        Assert.Equal(new DateOnly(1900, 1, 1), definition.Find("born")!.Min!.Value);
        Assert.Equal(["family", "a friend"], definition.Find("status")!.Values);
        Assert.Equal("false", definition.Find("done")!.Defaults[0]);
        Assert.Equal(["/dogs", "../cats", "."], pets.To);
        Assert.Equal((ReferenceType.Inplace, null), (pets.ReferenceStyle.Type, pets.ReferenceStyle.Title));
        Assert.Equal((ReferenceType.Default, "Job"), (job.ReferenceStyle.Type, job.ReferenceStyle.Title!.Value));
        Assert.Null(definition.Find("born")!.ReferenceStyle.Type);
    }

    [Theory]
    // What the type doesn't have
    [InlineData("\"type\": \"string\", \"max\": \"b\"", ".max")]
    [InlineData("\"type\": \"line\", \"values\": [\"a\"]", ".values")]
    [InlineData("\"type\": \"line\", \"to\": [\"/a\"]", ".to")]
    [InlineData("\"type\": \"choice\", \"values\": [\"a\"], \"referenceType\": \"link\"", ".referenceType")]
    [InlineData("\"type\": \"choice\"", "")]
    // What is no width
    [InlineData("\"type\": \"line\", \"renamedFrom\": \"1st\"", ".renamedFrom")]
    [InlineData("\"type\": \"line\", \"renamedFrom\": null", ".renamedFrom")]
    [InlineData("\"type\": \"line\", \"overflow\": \"hidden\"", ".overflow")]
    [InlineData("\"type\": \"line\", \"overflow\": null", ".overflow")]
    [InlineData("\"type\": \"line\", \"fixedWidthPercent\": 0", ".fixedWidthPercent")]
    [InlineData("\"type\": \"line\", \"fixedWidthPercent\": 100.5", ".fixedWidthPercent")]
    [InlineData("\"type\": \"line\", \"fixedWidthPercent\": \"15%\"", ".fixedWidthPercent")]
    // What doesn't fit it
    [InlineData("\"type\": \"int\", \"min\": 1.5", ".min")]
    [InlineData("\"type\": \"int\", \"min\": true", ".min")]
    [InlineData("\"type\": \"int\", \"min\": 5, \"max\": 4", ".min")]
    [InlineData("\"type\": \"DateOnly\", \"max\": 2026", ".max")]
    [InlineData("\"type\": \"int\", \"max\": 5, \"default\": 6", ".default")]
    [InlineData("\"type\": \"int\", \"default\": \"six\"", ".default")]
    [InlineData("\"type\": \"string\", \"default\": 6", ".default")]
    [InlineData("\"type\": \"choice\", \"values\": [\"a\"], \"default\": \"A\"", ".default")]
    [InlineData("\"type\": \"reference\", \"default\": \"two words\"", ".default")]
    [InlineData("\"type\": \"choice\", \"values\": []", ".values")]
    [InlineData("\"type\": \"choice\", \"values\": \"a\"", ".values")]
    [InlineData("\"type\": \"choice\", \"values\": [\"a\", \"b\", \"a\"]", ".values[2]")]
    [InlineData("\"type\": \"choice\", \"values\": [\"a\\nb\"]", ".values[0]")]
    [InlineData("\"type\": \"choice\", \"values\": [\" a\"]", ".values[0]")]
    [InlineData("\"type\": \"choice\", \"values\": [1]", ".values[0]")]
    [InlineData("\"type\": \"reference\", \"to\": [\"/a//b\"]", ".to[0]")]
    [InlineData("\"type\": \"reference\", \"to\": []", ".to")]
    [InlineData("\"type\": \"reference\", \"referenceType\": \"card\"", ".referenceType")]
    [InlineData("\"type\": \"reference\", \"referenceType\": null", ".referenceType")]
    [InlineData("\"type\": \"reference\", \"referenceType\": { \"type\": \"card\" }", ".referenceType.type")]
    [InlineData("\"type\": \"reference\", \"referenceType\": { \"previewColor\": \"red\" }", ".referenceType.previewColor")]
    // What only a keyword can have
    [InlineData("\"type\": \"reference\", \"referenceType\": { \"includeWhitespace\": false }", ".referenceType.includeWhitespace")]
    public void What_does_not_belong_to_the_type_or_fit_it_is_said(string properties, string where)
        => Assert.StartsWith($"fields.x{where}:", Assert.Single(ListsInTest.Reader.Read(ListDefinitions.Of($"\"x\": {{ {properties} }}")).Errors));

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
        ParseResult<WrittenDefinition> read = ListsInTest.Reader.Read(ListDefinitions.Of(fields));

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
