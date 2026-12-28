using Notes.Features.Helpers;

namespace Notes.Features.Operations;

/// <summary>
/// The texts of the list of operations (<see cref="_Operations"/>) and of what it answers. A site with texts of its own derives from this class
/// and registers it in place of this one, as for <see cref="Components.Toolbar.ToolbarTexts"/>.
/// </summary>
public class OperationTexts
{
    /// <summary>The button in the navbar, and the title of the dialog.</summary>
    public virtual string Title => "Running storage operations";

    public virtual string Close => "Close";
    public virtual string Cancel => "Cancel";
    public virtual string Nothing => "Nothing is running now.";

    /// <summary>Who started what the app does by itself (zipping idle folders, going on after a restart).</summary>
    public virtual string TheApp => "the app";

    public virtual string StartedBy => "by {user}";
    public virtual string Cancelling => "Cancelling…";
    public virtual string MayNotCancel => "Only who started it, or an admin, may cancel it.";
    public virtual string CancelFailed => "It could not be cancelled ({status}).";

    /// <summary>What is on its way into a directory, above its entries (<see cref="_EntriesInWork"/>).</summary>
    public virtual string Arriving => "On their way into this directory";

    // The switch for all of them (Switching.StorageOperationsSwitch), in the dialog of the kill switch

    public virtual string Switch => "Storage operations";
    public virtual string SwitchHint => "Off: what is being zipped, unzipped, copied, moved or deleted is cancelled, and nothing new is started. "
        + "Zipped directories can't be opened. The site stays up.";
    public virtual string SwitchFailed => "Storage operations could not be switched ({status}).";

    // The server's

    /// <summary>Why nothing is started while they are switched off: the answer to what is asked for, and in the list.</summary>
    public virtual string SwitchedOff => "Storage operations are switched off. An admin can switch them on again.";

    /// <summary>The page of an entry in a zipped folder meanwhile.</summary>
    public virtual string ZippedWhileSwitchedOff => "'{entry}' is zipped and can't be opened now, as storage operations are switched off.";

    public virtual string AdminsSwitch => "Only admins may switch storage operations on or off.";
    public virtual string SwitchNotSaved => "Switched, but it could not be saved: the next restart undoes it. The log says why.";

    public virtual string NotFound => "That operation is no longer running.";

    /// <summary>Past the point where it can be cancelled (under the bar of it, and the server's answer to a Cancel that came too late).</summary>
    public virtual string IsFinishing => "Almost done: it can't be cancelled any more.";

    /// <summary>
    /// The toast of a page where an operation began (<see cref="OperationNotifications"/>): what it is and where (<see cref="TitleOf"/>), and
    /// who started it (null: the user of the page).
    /// </summary>
    public virtual string Began(string title, string? startedBy)
        => startedBy is null ? $"{title}: started by you" : $"{title}: started by {startedBy}";

    /// <summary>The toast of a page where an operation ended: how, and what came of it or why not.</summary>
    /// <param name="isCancelledByReader">Whether the user of the page cancelled it.</param>
    /// <param name="isForAdmin">Whether the user of the page is an admin, who is told what is about how the site is run too.</param>
    public virtual string Ended(string title, OperationEnd end, bool isCancelledByReader, bool isForAdmin) => end switch
    {
        { Outcome: OperationOutcome.Done } => $"{title}: done{ResultOf(end)}",
        { Outcome: OperationOutcome.Stopped, Reason: OperationReason.Cancelled } => isCancelledByReader ? $"{title}: cancelled by you"
            : end.CancelledByName is { } name ? $"{title}: cancelled by {name}" : $"{title}: cancelled",
        { Outcome: OperationOutcome.Stopped } => $"{title}: stopped{end.Reason switch
        {
            OperationReason.SwitchedOff => ", as storage operations were switched off",
            OperationReason.Opened => ", as it was opened",
            OperationReason.InUse => ", as it is in use",
            OperationReason.NeedsPassword => ", as it has to be unlocked with its password first",
            OperationReason.NeedsAttention => ", as it needs attention first",
            _ => ""
        }}",
        _ => $"{title}: failed{end.Reason switch
        {
            OperationReason.InUse => ", as something in it is in use",
            OperationReason.Damaged => ", as its archive can't be read",
            OperationReason.NeedsPassword => ", as it has to be unlocked with its password first",
            OperationReason.NeedsAttention => ", as a directory in it needs attention first",
            OperationReason.NoSpace when isForAdmin => ", as there is no space left on the disk",
            OperationReason.Unknown when isForAdmin => ". The log says why.",
            _ => ""
        }}"
    };

    /// <summary>
    /// The toast that tells who started an operation how it ended, where the page that asked for it was answered before:
    /// <paramref name="ended"/> as everyone is told, or for one that failed only what it was, with what the answer would have said.
    /// </summary>
    public virtual string EndedAfterAnswer(string title, string ended, OperationEnd end) => end switch
    {
        { Message: not { Length: > 0 } } => ended,
        { Outcome: OperationOutcome.Failed } => $"{title}: failed. {end.Message}",
        { Outcome: OperationOutcome.Done } => $"{ended}. {end.Message}",
        _ => ended
    };

    /// <summary>The toast where several that were done in one go ended.</summary>
    public virtual string ManyEnded(string title, IReadOnlyList<OperationEnd> ends)
    {
        int done = ends.Count(end => end.IsDone);
        int failed = ends.Count(end => end.Outcome == OperationOutcome.Failed);
        int stopped = ends.Count - done - failed;
        if (done == ends.Count)
            return $"{title}: done{ResultOf(new OperationEnd(OperationOutcome.Done)
            {
                BytesBefore = ends.Sum(end => end.BytesBefore ?? 0),
                BytesAfter = ends.Sum(end => end.BytesAfter ?? 0)
            })}";
        (int Count, string How)[] counts = [(done, "done"), (stopped, "stopped"), (failed, "failed")];
        return $"{title}: {string.Join(", ", counts.Where(count => count.Count > 0).Select(count => $"{count.Count} {count.How}"))}";
    }

    /// <summary>What an operation came to, after "done": sizes before and after, the size of what it made, or the number of entries.</summary>
    protected virtual string ResultOf(OperationEnd end) => end switch
    {
        { BytesBefore: > 0 and { } before, BytesAfter: > 0 and { } after } => $", {ByteSizes.Format(before)} to {ByteSizes.Format(after)}",
        { BytesAfter: > 0 and { } size } => $", {ByteSizes.Format(size)}",
        { Entries: { } entries } => entries == 1 ? ", 1 entry" : $", {entries} entries",
        _ => ""
    };

    /// <summary>The link of a toast about one that failed, to where it is.</summary>
    public virtual string OpenLink => "Open";

    /// <summary>What an operation is called in the list (where it runs is next to it).</summary>
    public virtual string Name(OperationKind kind) => kind switch
    {
        OperationKind.Zipping => "Zipping an archived directory",
        OperationKind.Unzipping => "Unzipping an archived directory",
        OperationKind.PreparingDownload => "Preparing a download",
        OperationKind.UnzippingUpload => "Unzipping an uploaded archive",
        OperationKind.Copying => "Copying selected entries here",
        OperationKind.Moving => "Moving selected entries here",
        OperationKind.Renaming => "Renaming a directory",
        OperationKind.DeletingLeftovers => "Deleting what zipping or unzipping left",
        OperationKind.PuttingIntoArchived => "Putting the files next to an archive into its directory",
        OperationKind.DeletingNextToArchive => "Deleting the files next to an archive",
        OperationKind.UnzippingIntoDirectory => "Unzipping an archive into its directory",
        OperationKind.DeletingArchive => "Deleting the archive in a directory",
        OperationKind.DeletingUnzippedCopy => "Deleting an unzipped copy",
        OperationKind.TurningOff => "Turning off archiving of a directory",
        OperationKind.ChangingItems => "Changing the items of a list",
        _ => "Deleting selected entries"
    };

    /// <summary>What several operations that are done in one go are called in the toasts.</summary>
    public virtual string TitleOfMany(OperationKind kind, int count) => kind switch
    {
        OperationKind.Zipping => $"Zipping {count} directories",
        OperationKind.Unzipping => $"Unzipping {count} directories",
        OperationKind.TurningOff => $"Turning off archiving of {count} directories",
        _ => $"{Name(kind)} ({count})"
    };

    /// <summary>What an operation is called where something waits for it: what it does, and where.</summary>
    public virtual string TitleOf(OperationKind kind, string where) => kind switch
    {
        OperationKind.Zipping => $"Zipping {where}",
        OperationKind.Unzipping => $"Unzipping {where}",
        OperationKind.PreparingDownload => $"Preparing a download of {where}",
        OperationKind.UnzippingUpload => $"Unzipping the upload {where}",
        OperationKind.Copying => $"Copying into {where}",
        OperationKind.Moving => $"Moving into {where}",
        OperationKind.Renaming => $"Renaming {where}",
        OperationKind.DeletingLeftovers => "Deleting what zipping or unzipping left",
        OperationKind.PuttingIntoArchived => $"Putting the files next to its archive into {where}",
        OperationKind.DeletingNextToArchive => $"Deleting the files next to the archive of {where}",
        OperationKind.UnzippingIntoDirectory => $"Unzipping the archive in {where}",
        OperationKind.DeletingArchive => $"Deleting the archive in {where}",
        OperationKind.DeletingUnzippedCopy => $"Deleting the unzipped copy of {where}",
        OperationKind.TurningOff => $"Turning off archiving of {where}",
        OperationKind.ChangingItems => $"Changing the items of {where}",
        _ => $"Deleting in {where}"
    };
}
