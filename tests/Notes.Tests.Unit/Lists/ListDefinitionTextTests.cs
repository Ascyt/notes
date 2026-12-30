using Notes.Features.Lists;

namespace Notes.Tests.Unit.Lists;

/// <summary>What saving a definition changes in its text (<see cref="ListDefinitionText"/>).</summary>
public sealed class ListDefinitionTextTests
{
    [Theory]
    [InlineData("""{ "a": { "type": "line", "renamedFrom": "b" } }""", """{ "a": { "type": "line" } }""")]
    [InlineData("""{ "a": { "renamedFrom": "b", "type": "line" } }""", """{ "a": { "type": "line" } }""")]
    [InlineData("{\n    \"a\": {\n        \"type\": \"line\", // one\n        \"renamedFrom\": \"b\"\n    }\n}", "{\n    \"a\": {\n        \"type\": \"line\" // one\n        \n    }\n}")]
    [InlineData("""{ "a": { "renamedFrom": "b", "type": "line" }, "c": "line", "d": { "type": "line", "renamedFrom": "e" } }""",
        """{ "a": { "type": "line" }, "c": "line", "d": { "type": "line" } }""")]
    // A field of that name, and where it is no field's
    [InlineData("""{ "renamedFrom": { "type": "line" } }""", """{ "renamedFrom": { "type": "line" } }""")]
    public void The_former_names_of_fields_are_taken_out_and_nothing_else_changes(string fields, string saved)
    {
        string Text(string written) => "// Ours\n{ \"version\": \"1.5.0\",\n  \"fields\": " + written + " // all\n}\n";
        Assert.Equal(Text(saved), ListDefinitionText.WithoutFormerNames(Text(fields)));
    }

    [Fact]
    public void A_definition_without_fields_of_its_own_stays_as_it_is()
    {
        const string text = """{ "version": "1.5.0", "fieldsFrom": "../people" }""";
        Assert.Equal(text, ListDefinitionText.WithoutFormerNames(text));
    }
}
