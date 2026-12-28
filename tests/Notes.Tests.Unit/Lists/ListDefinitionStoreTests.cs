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

    private void Write(string directory, string definition)
    {
        _ = _notes.Files.Dir(directory);
        _notes.OwnFiles.Write(_notes.P(directory), OwnFile.ListDefinition, definition);
    }

    private string[] UsersOf(string directory) => [.. _lists.UsersOf(_notes.P(directory)).Select(_notes.Locations.ToVirtualPath)];

    [Fact]
    public void A_list_has_the_fields_of_another_one_as_they_are_now()
    {
        _ = _notes.Files.Dir("people");
        _ = _notes.Store.MigrateAll();
        Write("people", ListDefinitions.Of("\"a\": \"line\""));
        Write("friends", ListDefinitions.From("../people"));
        Write("friends/close", ListDefinitions.From("/friends"));
        Assert.Equal(("a", "a"), (FieldOf("friends"), FieldOf("friends/close")));
        Assert.Equal(["friends", "friends/close"], UsersOf("people"));
        Assert.Equal(["friends/close"], UsersOf("friends"));
        Assert.Empty(UsersOf("friends/close"));

        Write("people", ListDefinitions.Of("\"b\": \"line\""));
        Assert.Equal(("b", "b"), (FieldOf("friends"), FieldOf("friends/close")));

        // Where they are gone, it is an ordinary directory until they are back
        _notes.OwnFiles.Delete(_notes.P("people"), OwnFile.ListDefinition);
        Assert.True(_lists.Get(_notes.P("friends")).IsInvalid);
        Assert.Null(FieldOf("friends/close"));
        Write("people", ListDefinitions.Of("\"c\": \"line\""));
        Assert.Equal("c", FieldOf("friends/close"));
    }

    [Theory]
    [InlineData("/friends")] // itself
    [InlineData("/people")] // which takes them from here
    [InlineData("/nowhere")]
    [InlineData("../../friends")] // above the root
    [InlineData("/plain")] // no list
    public void Fields_that_lead_nowhere_or_back_make_no_list(string from)
    {
        _ = _notes.Files.Dir("plain");
        _ = _notes.Store.MigrateAll();
        Write("people", ListDefinitions.From("/friends"));
        Write("friends", ListDefinitions.From(from));

        Assert.True(_lists.Get(_notes.P("friends")).IsInvalid);
        Assert.Null(_lists.ForItem(_notes.P("friends/a.md")));
        Assert.Empty(UsersOf("people"));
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
