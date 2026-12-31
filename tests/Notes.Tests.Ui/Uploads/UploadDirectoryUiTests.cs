using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Notes.Features.ZippedFolders;

namespace Notes.Tests.Ui.Uploads;

/// <summary>Uploading whole directories (docs/usage/organizing.md, Uploading directories).</summary>
public sealed class UploadDirectoryUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator Row(string directory) => Page.Locator($"#upload-list li[data-directory='{directory}']");

    /// <summary>Makes a directory on the disk of the browser (with these files, their contents being their paths) and picks it.</summary>
    private async Task PickAsync(string name, params string[] files)
    {
        string root = Path.Combine(Path.GetTempPath(), "notes-upload-" + Guid.NewGuid().ToString("N"));
        string directory = Path.Combine(root, name);
        foreach (string file in files)
        {
            string path = Path.Combine(directory, file);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, file, TestContext.Current.CancellationToken);
        }
        await Page.Locator("#upload-directory-input").SetInputFilesAsync(directory);
        await Expect(Row(name)).ToBeVisibleAsync();
        _picked.Add(root);
    }

    private readonly List<string> _picked = [];

    private void DeletePicked() => _picked.ForEach(directory => Directory.Delete(directory, recursive: true));

    private async Task UploadAsync(int timeoutSeconds = 30)
    {
        await Page.Locator("#upload-confirm").ClickAsync();
        await Expect(ToastOf("success")).ToBeVisibleAsync(new() { Timeout = timeoutSeconds * 1000 });
        DeletePicked();
    }

    [Fact]
    public async Task A_directory_is_one_line_and_arrives_with_all_that_is_in_it()
    {
        await OpenAsync("/docs");
        // The dialog asks what to upload first
        await Page.Locator("#upload-button").ClickAsync();
        await Expect(Page.Locator("#upload-choose-files")).ToBeFocusedAsync();
        await Expect(Page.Locator("#upload-confirm")).ToBeHiddenAsync();
        IFileChooser chooser = await Page.RunAndWaitForFileChooserAsync(() => Page.Keyboard.PressAsync("d"));
        Assert.Equal("upload-directory-input", await chooser.Element.GetAttributeAsync("id"));

        await PickAsync("trip-ui", "list.md", "beach/one.md", "beach/two.md", "beach/deep/three.md", ".config.json", "beach/_.zip");

        await Expect(Page.Locator("#upload-choice")).ToBeHiddenAsync();
        await Expect(Page.Locator("#upload-list li")).ToHaveCountAsync(1);
        await Expect(Page.Locator("#upload-left-out")).ToContainTextAsync("2");
        await UploadAsync();
        foreach (string file in new[] { "list.md", "beach/one.md", "beach/two.md", "beach/deep/three.md" })
            Assert.Equal(file, Tree.Read("docs/trip-ui/" + file));
        Assert.False(Tree.Exists("docs/trip-ui/beach/_.zip"));
    }

    [Fact]
    public async Task Uploaded_again_only_what_is_new_is_sent()
    {
        _ = Tree.File("docs/again-ui/a.md", "a.md");
        _ = Tree.File("docs/again-ui/b.md", "another");
        await OpenAsync("/docs");

        // Picked twice, it is there once
        await PickAsync("again-ui", "a.md", "b.md", "in/c.md");
        await UploadAsync();

        Assert.Equal("another", Tree.Read("docs/again-ui/b.md"));
        Assert.Equal("b.md", Tree.Read("docs/again-ui/b (1).md"));
        Assert.Equal("in/c.md", Tree.Read("docs/again-ui/in/c.md"));
        Assert.False(Tree.Exists("docs/again-ui/a (1).md"));
    }

    [Fact]
    public async Task One_file_that_is_refused_doesnt_stop_the_others()
    {
        _ = Tree.File("docs/refused-ui/no.md", "taken");
        Tree.Config("docs/refused-ui", Cfg.Folder(Cfg.Perms(), ("no (1).md", Cfg.Perms(cdDeny: ["g:team"]))));
        await OpenAsync("/docs");
        await PickAsync("refused-ui", "a.md", "no.md", "z.md");

        await Page.Locator("#upload-confirm").ClickAsync();

        await Expect(Page.Locator("#upload-error")).ToContainTextAsync("refused-ui/no.md");
        Assert.Equal(1, await Page.Locator("#upload-error div").CountAsync());
        await Expect(Row("refused-ui").Locator(".text-bg-danger")).ToBeVisibleAsync();
        await Expect(Page.Locator("#upload-confirm")).ToBeEnabledAsync();
        DeletePicked();
        Assert.Equal("a.md", Tree.Read("docs/refused-ui/a.md"));
        Assert.Equal("z.md", Tree.Read("docs/refused-ui/z.md"));
    }

    /// <summary>However many files are directly in the directories around: those are sent last.</summary>
    [Fact]
    public async Task Where_only_the_lowest_directories_are_archived_the_ones_around_arent()
    {
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = new JsonObject { ["enabled"] = true, ["onLowestLevel"] = true };
        Tree.Config("docs/lowest-ui", config.ToJsonString());
        await OpenAsync("/docs/lowest-ui");

        await PickAsync("2026", "a.md", "b.md", "c.md", "beach/one.md", "beach/two.md", "city/three.md");
        await UploadAsync();

        ArchivedFolders archives = App.Services.GetRequiredService<ArchivedFolders>();
        Assert.NotNull(archives.ArchiveStateOf(Tree.Physical("docs/lowest-ui/2026/beach")));
        Assert.NotNull(archives.ArchiveStateOf(Tree.Physical("docs/lowest-ui/2026/city")));
        Assert.Null(archives.ArchiveStateOf(Tree.Physical("docs/lowest-ui/2026")));
        foreach (string file in new[] { "a.md", "b.md", "c.md" })
            Assert.Equal(file, Tree.Read("docs/lowest-ui/2026/" + file));
    }

    [Fact]
    public async Task One_that_didnt_finish_is_continued_with_the_directory_picked_again()
    {
        _ = Tree.File("docs/later-dir-ui/done.md", "done.md");
        await OpenAsync("/docs");
        _ = await Page.EvaluateAsync("""
            () => localStorage.setItem('notes.upload', JSON.stringify({
                directory: '/docs', beat: 0,
                files: [
                    { name: 'done.md', folder: 'later-dir-ui', size: 7, lastModified: 1, unzip: false, state: 'done', id: null, offset: 0 },
                    { name: 'rest.md', folder: 'later-dir-ui/in', size: 10, lastModified: 1, unzip: false, state: 'todo', id: null, offset: 0 }
                ]
            }))
            """);
        _ = await Page.GotoAsync("/shelf");
        await Page.Locator("#upload-resume-continue").ClickAsync();
        await Expect(Page.Locator("#upload-pick-directory-again")).ToBeVisibleAsync();

        await PickAsync("later-dir-ui", "in/rest.md");
        await UploadAsync();

        Assert.Equal("in/rest.md", Tree.Read("docs/later-dir-ui/in/rest.md"));
    }

    [Fact]
    public async Task Many_small_files_arrive()
    {
        await OpenAsync("/docs");
        string[] files = [.. Enumerable.Range(0, 150).Select(n => $"{n % 7}/file-{n}.md")];

        await PickAsync("many-ui", files);
        // (More than may be in progress at once. About 5 seconds alone, but several times that while the other tests run)
        await UploadAsync(timeoutSeconds: 120);

        Assert.All(files, file => Assert.Equal(file, Tree.Read("docs/many-ui/" + file)));
    }

    /// <summary>(What the browser gives for a dropped directory, which a test can't drop.)</summary>
    [Fact]
    public async Task The_files_of_a_dropped_directory_are_found()
    {
        await OpenAsync("/docs");

        string[] found = await Page.EvaluateAsync<string[]>("""
            async () => {
                const file = path => ({ isFile: true, fullPath: path, file: resolve => resolve(new File(['x'], path.split('/').pop())) });
                const directory = (path, entries) => ({ isDirectory: true, fullPath: path, createReader() {
                    const parts = entries.map(entry => [entry]).concat([[]]); // (a few at a time)
                    return { readEntries: resolve => resolve(parts.shift()) };
                } });
                const items = [
                    { kind: 'file', webkitGetAsEntry: () => directory('/a', [file('/a/1.md'), directory('/a/b', [file('/a/b/2.md'), file('/a/b/3.md')])]),
                        getAsFile: () => null },
                    { kind: 'file', webkitGetAsEntry: () => file('/4.md'), getAsFile: () => new File(['x'], '4.md') },
                    { kind: 'string' }
                ];
                return (await uploadFiles.ofDrop({ items })).map(({ file, folder }) => folder + ':' + file.name);
            }
            """);

        Assert.Equal(["a:1.md", "a/b:2.md", "a/b:3.md", ":4.md"], found);
    }
}
