using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Bridges;
using Notes.Features.Components.Transfer;
using Notes.Features.Helpers;

namespace Notes.Tests.Unit.Selection;

/// <summary>
/// How a move is carried out (docs/development/storage-operations.md, "On which disk"): by renaming within a location, by copying from one to
/// another, and that nothing is lost whatever fails or changes meanwhile. The bridge is on another volume where there is one to test with (Linux).
/// </summary>
public sealed class TransferMoveTests : IDisposable
{
    private static readonly DateTime LongAgo = new(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);

    private readonly TempNotes _notes = new();
    private readonly string _bridge = Path.Combine(OtherVolume ?? Path.GetTempPath(), "notes-unit", Guid.NewGuid().ToString("N") + "-bridge");
    private readonly EntryLocations _locations;
    private readonly TransferExecutor _executor;
    private readonly List<WorkStatus> _told = [];

    /// <summary>A directory on another volume than the temporary files, or null.</summary>
    private static string? OtherVolume => Directory.Exists("/dev/shm") ? "/dev/shm" : null;

    public TransferMoveTests()
    {
        _ = Directory.CreateDirectory(_bridge);
        _ = _notes.Files.Dir("to");
        _locations = new EntryLocations(new Config
        {
            Dir = _notes.Root,
            Auth = _notes.Config.Auth,
            Bridges = [new BridgeConfig { Virtual = "/hdd", Physical = _bridge }]
        });
        _executor = new TransferExecutor(_locations, new TransferTexts(), NullLogger<TransferExecutor>.Instance);
    }

    public void Dispose()
    {
        _notes.Dispose();
        TestDirectories.Delete(_bridge);
    }

    private string OnBridge(string name) => Path.Combine(_bridge, name);

    private TransferItem FileItem(string path) => new(_notes.P(path), Path.GetFileName(path), IsDirectory: false);

    /// <summary>The directory with everything that is in it now, as the planner finds it, but without <paramref name="unseen"/>.</summary>
    private TransferItem DirectoryItem(string path, params string[] unseen)
    {
        string directory = _notes.P(path);
        return new TransferItem(directory, Path.GetFileName(path), IsDirectory: true)
        {
            Contents = [.. new DirectoryInfo(directory).EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
                .OrderBy(entry => entry.FullName.Length)
                .Select(entry => new InsideEntry(entry.FullName, Path.GetRelativePath(directory, entry.FullName), entry is DirectoryInfo))
                .Where(entry => !unseen.Any(name => entry.RelativePath == name || entry.RelativePath.StartsWith(name + Path.DirectorySeparatorChar)))]
        };
    }

    private void Move(string physicalTarget, List<TransferItem> items, Action? whileCopying = null)
    {
        using WorkProgress work = new(WorkSteps.MovingToOtherLocation);
        work.Changed += () =>
        {
            WorkStatus status = work.Status;
            if (status.Files > 0 && Copied.Count == 0)
                whileCopying?.Invoke();
            _told.Add(status);
        };
        _executor.Execute(TransferKind.Move, physicalTarget, items, work).Delete();
    }

    /// <summary>What was told while it copied, from the first file on.</summary>
    private List<WorkStatus> Copied => [.. _told.Where(status => status.Phase == WorkPhases.CopyingEntries && status.Files > 0)];

    private void AssertNothingIsLeftOver()
    {
        foreach (string location in new[] { _notes.Root, _bridge })
        {
            string staging = Path.Combine(location, "_", "temp", "transfer");
            if (Directory.Exists(staging))
                Assert.Empty(Directory.EnumerateFileSystemEntries(staging));
        }
    }

    [Fact]
    public void Within_a_location_entries_are_renamed_not_copied()
    {
        _ = _notes.Files.File("from/docs/nested/a.md", "a");
        _ = _notes.Files.File("from/b.md", "b");
        // (A copy of a directory would have the time it was made)
        Directory.SetLastWriteTimeUtc(_notes.P("from/docs/nested"), LongAgo);

        Move(_notes.P("to"), [DirectoryItem("from/docs"), FileItem("from/b.md")]);

        Assert.Equal("a", File.ReadAllText(_notes.P("to/docs/nested/a.md")));
        Assert.Equal("b", File.ReadAllText(_notes.P("to/b.md")));
        Assert.Equal(LongAgo, Directory.GetLastWriteTimeUtc(_notes.P("to/docs/nested")));
        Assert.DoesNotContain(_told, status => status.Phase == WorkPhases.CopyingEntries);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_notes.P("from")));
        AssertNothingIsLeftOver();
    }

    [Fact]
    public void A_configuration_the_user_may_not_take_is_not_renamed_along()
    {
        _ = _notes.Files.File("from/docs/nested/a.md", "a");
        _ = _notes.Files.File("from/docs/nested/.config.json", "{}");

        Move(_notes.P("to"), [DirectoryItem("from/docs", unseen: Path.Combine("nested", ".config.json"))]);

        Assert.Equal("a", File.ReadAllText(_notes.P("to/docs/nested/a.md")));
        Assert.False(File.Exists(_notes.P("to/docs/nested/.config.json")));
        Assert.False(Directory.Exists(_notes.P("from/docs")));
        AssertNothingIsLeftOver();
    }

    [Fact]
    public void What_was_renamed_is_renamed_back_if_the_next_one_cant_be()
    {
        _ = _notes.Files.File("from/docs/a.md", "a");
        _ = _notes.Files.File("from/b.md", "b");
        List<TransferItem> items = [DirectoryItem("from/docs"), FileItem("from/b.md")];
        File.Delete(_notes.P("from/b.md"));

        _ = Assert.ThrowsAny<IOException>(() => Move(_notes.P("to"), items));

        Assert.Equal("a", File.ReadAllText(_notes.P("from/docs/a.md")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_notes.P("to")));
        AssertNothingIsLeftOver();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_name_taken_in_the_meantime_undoes_everything(bool toAnotherLocation)
    {
        string target = toAnotherLocation ? _bridge : _notes.P("to");
        _ = _notes.Files.File("from/docs/a.md", "a");
        _ = _notes.Files.File("from/b.md", "b");
        File.WriteAllText(Path.Combine(target, "b.md"), "taken");

        TransferException error = Assert.Throws<TransferException>(() => Move(target, [DirectoryItem("from/docs"), FileItem("from/b.md")]));

        Assert.Equal(StatusCodes.Status409Conflict, error.StatusCode);
        Assert.Equal("a", File.ReadAllText(_notes.P("from/docs/a.md")));
        Assert.Equal("b", File.ReadAllText(_notes.P("from/b.md")));
        Assert.Equal("taken", File.ReadAllText(Path.Combine(target, "b.md")));
        Assert.False(Directory.Exists(Path.Combine(target, "docs")));
        AssertNothingIsLeftOver();
    }

    [Fact]
    public void To_another_location_everything_is_copied_and_the_originals_go()
    {
        _ = _notes.Files.File("from/docs/nested/a.md", "a");
        _ = _notes.Files.File("from/docs/empty.md", "");
        _ = _notes.Files.Dir("from/docs/no-files");
        _ = _notes.Files.File("from/b.md", "b");
        // (It is written through to the disk, which must not need to write to it)
        File.SetAttributes(_notes.P("from/b.md"), FileAttributes.ReadOnly);

        Move(_bridge, [DirectoryItem("from/docs"), FileItem("from/b.md")]);

        Assert.Equal("a", File.ReadAllText(OnBridge("docs/nested/a.md")));
        Assert.Equal("", File.ReadAllText(OnBridge("docs/empty.md")));
        Assert.True(Directory.Exists(OnBridge("docs/no-files")));
        Assert.Equal("b", File.ReadAllText(OnBridge("b.md")));
        Assert.True(File.GetAttributes(OnBridge("b.md")).HasFlag(FileAttributes.ReadOnly));
        File.SetAttributes(OnBridge("b.md"), FileAttributes.Normal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_notes.P("from")));
        Assert.Equal(1, Copied[^1].Fraction);
        AssertNothingIsLeftOver();
    }

    [Fact]
    public void A_file_changed_while_it_is_copied_stays_where_it_is_with_the_change()
    {
        _ = _notes.Files.File("from/a.md", "a");
        _ = _notes.Files.File("from/b.md", "b");

        // (Once the first file is copied)
        TransferException error = Assert.Throws<TransferException>(() => Move(_bridge, [FileItem("from/a.md"), FileItem("from/b.md")],
            whileCopying: () => File.WriteAllText(_notes.P("from/a.md"), "changed")));

        Assert.Equal(StatusCodes.Status409Conflict, error.StatusCode);
        Assert.Equal("changed", File.ReadAllText(_notes.P("from/a.md")));
        Assert.Equal("b", File.ReadAllText(_notes.P("from/b.md")));
        Assert.Equal(["_"], Directory.EnumerateFileSystemEntries(_bridge).Select(Path.GetFileName));
        AssertNothingIsLeftOver();
    }

    [Fact]
    public void Cancelled_while_copying_to_another_location_nothing_is_moved()
    {
        _ = _notes.Files.File("from/a.md", "a");
        _ = _notes.Files.File("from/b.md", "b");
        using WorkProgress work = new(WorkSteps.MovingToOtherLocation);
        work.Changed += () =>
        {
            if (work.Status.Files > 0)
                _ = work.TryCancel();
        };

        Assert.ThrowsAny<OperationCanceledException>(() => _executor.Execute(TransferKind.Move, _bridge,
            [FileItem("from/a.md"), FileItem("from/b.md")], work));

        Assert.Equal("a", File.ReadAllText(_notes.P("from/a.md")));
        Assert.Equal("b", File.ReadAllText(_notes.P("from/b.md")));
        Assert.Equal(["_"], Directory.EnumerateFileSystemEntries(_bridge).Select(Path.GetFileName));
        AssertNothingIsLeftOver();
    }

    [Fact]
    public void A_file_that_comes_in_while_its_directory_is_copied_stays_where_it_is()
    {
        _ = _notes.Files.File("from/docs/nested/a.md", "a");

        Move(_bridge, [DirectoryItem("from/docs")], whileCopying: () => File.WriteAllText(_notes.P("from/docs/nested/new.md"), "new"));

        Assert.Equal("new", File.ReadAllText(_notes.P("from/docs/nested/new.md")));
        Assert.False(File.Exists(_notes.P("from/docs/nested/a.md")));
        Assert.Equal("a", File.ReadAllText(OnBridge("docs/nested/a.md")));
        AssertNothingIsLeftOver();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_isnt_one_of_the_entries_is_not_deleted_with_a_moved_directory(bool toAnotherLocation)
    {
        _ = _notes.Files.File("from/docs/a.md", "a");
        _ = _notes.Files.File("from/docs/_/kept.txt", "kept");

        Move(toAnotherLocation ? _bridge : _notes.P("to"), [DirectoryItem("from/docs", unseen: "_")]);

        // Renamed along, or left where it is
        Assert.Equal("kept", File.ReadAllText(_notes.P(toAnotherLocation ? "from/docs/_/kept.txt" : "to/docs/_/kept.txt")));
        AssertNothingIsLeftOver();
    }

    /// <summary>A location with another volume in it (here a link to one): a file can't be renamed there, so it is copied.</summary>
    [Fact]
    public void Another_volume_inside_the_location_gets_a_copy_of_the_file()
    {
        Assert.SkipWhen(OtherVolume is null, "There is no other volume to test with.");
        string elsewhere = Directory.CreateDirectory(OnBridge("elsewhere")).FullName;
        _ = Directory.CreateSymbolicLink(_notes.P("mounted"), elsewhere);
        _ = _notes.Files.File("from/b.md", "b");

        Move(_notes.P("mounted"), [FileItem("from/b.md")]);

        Assert.Equal("b", File.ReadAllText(Path.Combine(elsewhere, "b.md")));
        Assert.False(File.Exists(_notes.P("from/b.md")));
        Assert.NotEmpty(Copied);
        AssertNothingIsLeftOver();
    }

    [Fact]
    public void A_directory_that_cant_be_put_on_another_volume_inside_the_location_stays_where_it_is()
    {
        Assert.SkipWhen(OtherVolume is null, "There is no other volume to test with.");
        string elsewhere = Directory.CreateDirectory(OnBridge("elsewhere")).FullName;
        _ = Directory.CreateSymbolicLink(_notes.P("mounted"), elsewhere);
        _ = _notes.Files.File("from/b.md", "b");
        _ = _notes.Files.File("from/docs/a.md", "a");

        _ = Assert.ThrowsAny<IOException>(() => Move(_notes.P("mounted"), [FileItem("from/b.md"), DirectoryItem("from/docs")]));

        Assert.Equal("b", File.ReadAllText(_notes.P("from/b.md")));
        Assert.Equal("a", File.ReadAllText(_notes.P("from/docs/a.md")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(elsewhere));
        AssertNothingIsLeftOver();
    }
}
