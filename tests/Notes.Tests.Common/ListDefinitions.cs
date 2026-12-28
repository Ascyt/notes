using Notes.Features.Lists;

namespace Notes.Tests.Common;

/// <summary>Writes definitions of lists (docs/administration/lists.md) for the tests.</summary>
public static class ListDefinitions
{
    public const string FileName = ".listdef.json";

    /// <summary>A definition of the current version.</summary>
    /// <param name="fields">What is in <c>fields</c>, as JSON: <c>"born": "line"</c>.</param>
    public static string Of(string fields) => $$"""{ "version": "{{ListDefinitionVersions.Current}}", "fields": { {{fields}} } }""";

    /// <summary>One that takes its fields from the list at the path.</summary>
    public static string From(string path) => $$"""{ "version": "{{ListDefinitionVersions.Current}}", "fieldsFrom": "{{path}}" }""";
}
