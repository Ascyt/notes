using Notes.Features.Configuration;
using Notes.Tests.Unit.Permissions;

namespace Notes.Tests.Unit.Configuration;

/// <summary>What a configuration may say. What it has in common with the permissions is in <see cref="PermsParserTests"/> too.</summary>
public sealed class ConfigParserTests
{
    private static ParseResult<FolderConfig> Folder(string text, IReadOnlySet<string>? files = null)
        => ConfigParser.ParseFolder(text, files);

    private static void AssertInvalid(string text, string expectedError, IReadOnlySet<string>? files = null)
    {
        ParseResult<FolderConfig> result = Folder(text, files);
        Assert.False(result.IsValid, "The configuration should be invalid:\n" + text);
        Assert.Contains(result.Errors, error => error.Contains(expectedError, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Comments_are_allowed()
        => Assert.True(Folder("/* a */ { // b\n \"gitignore\": false, \"files\": [] } /* c */").IsValid);

    [Theory]
    [InlineData("", "empty")]
    [InlineData("{", "Not valid JSON")]
    [InlineData("[]", "must be an object")]
    [InlineData("""{ "gitignore": false }""", "files: is required")]
    [InlineData("""{ "gitignore": false, "files": [], "extra": 1 }""", "unknown property")]
    [InlineData("""{ "gitignore": false, "files": [], "perms": { "inherit": true } }""", "unknown property")]
    [InlineData("""{ "gitignore": false, "gitignore": true, "files": [] }""", "more than once")]
    [InlineData("""{ "gitignore": false, "files": {} }""", "must be an array")]
    [InlineData("""{ "gitignore": false, "files": [ "a.md" ] }""", "must be an object")]
    [InlineData("""{ "gitignore": false, "files": [ {} ] }""", "name: is required")]
    [InlineData("""{ "gitignore": false, "files": [ { "name": "a.md" }, { "name": "A.MD" } ] }""", "more than once")]
    [InlineData("""{ "gitignore": false, "files": [ { "name": "../a.md" } ] }""", "not a name a file can have")]
    [InlineData("""{ "gitignore": false, "files": [ { "name": ".config.json" } ] }""", "not a name a file can have")]
    [InlineData("""{ "gitignore": false, "files": [ { "name": ".perms.json" } ] }""", "not a name a file can have")]
    [InlineData("""{ "gitignore": false, "files": [ { "name": "a.md", "perms": { "inherit": true } } ] }""", "unknown property")]
    public void Invalid_configurations_say_why(string text, string expectedError)
        => AssertInvalid(text, expectedError);

    [Fact]
    public void Saving_needs_every_file_entry_to_be_a_file_of_the_folder()
    {
        const string text = """{ "gitignore": false, "files": [ { "name": "gone.md" } ] }""";

        AssertInvalid(text, "there is no file 'gone.md'", new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "here.md" });
        // What is in force is read without the files: a file removed from outside doesn't break the folder
        Assert.True(Folder(text).IsValid);
    }

    [Fact]
    public void The_body_of_a_file_needs_nothing_and_has_no_name()
    {
        Assert.True(ConfigParser.ParseFileBody("{}").IsValid);
        Assert.False(ConfigParser.ParseFileBody("""{ "name": "x.md" }""").IsValid);
        Assert.False(ConfigParser.ParseFileBody("""{ "perms": { "inherit": false } }""").IsValid);
        Assert.False(ConfigParser.ParseFileBody("""{ "gitignore": false, "files": [] }""").IsValid);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Gitignore_is_read(bool gitignore)
        => Assert.Equal(gitignore, Folder($$"""{ "gitignore": {{(gitignore ? "true" : "false")}}, "files": [] }""").Value!.Gitignore);

    [Theory]
    [InlineData("""{ "files": [] }""", "gitignore: is required")]
    [InlineData("""{ "gitignore": "true", "files": [] }""", "must be true or false")]
    [InlineData("""{ "gitignore": null, "files": [] }""", "must be true or false")]
    [InlineData("""{ "gitignore": false, "files": [ { "name": "a.md", "gitignore": true } ] }""", "unknown property")]
    public void Gitignore_is_a_required_boolean_of_the_folder(string text, string expectedError)
        => AssertInvalid(text, expectedError);
}
