using Notes.Features.Keywords;
using Notes.Features.Markdown.References;

namespace Notes.Tests.Unit.Keywords;

/// <summary>Which keywords the files of a directory can use, and what they are with what is set above them (docs/administration/keywords.md).</summary>
public sealed class KeywordIndexTests : IDisposable
{
    private readonly TempNotes _notes = new();
    private readonly KeywordIndex _index;

    public KeywordIndexTests()
    {
        _index = new KeywordIndex(_notes.Store, _notes.Locations);
        _ = _notes.Store.MigrateAll();
    }

    public void Dispose() => _notes.Dispose();

    private void Config(string directory, string settings, params (string Name, string Keywords)[] files)
    {
        _ = _notes.Files.Dir(directory);
        _notes.Store.WriteText(_notes.Files.Physical(directory), $$"""
            { "version": "{{Cfg.Version}}", "gitignore": false, {{(settings == "" ? "" : settings + ",")}}
              "files": [{{string.Join(',', files.Select(file => $"{{ \"name\": \"{file.Name}\", \"keywords\": [{file.Keywords}] }}"))}}] }
            """);
    }

    private static string Named(string name, string more = "") => $"{{ \"name\": \"{name}\"{more} }}";

    /// <summary>"keyword=entry" for each that files in the directory can use, sorted.</summary>
    private string UsableIn(string directory, params string[] names)
        => string.Join(' ', names.SelectMany(name => _index.UsableIn(directory).MeaningsOf(name, true).Where(meaning => meaning.Fragment == "")
            .SelectMany(meaning => meaning.Keywords)).Select(keyword => $"{keyword.Name}=/{keyword.VirtualPath}").Order(StringComparer.Ordinal));

    [Fact]
    public void Without_a_list_it_is_those_of_the_own_directory()
    {
        Config("docs", $"\"keywords\": [{Named("docs")}]", ("a.md", Named("a")));
        Config("docs/sub", $"\"keywords\": [{Named("sub")}]", ("b.md", Named("b")));
        Config("docs/sub/deep", $"\"keywords\": [{Named("deep")}]");
        Config("other", $"\"keywords\": [{Named("other")}]");
        string[] all = ["docs", "a", "sub", "b", "deep", "other"];

        // Its own, of its files, and of the directories in it
        Assert.Equal("a=/docs/a.md docs=/docs sub=/docs/sub", UsableIn("docs", all));
        Assert.Equal("b=/docs/sub/b.md deep=/docs/sub/deep sub=/docs/sub", UsableIn("docs/sub", all));
        Assert.Equal("docs=/docs other=/other", UsableIn("", all));
        Assert.True(_index.UsableIn("somewhere/else").IsEmpty);
    }

    [Fact]
    public void A_list_counts_below_until_another_one()
    {
        Config("people", "", ("john.md", Named("john")));
        Config("people/old", "", ("jane.md", Named("jane")));
        Config("terms", $"\"keywords\": [{Named("terms")}]");
        Config("projects", "\"useKeywordsFrom\": [{ \"path\": \"/people\", \"recursive\": true }, { \"path\": \"../terms\" }, { \"path\": \"/gone\" }, { \"path\": \"../../above\" }]",
            ("p.md", Named("p")));
        Config("projects/none", "\"useKeywordsFrom\": []");
        Config("projects/own", "\"useKeywordsFrom\": [{ \"path\": \".\" }]", ("o.md", Named("o")));
        string[] all = ["john", "jane", "terms", "p", "o"];

        const string Listed = "jane=/people/old/jane.md john=/people/john.md terms=/terms";
        Assert.Equal(Listed, UsableIn("projects", all));
        Assert.Equal(Listed, UsableIn("Projects/any/below", all));
        Assert.Equal("", UsableIn("projects/none/below", all));
        Assert.Equal("o=/projects/own/o.md", UsableIn("projects/own", all));
        Assert.Equal("o=/projects/own/o.md", UsableIn("projects/own/below", all));
    }

    [Fact]
    public void Prefixes_are_put_together_and_the_nearest_decides_the_rest()
    {
        Config("family", $"\"keywordDefault\": {{ \"recursive\": true, \"namePrefix\": \"john.\", \"type\": \"link\", \"title\": \"T\" }}, \"keywords\": [{Named("own")}]");
        Config("family/relatives", "\"keywordDefault\": { \"namePrefix\": \"doe.\", \"type\": \"inplace\" }");
        Config("family/relatives/pets", $"\"keywords\": [{Named("something")}, {Named("alone", ", \"inherit\": false")}]",
            ("cat.md", Named("cat", ", \"title\": null")));
        Config("", "\"useKeywordsFrom\": [{ \"path\": \"/\", \"recursive\": true }]");

        Assert.Equal("alone=/family/relatives/pets john.cat=/family/relatives/pets/cat.md john.doe.something=/family/relatives/pets own=/family",
            UsableIn("", "john.doe.something", "john.cat", "own", "alone", "something", "john.doe.cat", "john.own"));

        EntryKeyword Only(string name) => Assert.Single(Assert.Single(_index.UsableIn("").MeaningsOf(name, false)).Keywords);
        Assert.Equal((ReferenceType.Inplace, "T"), (Only("john.doe.something").Type, Only("john.doe.something").Title));
        Assert.Equal((ReferenceType.Link, null), (Only("john.cat").Type, Only("john.cat").Title));
        Assert.Equal((ReferenceType.Default, null), (Only("alone").Type, Only("alone").Title));
    }

    [Fact]
    public void Two_entries_with_the_same_are_both_there_and_an_entry_counts_once()
    {
        Config("docs", "\"useKeywordsFrom\": [{ \"path\": \".\" }, { \"path\": \"/docs\", \"recursive\": true }]", ("a.md", Named("x")), ("b.md", Named("x")));

        Assert.Equal("x=/docs/a.md x=/docs/b.md", UsableIn("docs", "x"));
    }

    [Fact]
    public void A_name_that_breaks_a_rule_with_its_prefix_does_not_count()
    {
        Config("docs", $"\"keywordDefault\": {{ \"namePrefix\": \"{new string('p', 200)}\" }}", ("a.md", Named(new string('n', 55)) + "," + Named(new string('n', 56))));

        Assert.Single(_index.UsableIn("docs").MeaningsOf(new string('p', 200) + new string('n', 55), false));
        Assert.Empty(_index.UsableIn("docs").MeaningsOf(new string('p', 200) + new string('n', 56), false));
    }

    [Fact]
    public void Changes_count_at_once()
    {
        Config("docs", "", ("a.md", Named("x")));
        Assert.Equal("x=/docs/a.md", UsableIn("docs", "x", "y"));

        Config("docs", "", ("a.md", Named("y")));
        Assert.Equal("y=/docs/a.md", UsableIn("docs", "x", "y"));

        _ = _notes.Files.File("docs/a.md", "a");
        Directory.Move(_notes.Files.Physical("docs"), _notes.Files.Physical("moved"));
        _notes.Store.TreeMoved(_notes.Files.Physical("docs"), _notes.Files.Physical("moved"));
        Assert.Equal("", UsableIn("docs", "y"));
        Assert.Equal("y=/moved/a.md", UsableIn("moved", "y"));

        Directory.Delete(_notes.Files.Physical("moved"), recursive: true);
        _notes.Store.TreeChanged(_notes.Files.Physical("moved"));
        Assert.Equal("", UsableIn("moved", "y"));
    }

    [Fact]
    public void A_text_means_the_longest_name_first()
    {
        Config("docs", "", ("a.md", Named("C#")), ("b.md", Named("C")), ("c.md", Named("tag", ", \"requireExplicitTag\": true")));
        KeywordSet set = _index.UsableIn("docs");

        Assert.Equal([("docs/a.md", "#x"), ("docs/b.md", "##x")], set.MeaningsOf("C##x", false).Select(meaning => (meaning.Keywords[0].VirtualPath, meaning.Fragment)));
        Assert.Empty(set.MeaningsOf("c", false)); // (case matters)
        Assert.Empty(set.MeaningsOf("tag", false));
        Assert.Single(set.MeaningsOf("tag", true));
        Assert.True(set.MayBeIn("some C text"));
        Assert.False(set.MayBeIn("some c text"));
    }
}
