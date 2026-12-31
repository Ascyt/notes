using Notes.Features.Keywords.Editing;
using Notes.Features.Markdown.References;

namespace Notes.Tests.Unit.Keywords;

/// <summary>The folds of the list of usable keywords (docs/administration/keywords.md, The keywords button).</summary>
public sealed class KeywordDirectoryTests
{
    /// <summary>What is in it: "name(what is in the directory)" for each fold, then the keywords, which are called as their entries here.</summary>
    private static string Shown(KeywordDirectory directory)
        => string.Join(' ', [.. directory.Directories.Select(below => $"{below.Name}:{below.Count}({Shown(below)})"), .. directory.Keywords.Select(keyword => keyword.Written)]);

    private static KeywordDirectory TreeOf(params string[] entries)
        => KeywordDirectory.TreeOf(entries.Select(path => new ListedKeyword(path[(path.LastIndexOf('/') + 1)..], false, ReferenceType.Default, null, path, path, false)));

    [Theory]
    [InlineData("", "")]
    [InlineData("b.md a.md", "b.md a.md")]
    // The directories first, by their names, whatever the order of the keywords
    [InlineData("z.md people/john.md docs/a.md people/anna.md", "docs:1(a.md) people:2(john.md anna.md) z.md")]
    [InlineData("people/john.md people/family/anna.md", "people:2(family:1(anna.md) john.md)")]
    // A directory of which there is a keyword itself is in the one above, next to its fold
    [InlineData("people people/john.md", "people:1(john.md) people")]
    // Nothing but a directory in it: one fold for both
    [InlineData("a/b/c/x.md", "a/b/c:1(x.md)")]
    [InlineData("a/b/c/x.md a/b/d/y.md", "a/b:2(c:1(x.md) d:1(y.md))")]
    [InlineData("a/b/x.md a/b/c/d/y.md", "a/b:2(c/d:1(y.md) x.md)")]
    // The case of a name makes no other directory
    [InlineData("People/x.md people/y.md", "People:2(x.md y.md)")]
    public void Each_keyword_is_in_the_fold_of_the_directory_its_entry_is_in(string entries, string shown)
        => Assert.Equal(shown, Shown(TreeOf(entries.Split(' ', StringSplitOptions.RemoveEmptyEntries))));

    [Fact]
    public void The_root_is_listed_in_itself() => Assert.Equal("", Assert.Single(TreeOf("").Keywords).EntryPath);
}
