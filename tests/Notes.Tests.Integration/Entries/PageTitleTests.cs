using System.Net;
using System.Text.RegularExpressions;
using Notes.Pages.Shared.AppLayout;

namespace Notes.Tests.Integration.Entries;

/// <summary>
/// The title of a page names what it shows (a markdown file by its title), the directory that is in, and the site, leaving out what is empty
/// (<see cref="LayoutTexts.PageTitle"/>).
/// </summary>
public sealed class PageTitleTests(NotesAppFactory app) : IntegrationTest(app)
{
    private static readonly LayoutTexts Texts = new();

    private async Task<string> TitleOf(string address, TestUser? user = null)
        => TitleIn(await BodyOf(await Client.GetAsync(user ?? Users.Alice, address)));

    internal static string TitleIn(string body) => WebUtility.HtmlDecode(Regex.Match(body, "<title>(.*?)</title>").Groups[1].Value);

    [Fact]
    public async Task The_root_is_only_the_site()
        => Assert.Equal("Notes", await TitleOf("/"));

    [Fact]
    public async Task A_directory_names_itself_and_the_directory_it_is_in()
    {
        _ = Tree.File("docs/sub/deeper/a.txt", "a");

        Assert.Equal(Texts.PageTitle("docs", null, "Notes"), await TitleOf("/docs"));
        Assert.Equal(Texts.PageTitle("sub", "docs", "Notes"), await TitleOf("/docs/sub"));
        Assert.Equal(Texts.PageTitle("deeper", "docs/sub", "Notes"), await TitleOf("/docs/sub/deeper"));
    }

    [Fact]
    public async Task A_markdown_file_is_named_by_its_title_and_other_files_by_their_name()
    {
        _ = Tree.File("docs/sub/titled.md", "# The title\n\ntext");
        _ = Tree.File("docs/sub/untitled.md", "text");
        _ = Tree.File("docs/sub/plain.txt", "# not a title");

        Assert.Equal(Texts.PageTitle("The title", "docs/sub", "Notes"), await TitleOf("/docs/sub/titled.md"));
        Assert.Equal(Texts.PageTitle("untitled.md", "docs/sub", "Notes"), await TitleOf("/docs/sub/untitled.md"));
        Assert.Equal(Texts.PageTitle("plain.txt", "docs/sub", "Notes", Texts.EditingState), await TitleOf("/docs/sub/plain.txt"));
    }

    [Fact]
    public async Task A_view_that_is_not_the_usual_one_starts_the_title()
    {
        _ = Tree.File("docs/sub/titled.md", "# The title");

        Assert.Equal(Texts.PageTitle("The title", "docs/sub", "Notes", Texts.EditingState), await TitleOf("/docs/sub/titled.md?edit"));
        Assert.Equal(Texts.PageTitle("sub", "docs", "Notes", Texts.ConfigurationState), await TitleOf("/docs/sub?config", Users.Admin));
    }

    [Fact]
    public async Task Without_write_access_the_editor_of_markdown_is_its_source_and_other_text_files_are_shown_as_usual()
    {
        _ = Tree.File("docs/ro/note.md", "# Note");
        _ = Tree.File("docs/ro/plain.txt", "text");
        Tree.Config("docs/ro", Cfg.Folder(Cfg.Perms(inherit: false, rwAllow: ["u:bob"], rwReadOnly: ["u:alice"])));

        Assert.Equal(Texts.PageTitle("Note", "docs/ro", "Notes"), await TitleOf("/docs/ro/note.md"));
        Assert.Equal(Texts.PageTitle("Note", "docs/ro", "Notes", Texts.SourceState), await TitleOf("/docs/ro/note.md?edit"));
        Assert.Equal(Texts.PageTitle("plain.txt", "docs/ro", "Notes"), await TitleOf("/docs/ro/plain.txt"));
    }

    [Fact]
    public void Empty_parts_are_left_out()
    {
        Assert.Equal("Notes", Texts.PageTitle(null, null, "Notes"));
        Assert.Equal(Texts.PageTitle("a.md", null, "Notes"), Texts.PageTitle("a.md", "", "Notes"));
        Assert.Equal("a.md", Texts.PageTitle("a.md", null, ""));
    }

    [Fact]
    public async Task Only_markdown_files_of_the_listing_open_in_their_editor_on_alt_and_a_click()
    {
        _ = Tree.File("docs/sub/note.md", "# Note");
        _ = Tree.File("docs/sub/plain.txt", "text");
        _ = Tree.Dir("docs/sub/folder.md");

        string body = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/sub"));

        Assert.Matches(@"<a [^>]*href=""/docs/sub/note\.md""[^>]* data-has-editor=""true""", body);
        Assert.Matches(@"<a [^>]*href=""/docs/sub/plain\.txt""[^>]* data-has-editor=""false""", body);
        Assert.Matches(@"<a [^>]*href=""/docs/sub/folder\.md""[^>]* data-has-editor=""false""", body);
    }
}
