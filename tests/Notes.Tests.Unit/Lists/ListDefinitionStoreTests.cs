using Notes.Features.Lists;
using Notes.Features.OwnFiles;

namespace Notes.Tests.Unit.Lists;

/// <summary>Which directories are lists (<see cref="ListDefinitionStore"/>): what the app changes counts at once, what is changed by hand once a rescan found it.</summary>
public sealed class ListDefinitionStoreTests : IDisposable
{
    private readonly TempNotes _notes = new();
    private readonly ListDefinitionStore _lists;

    public ListDefinitionStoreTests() => _lists = ListsInTest.StoreOf(_notes);

    public void Dispose() => _notes.Dispose();

    private string? FieldOf(string directory) => _lists.Get(_notes.P(directory)).Definition?.Fields.Single().Name;

    private void WriteByHand(string directory, string field)
        => _notes.Files.File(directory + "/" + ListDefinitions.FileName, ListDefinitions.Of($"\"{field}\": \"line\""));

    [Fact]
    public void What_the_app_writes_moves_and_deletes_counts_at_once()
    {
        _ = _notes.Files.Dir("people/inner");
        _ = _notes.Store.MigrateAll();
        Assert.True(_lists.Get(_notes.P("people")).IsMissing);

        _notes.OwnFiles.Write(_notes.P("people"), OwnFile.ListDefinition, ListDefinitions.Of("\"a\": \"line\""));
        Assert.Equal("a", FieldOf("people"));
        _notes.OwnFiles.Write(_notes.P("people"), OwnFile.ListDefinition, ListDefinitions.Of("\"b\": \"line\""));
        Assert.Equal("b", FieldOf("people"));
        Assert.True(_lists.Get(_notes.P("people/inner")).IsMissing);
        // It is no file with settings
        Assert.Empty(_notes.Store.DirectoriesWithSettings());

        Directory.Move(_notes.P("people"), _notes.P("moved"));
        _notes.Store.TreeMoved(_notes.P("people"), _notes.P("moved"));
        Assert.Equal("b", FieldOf("moved"));
        Assert.Null(FieldOf("people"));

        _notes.OwnFiles.Delete(_notes.P("moved"), OwnFile.ListDefinition);
        Assert.True(_lists.Get(_notes.P("moved")).IsMissing);
    }

    [Fact]
    public void What_is_changed_by_hand_counts_once_rescanned()
    {
        WriteByHand("people", "a");
        Assert.Equal("a", FieldOf("people")); // (not looked through yet: the disk is asked each time)
        _ = _notes.Store.MigrateAll();
        Assert.Equal("a", FieldOf("people"));

        WriteByHand("people", "b");
        WriteByHand("books", "c");
        Assert.Equal(("a", null), (FieldOf("people"), FieldOf("books")));

        _notes.Store.Rescan();
        Assert.Equal(("b", "c"), (FieldOf("people"), FieldOf("books")));

        File.Delete(Path.Combine(_notes.P("books"), ListDefinitions.FileName));
        _notes.Store.Rescan();
        Assert.True(_lists.Get(_notes.P("books")).IsMissing);
    }

    [Fact]
    public void An_invalid_one_makes_no_list_and_says_why()
    {
        _ = _notes.Files.File("people/" + ListDefinitions.FileName, "{");

        ListDefinitionState state = _lists.Get(_notes.P("people"));
        Assert.Null(state.Definition);
        Assert.True(state.IsInvalid);
        Assert.Null(_lists.ForItem(_notes.P("people/a.md")));
    }
}
