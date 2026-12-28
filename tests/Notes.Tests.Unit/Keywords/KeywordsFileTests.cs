using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;
using Notes.Features.Keywords;

namespace Notes.Tests.Unit.Keywords;

/// <summary>The <c>.keywords.json</c> next to the <c>.config.json</c>, as <see cref="FolderConfigStore"/> reads and writes the two.</summary>
public sealed class KeywordsFileTests : IDisposable
{
    private readonly TempNotes _notes = new();

    public void Dispose() => _notes.Dispose();

    private const string Old = """
        { "version": "2.5.0", "gitignore": true, "keywords": [{ "name": "dir" }], "files": [ { "name": "a.md", "keywords": [{ "name": "a" }] } ] }
        """;

    private const string Other = "\"keywords\": [{ \"name\": \"other\" }]";

    /// <summary>"own|file=keyword".</summary>
    private string NamesIn(string directory)
    {
        DirectoryKeywords said = _notes.Store.Get(_notes.P(directory)).Keywords;
        return string.Join(',', said.Own.Select(keyword => keyword.Name)) + "|"
            + string.Join(',', said.OfFiles.SelectMany(file => file.Value.Select(keyword => file.Key + "=" + keyword.Name)).Order());
    }

    [Fact]
    public void An_old_configuration_counts_until_both_files_are_written()
    {
        _notes.Files.Config("dir", Old);
        _notes.Files.Keywords("dir", Cfg.Keywords(Other));
        Assert.Equal("dir|a.md=a", NamesIn("dir"));

        Assert.Equal(1, _notes.Store.MigrateAll());

        Assert.Equal("dir|a.md=a", NamesIn("dir"));
        Assert.DoesNotContain("keywords", _notes.Files.ReadConfig("dir")!);
        Assert.Contains("\"dir\"", _notes.Files.ReadKeywords("dir"));
        Assert.Equal(0, _notes.Store.MigrateAll());
    }

    [Fact]
    public void A_configuration_that_sets_nothing_makes_no_file_and_keeps_the_one_there()
    {
        const string Nothing = """{ "version": "2.5.0", "gitignore": false, "useKeywordsFrom": null, "keywordDefault": null, "keywords": [], "files": [] }""";
        _notes.Files.Config("none", Nothing);
        _notes.Files.Config("some", Nothing);
        _notes.Files.Keywords("some", Cfg.Keywords(Other));

        Assert.Equal(2, _notes.Store.MigrateAll());

        Assert.Null(_notes.Files.ReadKeywords("none"));
        Assert.Equal("other|", NamesIn("some"));
    }

    [Fact]
    public void Saving_either_moves_the_keywords_out_of_an_old_configuration()
    {
        _notes.Files.Config("one", Old);
        _notes.Files.Config("two", Old);

        _notes.Store.WriteText(_notes.P("one"), ConfigText.Default([], ConfigVersions.Current));
        _notes.Store.WriteKeywordsText(_notes.P("two"), Cfg.Keywords(Other));

        Assert.Equal("dir|a.md=a", NamesIn("one"));
        Assert.Equal("other|", NamesIn("two"));
        Assert.True(_notes.Store.Get(_notes.P("two")).Config!.Gitignore);
        Assert.DoesNotContain("keywords", _notes.Files.ReadConfig("two")!);
    }

    /// <summary>One from before the permissions had a file of their own still has all three in it.</summary>
    [Fact]
    public void Writing_the_keywords_loses_no_permissions_of_an_old_configuration()
    {
        _notes.Files.Config("dir", """{ "version": "2.2.0", "perms": { "inherit": false }, "gitignore": true, "files": [] }""");

        _notes.Store.WriteKeywordsText(_notes.P("dir"), Cfg.Keywords(Other));

        Assert.Equal("other|", NamesIn("dir"));
        Assert.False(_notes.Store.Get(_notes.P("dir")).Perms!.Perms.Inherit);
        Assert.True(_notes.Store.Get(_notes.P("dir")).Config!.Gitignore);
    }

    [Fact]
    public void A_change_by_hand_counts_once_rescanned_and_one_that_is_wrong_closes_nothing()
    {
        _notes.Files.Dir("dir");
        _ = _notes.Store.MigrateAll();

        _notes.Files.Keywords("dir", Cfg.Keywords(Other));
        Assert.Equal("|", NamesIn("dir"));
        _notes.Store.Rescan();
        Assert.Equal("other|", NamesIn("dir"));

        _notes.Files.Keywords("dir", "{");
        _notes.Store.Rescan();
        Assert.Equal("|", NamesIn("dir"));
        Assert.NotEmpty(_notes.Store.Get(_notes.P("dir")).KeywordsErrors);
        Assert.False(_notes.Store.Get(_notes.P("dir")).IsClosed);

        File.Delete(Path.Combine(_notes.P("dir"), ".keywords.json"));
        _notes.Store.Rescan();
        Assert.Empty(_notes.Store.Get(_notes.P("dir")).KeywordsErrors);
    }

    [Fact]
    public void Entries_follow_the_files_and_only_those_with_keywords_are_there()
    {
        _notes.Files.Keywords("dir", Cfg.Keywords("", ("a.md", "{ \"name\": \"a\" }")));
        _notes.Files.Keywords("bare", $"{{ \"version\": \"{KeywordsVersions.Current}\", {Other} }}");
        string dir = _notes.P("dir");

        _notes.Store.FileAdded(dir, "b.md");
        _notes.Store.FileRenaming(dir, "a.md", "c.md");
        _notes.Store.FileRenamed(dir, "a.md", "c.md");
        Assert.Equal("|c.md=a", NamesIn("dir"));

        _notes.Store.FileRemoved(dir, "c.md");
        Assert.Equal([], ConfigText.FileNames(_notes.Files.ReadKeywords("dir")!));

        // (Without files it is left as it is)
        string before = _notes.Files.ReadKeywords("bare")!;
        _notes.Store.FileRemoved(_notes.P("bare"), "x.md");
        Assert.Equal(before, _notes.Files.ReadKeywords("bare"));
    }

    [Fact]
    public void Those_of_an_old_configuration_follow_too()
    {
        _notes.Files.Config("dir", Old);

        _notes.Store.FileRenaming(_notes.P("dir"), "a.md", "b.md");
        _notes.Store.FileRenamed(_notes.P("dir"), "a.md", "b.md");

        Assert.Equal("dir|b.md=a", NamesIn("dir"));
    }
}
