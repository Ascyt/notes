using Notes.Features.Helpers;

namespace Notes.Tests.Unit.Operations;

/// <summary>How far long work got, by its steps, and until when it can be cancelled (WorkProgress).</summary>
public sealed class WorkProgressTests
{
    [Fact]
    public void The_bar_is_that_of_the_step_and_begins_again_with_each()
    {
        using WorkProgress work = new(WorkSteps.Zipping);
        work.Begin(WorkPhases.Writing, files: 1, bytes: 1_000_000);
        Assert.Equal((2, 5, 0d), (work.Status.Step, work.Status.Steps, work.Status.Fraction));
        work.Add(files: 1, bytes: 1_000_000);
        Assert.Equal(1, work.Status.Fraction);

        work.Begin(WorkPhases.Checking, files: 4);
        Assert.Equal((3, 5, 0d), (work.Status.Step, work.Status.Steps, work.Status.Fraction));
    }

    [Fact]
    public void A_step_of_which_nothing_can_be_counted_has_no_fraction()
    {
        using WorkProgress work = new(WorkSteps.Renaming);
        work.Begin(WorkPhases.RenamingEntry);

        Assert.Null(work.Status.Fraction);
    }

    [Fact]
    public void More_than_there_was_to_do_is_never_told_as_done()
    {
        using WorkProgress work = new(WorkSteps.Unzipping);
        work.Begin(WorkPhases.Unzipping, files: 2, bytes: 100);
        work.Add(files: 3, bytes: 5000);

        WorkStatus status = work.Status;
        Assert.Equal((2, 100L, 1d), (status.Files, status.Bytes, status.Fraction));
    }

    [Fact]
    public void Waiting_is_no_step_and_the_step_goes_on_where_it_was_afterwards()
    {
        using WorkProgress work = new(WorkSteps.Copying);
        work.Begin(WorkPhases.CopyingEntries, files: 2);
        work.Add(files: 1);
        Guid other = Guid.NewGuid();

        work.BeginWaiting(forId: other);
        Assert.True(work.Status.IsWaiting);
        Assert.Equal((WorkPhases.Waiting, 3, other), (work.Status.Phase, work.Status.Step, work.Status.WaitsForId));
        work.EndWaiting();

        Assert.False(work.Status.IsWaiting);
        Assert.Equal((WorkPhases.CopyingEntries, 1), (work.Status.Phase, work.Status.Files));
    }

    [Fact]
    public void Past_the_point_where_it_finishes_it_cant_be_cancelled()
    {
        using WorkProgress work = new(WorkSteps.Copying);
        work.Finish();

        Assert.False(work.TryCancel());
        Assert.False(work.IsCancelled);
        Assert.True(work.Status.IsFinishing);
        work.ThrowIfCancelled();

        // ...unless that was undone
        work.CanBeCancelledAgain();
        Assert.True(work.TryCancel());
        _ = Assert.ThrowsAny<OperationCanceledException>(work.ThrowIfCancelled);
    }

    [Fact]
    public void Cancelled_before_that_point_it_never_gets_past_it()
    {
        using WorkProgress work = new(WorkSteps.Copying);
        Assert.True(work.TryCancel());

        _ = Assert.ThrowsAny<OperationCanceledException>(work.Finish);
        Assert.False(work.Status.IsFinishing);
    }

    [Fact]
    public void Stopped_by_the_switch_while_it_finishes_it_stops_once_it_can_again()
    {
        using WorkProgress work = new(WorkSteps.Copying);
        work.Finish();
        Assert.False(work.TryCancel(bySwitch: true));
        work.ThrowIfCancelled();

        work.CanBeCancelledAgain();

        Assert.True(work.IsStoppedBySwitch);
        _ = Assert.ThrowsAny<OperationCanceledException>(work.ThrowIfCancelled);
    }

    [Fact]
    public void Who_cancelled_it_before_the_switch_did_so_for_good()
    {
        using WorkProgress work = new(WorkSteps.Copying);
        Assert.True(work.TryCancel());

        Assert.True(work.TryCancel(bySwitch: true));
        Assert.False(work.IsStoppedBySwitch);
    }

    [Fact]
    public void Stopped_with_the_app_it_isnt_cancelled_itself()
    {
        using CancellationTokenSource stopping = new();
        using WorkProgress work = new(WorkSteps.Copying, stopping.Token);
        stopping.Cancel();

        Assert.False(work.IsCancelled);
        _ = Assert.ThrowsAny<OperationCanceledException>(work.ThrowIfCancelled);
        _ = Assert.ThrowsAny<OperationCanceledException>(work.Finish);
    }
}
