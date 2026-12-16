using Notes.Features.Helpers;

namespace Notes.Tests.Unit.Entries;

/// <summary>The locks of the entries (EntryLocks): which clash, in which order they are granted, and what an operation already holds.</summary>
public sealed class EntryLocksTests : IDisposable
{
    private static readonly TimeSpan Soon = TimeSpan.FromMilliseconds(200);
    private readonly TempNotes _notes = new();
    private readonly EntryLocks _locks;

    public EntryLocksTests()
    {
        _locks = new EntryLocks(_notes.Locations);
        _ = _notes.Files.Dir("a/b");
        _ = _notes.Files.Dir("x");
    }

    public void Dispose() => _notes.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private string P(string virtualPath) => _notes.P(virtualPath);

    // Asked for in a flow of its own, as another operation does
    private Task<IDisposable> OtherAsync(params string[] virtualPaths)
        => Task.Run(() => _locks.EnterAsync([.. virtualPaths.Select(P)]), Cancel);

    [Fact]
    public async Task Different_folders_are_held_at_the_same_time()
    {
        using IDisposable a = await OtherAsync("a/b");
        using IDisposable x = await OtherAsync("x").WaitAsync(Soon, Cancel);
        using IDisposable sibling = await OtherAsync("a/c.md").WaitAsync(Soon, Cancel);
    }

    [Theory]
    [InlineData("a", "a/b/c.md")]
    [InlineData("a/b/c.md", "a")]
    [InlineData("a/b", "a/b")]
    public async Task A_folder_clashes_with_what_is_in_it_and_with_the_folders_around_it(string held, string asked)
    {
        Task<IDisposable> waiting;
        using (await OtherAsync(held))
        {
            waiting = OtherAsync(asked);
            await Task.Delay(Soon, Cancel);
            Assert.False(waiting.IsCompleted);
        }
        (await waiting.WaitAsync(Soon, Cancel)).Dispose();
    }

    [Fact]
    public async Task All_paths_of_an_operation_are_taken_together()
    {
        Task<IDisposable> both;
        using (await OtherAsync("x"))
        {
            both = OtherAsync("a", "x");
            await Task.Delay(Soon, Cancel);
            // (Not half: "a" is free, but it waits for both)
            Assert.Null(_locks.TryEnter(P("x")));
            Assert.False(both.IsCompleted);
        }
        using IDisposable held = await both.WaitAsync(Soon, Cancel);
        Assert.Null(await Task.Run(() => _locks.TryEnter(P("a/b")), Cancel));
    }

    [Fact]
    public async Task A_later_operation_never_overtakes_an_earlier_one_it_clashes_with()
    {
        IDisposable first = await OtherAsync("a/b");
        Task<IDisposable> whole = OtherAsync("a");
        await Task.Delay(Soon, Cancel);
        // Free of the first, but it would overtake the one that waits for all of "a"
        Task<IDisposable> later = OtherAsync("a/c.md");
        await Task.Delay(Soon, Cancel);
        Assert.False(later.IsCompleted);

        first.Dispose();
        IDisposable granted = await whole.WaitAsync(Soon, Cancel);
        Assert.False(later.IsCompleted);
        granted.Dispose();
        (await later.WaitAsync(Soon, Cancel)).Dispose();
    }

    [Fact]
    public async Task What_an_operation_holds_counts_for_what_it_calls_and_the_tasks_it_starts()
    {
        using IDisposable held = await _locks.EnterAsync(P("a"));
        // Asked again for what is inside: granted at once, without waiting for itself
        using IDisposable inside = await _locks.EnterAsync(P("a/b/c.md")).WaitAsync(Soon, Cancel);
        Assert.True(await Task.Run(() => _locks.IsHeldHere(P("a/b")), Cancel));
        using IDisposable? tried = await Task.Run(() => _locks.TryEnter(P("a/b")), Cancel);
        Assert.NotNull(tried);
        Assert.False(_locks.IsHeldHere(P("x")));
    }

    [Fact]
    public async Task What_was_let_go_of_no_longer_counts_for_the_flow()
    {
        using (await _locks.EnterAsync(P("a")))
        {
        }
        Assert.False(_locks.IsHeldHere(P("a")));
        using IDisposable other = await OtherAsync("a");
        Assert.Null(_locks.TryEnter(P("a/b")));
    }

    [Fact]
    public async Task One_that_is_cancelled_while_it_waits_gives_up_and_lets_those_behind_it_go_on()
    {
        using WorkProgress waiting = new(WorkSteps.Copying);
        IDisposable held = await OtherAsync("a/b");
        Task<IDisposable> whole = Task.Run(() => _locks.EnterAsync([P("a")], waiting), Cancel);
        await Task.Delay(Soon, Cancel);
        Task<IDisposable> behind = OtherAsync("a/c.md");
        await Task.Delay(Soon, Cancel);
        Assert.False(behind.IsCompleted);
        Assert.True(waiting.Status.IsWaiting);

        Assert.True(waiting.TryCancel());

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => whole);
        using IDisposable got = await behind.WaitAsync(TimeSpan.FromSeconds(10), Cancel);
        held.Dispose();
        // Nothing of it is left behind
        using IDisposable all = await OtherAsync("a/b").WaitAsync(TimeSpan.FromSeconds(10), Cancel);
    }

    [Fact]
    public async Task Trying_never_waits()
    {
        using IDisposable held = await OtherAsync("a");
        Assert.Null(_locks.TryEnter(P("a/b")));
        using IDisposable? free = _locks.TryEnter(P("x"));
        Assert.NotNull(free);
    }

    [Fact]
    public async Task The_unzipped_copy_of_an_archived_folder_counts_as_the_folder()
    {
        string copy = Path.Combine(_notes.Root, "_", "temp", "unzipped", "a");
        _ = Directory.CreateDirectory(copy);
        _ = _notes.Locations.MountArchive(P("a"), copy, keepsHistory: false);

        Task<IDisposable> inCopy;
        using (await OtherAsync("a"))
        {
            inCopy = Task.Run(() => _locks.EnterAsync(Path.Combine(copy, "b", "c.md")), Cancel);
            await Task.Delay(Soon, Cancel);
            Assert.False(inCopy.IsCompleted);
        }
        (await inCopy.WaitAsync(Soon, Cancel)).Dispose();
    }
}
