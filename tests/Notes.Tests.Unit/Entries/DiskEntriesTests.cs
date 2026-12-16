using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Helpers;
using Notes.Features.ZippedFolders;

namespace Notes.Tests.Unit.Entries;

/// <summary>Copying, deleting and overwriting on disk (DiskEntries, FolderArchiver): what a copy keeps, and that no link is followed.</summary>
public sealed class DiskEntriesTests : IDisposable
{
    private readonly TempNotes _notes = new();

    public void Dispose() => _notes.Dispose();

    [Fact]
    public void A_copied_file_keeps_its_contents_time_and_attributes()
    {
        string source = _notes.Files.File("a.md", "text");
        string copy = _notes.P("b.md");
        DateTime changed = new(2020, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(source, changed);
        File.SetAttributes(source, FileAttributes.ReadOnly);

        DiskEntries.CopyFile(source, copy, WorkProgress.Unseen(TestContext.Current.CancellationToken));

        Assert.Equal("text", File.ReadAllText(copy));
        Assert.Equal(changed, File.GetLastWriteTimeUtc(copy));
        Assert.True(File.GetAttributes(copy).HasFlag(FileAttributes.ReadOnly));
        if (!OperatingSystem.IsWindows())
            Assert.Equal(File.GetUnixFileMode(source), File.GetUnixFileMode(copy));
        DiskEntries.Delete(source);
        DiskEntries.Delete(copy);
    }

    [Fact]
    public void A_copy_never_takes_the_place_of_a_file()
    {
        string source = _notes.Files.File("a.md", "new");
        string taken = _notes.Files.File("b.md", "old");

        _ = Assert.Throws<IOException>(() => DiskEntries.CopyFile(source, taken, WorkProgress.Unseen(TestContext.Current.CancellationToken)));

        Assert.Equal("old", File.ReadAllText(taken));
    }

    [Fact]
    public void A_directory_is_only_deleted_for_being_empty_if_no_file_is_below_it()
    {
        string empty = _notes.Files.Dir("empty");
        _ = _notes.Files.Dir("empty/a/b");
        string kept = _notes.Files.Dir("kept");
        _ = _notes.Files.Dir("kept/empty");
        string file = _notes.Files.File("kept/a/b.md", "text");

        DiskEntries.DeleteIfOnlyDirectories(empty);
        DiskEntries.DeleteIfOnlyDirectories(kept);
        DiskEntries.DeleteIfOnlyDirectories(_notes.P("not there"));

        Assert.False(Directory.Exists(empty));
        Assert.Equal("text", File.ReadAllText(file));
    }

    [Fact]
    public void Deleting_a_directory_leaves_what_its_links_lead_to()
    {
        string kept = _notes.Files.File("outside/keep.txt", "keep");
        string deleted = _notes.Files.Dir("deleted");
        _ = _notes.Files.File("deleted/a.txt", "a");
        LinkOrSkip(Path.Combine(deleted, "link"), _notes.P("outside"));

        Assert.Equal(1, DiskEntries.CountFiles(deleted));
        DiskEntries.Delete(deleted);

        Assert.False(Directory.Exists(deleted));
        Assert.Equal("keep", File.ReadAllText(kept));
    }

    [Fact]
    public void Overwriting_a_leftover_copy_leaves_what_its_links_lead_to()
    {
        string kept = _notes.Files.File("outside/keep.txt", "keep");
        string work = _notes.Files.Dir("zipping");
        string leftover = _notes.Files.Dir("zipping/shred-left");
        _ = _notes.Files.File("zipping/shred-left/a.txt", "secret");
        LinkOrSkip(Path.Combine(leftover, "link"), _notes.P("outside"));
        FolderArchiver archiver = new(NullLogger<FolderArchiver>.Instance);

        archiver.DeleteLeftovers([leftover], WorkProgress.Unseen(TestContext.Current.CancellationToken));

        Assert.False(Directory.Exists(leftover));
        Assert.True(Directory.Exists(work));
        Assert.Equal("keep", File.ReadAllText(kept));
    }

    private static void LinkOrSkip(string link, string target)
    {
        try
        {
            _ = Directory.CreateSymbolicLink(link, target);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("Symbolic links can't be made here (on Windows they need developer mode or admin rights).");
        }
    }
}
