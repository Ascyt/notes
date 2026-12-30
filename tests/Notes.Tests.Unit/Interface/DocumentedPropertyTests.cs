using System.Text.Json;
using Notes.Features.Components.DocumentedProperties;
using Notes.Features.Configuration;
using Notes.Features.Keywords;
using Notes.Features.Lists;
using Notes.Features.Permissions;
using Notes.Features.Preferences;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Users;

namespace Notes.Tests.Unit.Interface;

/// <summary>What is said below the editors for JSON, made from their schemas (principle 21).</summary>
public sealed class DocumentedPropertyTests
{
    private static readonly ConfigTexts Texts = new();

    public static TheoryData<string> Schemas => [.. AllSchemas.Keys];

    /// <summary>Every schema that the app gives to an editor.</summary>
    private static readonly Dictionary<string, string> AllSchemas = new()
    {
        ["configuration"] = new ConfigSchema(Texts).Folder,
        ["configuration of a file"] = new ConfigSchema(Texts).FileBody,
        ["permissions"] = new PermsSchema(Texts).Folder,
        ["permissions of a file"] = new PermsSchema(Texts).FileBody,
        ["list"] = new ListDefinitionSchema(new ListTexts(), Texts).Json,
        ["preferences.json"] = UserPreferencesSchema.Of(new PreferencesTexts()),
        ["options"] = JsonSerializer.Serialize(OptionsSchema.Of(OptionsPlace.Directory, Texts, "")),
        ["local options"] = JsonSerializer.Serialize(OptionsSchema.Of(OptionsPlace.Local, Texts, "")),
        ["keywords"] = JsonSerializer.Serialize(KeywordsSchema.Keywords(Texts)),
        ["default"] = JsonSerializer.Serialize(KeywordsSchema.Default(Texts)),
        ["includeFrom"] = JsonSerializer.Serialize(KeywordsSchema.IncludeFrom(Texts))
    };

    private static DocumentedProperty Find(string schema, params string[] path)
        => path.Aggregate(DocumentedProperty.Of(AllSchemas[schema]), (within, name) => within.Properties.Single(property => property.Name == name));

    [Theory]
    [MemberData(nameof(Schemas))]
    public void Everything_there_is_has_a_type_and_says_what_it_does(string schema)
    {
        DocumentedProperty whole = DocumentedProperty.Of(AllSchemas[schema]);
        Assert.NotEmpty(whole.Properties);
        Check(whole, schema);

        static void Check(DocumentedProperty property, string path)
        {
            Assert.True(property.Type != "", path + " has no type");
            foreach (DocumentedProperty inner in property.Properties)
            {
                string innerPath = $"{path}.{(inner.Place == DocumentedPlace.Named ? inner.Name : inner.Place)}";
                Assert.True(inner.Description != "", innerPath + " has no description");
                Check(inner, innerPath);
            }
        }
    }

    [Theory]
    [InlineData("configuration", "object")]
    [InlineData("configuration", "string", "version")]
    [InlineData("configuration", "boolean", "gitignore")]
    [InlineData("configuration", "string | null", "password")]
    [InlineData("configuration", "object | null", "archive")]
    [InlineData("configuration", "number", "archive", "compressionLevel")]
    [InlineData("configuration", "string", "archive", "filetype")]
    [InlineData("configuration", "array of object", "files")]
    [InlineData("configuration", "string | null", "files", "options", "ordering", "by")]
    [InlineData("permissions", "array of string", "perms", "rwAllow")]
    [InlineData("list", "string | array of string | object", "fields", "")]
    [InlineData("list", "string | number | boolean | array of (string | number | boolean)", "fields", "", "default")]
    [InlineData("list", "string | array of string", "fields", "", "type")]
    [InlineData("list", "string | object", "fields", "", "referenceType")]
    [InlineData("options", "string | object | null", "redirects", "")]
    [InlineData("keywords", "array of object")]
    [InlineData("includeFrom", "array of object | null")]
    public void The_type_is_that_of_the_json(string schema, string type, params string[] path) => Assert.Equal(type, Find(schema, path).Type);

    [Fact]
    public void What_is_in_an_object_is_in_it()
    {
        Assert.Equal(["name", "inherit", "type", "title", "includeWhitespace", "requireExplicitTag", "color", "editorColor", "previewColor", "inplaceColor"],
            Find("keywords").Properties.Select(property => property.Name));
        Assert.Equal(["name"], Find("keywords").Properties.Where(property => property.IsRequired).Select(property => property.Name));
        Assert.Equal(["to", "title", "listed", "pinned"], Find("options", "redirects", "").Properties.Select(property => property.Name));
        Assert.Equal(DocumentedPlace.AnyName, Find("list", "fields", "").Place);
        // Whom a list of the permissions can name
        Assert.Equal((DocumentedPlace.EachItem, "string"), (Find("permissions", "perms", "rwAllow", "").Place, Find("permissions", "perms", "rwAllow", "").Type));
    }

    [Fact]
    public void The_values_are_there_unless_the_description_has_them()
    {
        Assert.Equal(["\"7z\"", "\"zip\""], Find("configuration", "archive", "filetype").Values.Select(value => value.Json));
        Assert.Empty(Find("options", "ordering", "direction").Values);
        DocumentedValue line = Find("list", "fields", "", "type").Values[0];
        Assert.Equal(("\"line\"", new ListTexts().SchemaTypeLine), (line.Json, line.Description));
    }

    /// <summary>As the app writes them, so that the two can be read next to each other.</summary>
    [Fact]
    public void They_are_in_the_order_of_the_file()
    {
        Assert.Equal(["version", "gitignore", "password", "passwordHash", "archive", "options", "forcedOptions", "files"],
            Find("configuration").Properties.Select(property => property.Name));
        Assert.Equal(["version", "fieldsFrom", "fields"], Find("list").Properties.Select(property => property.Name));
        Assert.Equal(["version", "perms", "files"], Find("permissions").Properties.Select(property => property.Name));
    }

    [Fact]
    public void What_nothing_applies_yet_says_so()
        => Assert.All(OptionSettings.All.Where(setting => setting.Parent is null), setting
            => Assert.Equal(!setting.IsImplemented, Find("options", setting.Name).Description.StartsWith(Texts.NotImplementedYet, StringComparison.Ordinal)));

    [Theory]
    [InlineData("keywords", "[\n    { \"name\": \"\" }\n]")]
    [InlineData("includeFrom", "[\n    { \"path\": \"\" }\n]")]
    [InlineData("default", "{\n    \n}")]
    public void A_skeleton_has_the_brackets_and_what_is_required(string schema, string expected)
        => Assert.Equal(expected, JsonSkeleton.Of(Find(schema)));
}
