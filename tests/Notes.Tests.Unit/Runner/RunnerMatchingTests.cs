using Notes.Features.Runner;

namespace Notes.Tests.Unit.Runner;

/// <summary>Which entries a part of a runner query matches, and in which order (<see cref="RunnerMatching"/>).</summary>
public sealed class RunnerMatchingTests
{
    private static RunnerCandidate Directory(string name) => new(name, null, RunnerEntryGroup.Directory, name, CanGoInto: true);
    private static RunnerCandidate List(string name) => new(name, null, RunnerEntryGroup.List, name, CanGoInto: true);
    private static RunnerCandidate File(string name, string? title = null) => new(name, title, RunnerEntryGroup.File, name, CanGoInto: false);
    private static RunnerCandidate Media(string name) => new(name, null, RunnerEntryGroup.Media, name, CanGoInto: false);

    private static string[] Names(string part, params RunnerCandidate[] candidates)
        => [.. RunnerMatching.Match(part, candidates).Select(match => match.Name)];

    [Fact]
    public void The_name_itself_comes_first_whatever_the_case_and_group()
        => Assert.Equal(["Notes", "notes-old"], Names("notes", Directory("notes-old"), File("Notes")));

    [Fact]
    public void The_start_of_the_shown_name_comes_before_the_start_of_the_file_name()
        // "Usage" is the title of other.md; usage-old.md, shown as "Old notes", only starts with it in its file name
        => Assert.Equal(["other.md", "usage-old.md"], Names("usage", File("usage-old.md", "Old notes"), File("other.md", "Usage")));

    [Fact]
    public void A_directory_is_shown_by_its_name_so_it_comes_before_a_file_whose_title_starts_the_same()
        => Assert.Equal(["development", "development.md"], Names("dev", File("development.md", "Development"), Directory("development")));

    [Fact]
    public void Starts_come_before_contains_and_the_title_before_the_file_name()
        => Assert.Equal(["view.md", "a.md", "preview.md"],
            Names("view", File("preview.md", "Something else"), File("a.md", "Overview"), File("view.md")));

    [Fact]
    public void Within_a_rule_directories_come_before_lists_and_files_and_files_before_media_each_in_the_given_order()
        => Assert.Equal(["b2", "b1", "b0", "b.md", "b.jpg"], Names("b", Media("b.jpg"), File("b.md"), List("b0"), Directory("b2"), Directory("b1")));

    [Fact]
    public void Each_entry_is_listed_once_where_it_matches_first()
    {
        RunnerCandidate[] candidates = [File("docs.md", "Docs"), Directory("docs")];
        Assert.Equal(["docs", "docs.md"], Names("docs", candidates));
        Assert.Equal(2, RunnerMatching.Match("d", candidates).Count);
    }

    [Fact]
    public void Nothing_matches_a_part_that_is_in_no_name()
        => Assert.Empty(RunnerMatching.Match("zzz", [Directory("docs"), File("a.md", "Title")]));
}
