using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Components.Transfer;
using Notes.Features.Helpers;

namespace Notes.Tests.Unit.Selection;

/// <summary>
/// Cancelling a transfer (from the list of operations) while it copies: nothing changes, and nothing of it is left behind. (A move to another
/// location copies too: <see cref="TransferMoveTests"/>.)
/// </summary>
public sealed class TransferCancelTests : IDisposable
{
    private readonly TempNotes _notes = new();

    public void Dispose() => _notes.Dispose();

    [Theory]
    [InlineData(TransferKind.Copy)]
    [InlineData(TransferKind.Delete)]
    public void Cancelled_while_copying_it_changes_nothing(TransferKind kind)
    {
        _ = _notes.Files.File("from/a.md", "a");
        _ = _notes.Files.File("from/b.md", "b");
        _ = _notes.Files.Dir("to");
        TransferExecutor executor = new(_notes.Locations, new TransferTexts(), NullLogger<TransferExecutor>.Instance);
        using WorkProgress work = new(kind == TransferKind.Copy ? WorkSteps.Copying : WorkSteps.Deleting);
        List<TransferItem> items =
        [
            new(_notes.P("from/a.md"), "a.md", IsDirectory: false),
            new(_notes.P("from/b.md"), "b.md", IsDirectory: false)
        ];

        // A copy once the first file is copied, a delete before it begins
        if (kind == TransferKind.Delete)
            Assert.True(work.TryCancel());
        work.Changed += () =>
        {
            if (work.Status.Files > 0)
                _ = work.TryCancel();
        };
        Assert.ThrowsAny<OperationCanceledException>(() => executor.Execute(kind, _notes.P("to"), items, work));

        Assert.True(File.Exists(_notes.P("from/a.md")));
        Assert.True(File.Exists(_notes.P("from/b.md")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_notes.P("to")));
        string staging = Path.Combine(_notes.Root, "_", "temp", "transfer");
        Assert.False(Directory.Exists(staging) && Directory.EnumerateFileSystemEntries(staging).Any());
    }

    [Fact]
    public void A_big_file_is_not_copied_to_its_end_once_it_is_cancelled()
    {
        const int megabyte = 1024 * 1024;
        File.WriteAllBytes(_notes.P("big.bin"), new byte[8 * megabyte]);
        _ = _notes.Files.Dir("to");
        TransferExecutor executor = new(_notes.Locations, new TransferTexts(), NullLogger<TransferExecutor>.Instance);
        using WorkProgress work = new(WorkSteps.Copying);
        long copied = 0;
        work.Changed += () =>
        {
            copied = Math.Max(copied, work.Status.Bytes);
            if (copied >= 2 * megabyte)
                _ = work.TryCancel();
        };

        Assert.ThrowsAny<OperationCanceledException>(
            () => executor.Execute(TransferKind.Copy, _notes.P("to"), [new(_notes.P("big.bin"), "big.bin", IsDirectory: false)], work));

        Assert.InRange(copied, 2 * megabyte, 4 * megabyte);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_notes.P("to")));
    }

    [Fact]
    public void Once_the_copies_are_put_in_place_it_can_no_longer_be_cancelled()
    {
        _ = _notes.Files.File("from/a.md", "a");
        _ = _notes.Files.Dir("to");
        TransferExecutor executor = new(_notes.Locations, new TransferTexts(), NullLogger<TransferExecutor>.Instance);
        using WorkProgress work = new(WorkSteps.Copying);
        bool? cancelled = null;
        work.Changed += () =>
        {
            if (work.Status.Phase == WorkPhases.PlacingEntries)
                cancelled ??= work.TryCancel();
        };

        executor.Execute(TransferKind.Copy, _notes.P("to"), [new(_notes.P("from/a.md"), "a.md", IsDirectory: false)], work).Delete();

        Assert.False(cancelled);
        Assert.Equal("a", File.ReadAllText(_notes.P("to/a.md")));
    }
}
