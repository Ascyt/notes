using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Lists;

namespace Notes.Tests.Unit.Lists;

/// <summary>What the tests of lists make.</summary>
internal static class ListsInTest
{
    public static ListDefinitionReader Reader { get; } = new(new ListDefinitionMigrator(NullLogger<ConfigMigrator>.Instance), new ConfigTexts(), new ListTexts());

    public static ListDefinitionStore StoreOf(TempNotes notes) => new(
        new WrittenDefinitions(notes.OwnFiles, Reader, new ListTexts(), NullLogger<WrittenDefinitions>.Instance), notes.OwnFiles, notes.Paths,
        notes.Locations, new ListTexts());

    /// <summary>The valid definition with these fields.</summary>
    public static ListDefinition Define(string fields)
    {
        ParseResult<WrittenDefinition> read = Reader.Read(ListDefinitions.Of(fields));
        Assert.Empty(read.Errors);
        return read.Value!.Own!;
    }
}
