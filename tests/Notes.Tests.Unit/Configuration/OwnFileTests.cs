using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Keywords;
using Notes.Features.Helpers;
using Notes.Features.OwnFiles;
using Semver;

namespace Notes.Tests.Unit.Configuration;

/// <summary>What every kind of the app's own files (<see cref="OwnFile"/>) gets without code of its own.</summary>
public sealed class OwnFileTests : IDisposable
{
    private readonly TempNotes _notes = new();

    public void Dispose() => _notes.Dispose();

    /// <summary>A version of the format that has <c>columns</c> where the one before had <c>fields</c>.</summary>
    private sealed class RenameFields : IConfigMigration
    {
        public SemVersion Version => new(1, 1, 0);
        public string Description => "fields is columns now";

        public void Apply(JsonObject root)
        {
            JsonNode fields = root["fields"] ?? throw new InvalidOperationException("no fields");
            _ = root.Remove("fields");
            root["columns"] = fields;
        }
    }

    private FolderConfigStore StoreWithNewerFormat()
        => new(_notes.Locations, _notes.OwnFiles,
            new FolderSettingsReader(_notes.Migrator, new PermsMigrator(NullLogger<ConfigMigrator>.Instance), new KeywordsMigrator(NullLogger<ConfigMigrator>.Instance)), NullLogger<FolderConfigStore>.Instance,
            otherFormats: [new OwnFileFormat(OwnFile.ListDefinition,
                new ConfigMigrator(new SemVersion(1, 1, 0), [new RenameFields()], NullLogger<ConfigMigrator>.Instance))]);

    private string? TextIn(string directory) => _notes.OwnFiles.ReadText(_notes.P(directory), OwnFile.ListDefinition);

    [Fact]
    public void No_entry_can_have_the_name_of_one_however_it_is_spelled()
        => Assert.All(OwnFile.All, file =>
        {
            Assert.False(PathService.IsValid(file.Name));
            Assert.False(PathService.IsValid(file.Name.ToUpperInvariant()));
        });

    [Fact]
    public void An_old_one_is_brought_up_to_date_on_disk_when_the_app_starts()
    {
        _ = _notes.Files.File("old/" + ListDefinitions.FileName, """{ "version": "1.0.0", "fields": {} }""");
        _ = _notes.Files.File("current/" + ListDefinitions.FileName, """{ "version": "1.1.0", "columns": {} }""");

        Assert.Equal(1, StoreWithNewerFormat().MigrateAll());

        JsonNode migrated = JsonNode.Parse(TextIn("old")!)!;
        Assert.Equal("1.1.0", (string?)migrated["version"]);
        Assert.NotNull(migrated["columns"]);
        Assert.Equal("""{ "version": "1.1.0", "columns": {} }""", TextIn("current"));
    }

    [Theory]
    [InlineData("""{ "fields": {} }""")]
    [InlineData("""{ "version": "9.0.0", "fields": {} }""")]
    [InlineData("""{ "version": "1.0.0" }""")]
    [InlineData("{")]
    public void One_that_cant_be_brought_up_to_date_is_left_as_it_is(string text)
    {
        _ = _notes.Files.File("people/" + ListDefinitions.FileName, text);

        Assert.Equal(0, StoreWithNewerFormat().MigrateAll());

        Assert.Equal(text, TextIn("people"));
    }
}
