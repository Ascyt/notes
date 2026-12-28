using System.Text.Json.Serialization;

namespace Notes.Features.Helpers;

/// <summary>
/// What long work (a storage operation) is doing now, as the pages are told it: which of its steps, and how much of that step is done. Made by
/// <see cref="WorkProgress"/>, said in words by the pages (<c>describeProgress</c> in site.ts, with
/// <see cref="Components.Busy.ProgressTexts"/>). Specified in docs/development/storage-operations.md ("Steps and bars").
/// </summary>
/// <param name="Phase">What it does now, one of <see cref="WorkPhases"/>: its step, or what it waits for.</param>
/// <param name="Step">The number of the step (from 1), of <paramref name="Steps"/>, which stay as many as they were at the beginning.</param>
/// <param name="Fraction">How much of the step is done (0 to 1); null where that can't be told.</param>
public sealed record WorkStatus(string Phase, int Step = 1, int Steps = 1, double? Fraction = null, int Files = 0, int TotalFiles = 0,
    long Bytes = 0, long TotalBytes = 0)
{
    /// <summary>Whether it waits (<see cref="Phase"/> says for what), which is no step: the step it is at comes after that.</summary>
    public bool IsWaiting { get; init; }

    /// <summary>The operation it waits for, where that is known.</summary>
    [JsonIgnore]
    public Guid? WaitsForId { get; init; }

    /// <summary>The title of that operation, for whoever may see it (<see cref="Operations.StorageOperations.StatusFor"/>).</summary>
    public string? WaitingFor { get; init; }

    /// <summary>Whether it is past the point where it can be cancelled: it finishes.</summary>
    public bool IsFinishing { get; init; }
}

/// <summary>What long work does (<see cref="WorkStatus.Phase"/>), as the pages know it.</summary>
public static class WorkPhases
{
    // ---- Waiting, which is no step

    /// <summary>Waiting for its turn, or for another operation.</summary>
    public const string Waiting = "waiting";

    /// <summary>Waiting until nothing uses the folder any more.</summary>
    public const string InUse = "inUse";

    // ---- Zipping and unzipping an archived folder

    /// <summary>Finding out how much there is (walking the files).</summary>
    public const string Measuring = "measuring";

    public const string Writing = "writing";

    /// <summary>Writing an archive that is encrypted.</summary>
    public const string Encrypting = "encrypting";

    /// <summary>Reading the new archive back, to know it holds what was zipped.</summary>
    public const string Checking = "checking";

    /// <summary>Putting the new archive in place of the old one.</summary>
    public const string Replacing = "replacing";

    public const string Deleting = "deleting";

    /// <summary>Overwriting what was unzipped before it is deleted (encrypted ones).</summary>
    public const string Overwriting = "overwriting";

    /// <summary>Overwriting and deleting what zipping or unzipping left when the app stopped.</summary>
    public const string DeletingLeftovers = "deletingLeftovers";

    public const string Unzipping = "unzipping";

    /// <summary>Putting what was unzipped in place.</summary>
    public const string Placing = "placing";

    // ---- Downloads

    /// <summary>Zipping the archived folders that go into a download as they are kept.</summary>
    public const string ZippingKept = "zippingKept";

    /// <summary>Copying an archive (the as-is download).</summary>
    public const string Copying = "copying";

    // ---- Copying, moving, deleting and renaming entries

    /// <summary>Unzipping the archived folders in them, to check what is in those.</summary>
    public const string UnzippingInside = "unzippingInside";

    public const string CheckingEntries = "checkingEntries";

    /// <summary>Zipping the archived folders in them again: they go as their archives.</summary>
    public const string ZippingInside = "zippingInside";

    public const string CopyingEntries = "copyingEntries";

    /// <summary>Putting the copies in place.</summary>
    public const string PlacingEntries = "placingEntries";

    /// <summary>Moving them within one location: renaming them.</summary>
    public const string MovingEntries = "movingEntries";

    /// <summary>Deleting the originals, after moving the entries to another location.</summary>
    public const string DeletingOriginals = "deletingOriginals";

    public const string DeletingEntries = "deletingEntries";

    /// <summary>Overwriting them before they are deleted (what may have been encrypted).</summary>
    public const string OverwritingEntries = "overwritingEntries";

    public const string RenamingEntry = "renamingEntry";

    // ---- Turning archiving off

    /// <summary>Moving what was in an archived folder back into the folder.</summary>
    public const string MovingBack = "movingBack";
}

/// <summary>The steps of each kind of long work, in their order.</summary>
public static class WorkSteps
{
    public static readonly IReadOnlyList<string> Zipping =
        [WorkPhases.Measuring, WorkPhases.Writing, WorkPhases.Checking, WorkPhases.Replacing, WorkPhases.Deleting];

    public static readonly IReadOnlyList<string> Unzipping = [WorkPhases.Unzipping, WorkPhases.Placing];
    public static readonly IReadOnlyList<string> DeletingLeftovers = [WorkPhases.Measuring, WorkPhases.DeletingLeftovers];

    public static readonly IReadOnlyList<string> Downloading =
        [WorkPhases.UnzippingInside, WorkPhases.ZippingKept, WorkPhases.Measuring, WorkPhases.Writing];

    public static readonly IReadOnlyList<string> DownloadingAsIs = [WorkPhases.ZippingKept, WorkPhases.Copying];
    public static readonly IReadOnlyList<string> UnzippingUpload = [WorkPhases.Measuring, WorkPhases.Unzipping, WorkPhases.Placing];

    public static readonly IReadOnlyList<string> Copying =
        [WorkPhases.UnzippingInside, WorkPhases.CheckingEntries, WorkPhases.CopyingEntries, WorkPhases.PlacingEntries];

    public static readonly IReadOnlyList<string> MovingWithinLocation =
        [WorkPhases.CheckingEntries, WorkPhases.ZippingInside, WorkPhases.MovingEntries];

    public static readonly IReadOnlyList<string> MovingToOtherLocation =
        [WorkPhases.CheckingEntries, WorkPhases.ZippingInside, WorkPhases.CopyingEntries, WorkPhases.PlacingEntries,
            WorkPhases.DeletingOriginals];

    public static readonly IReadOnlyList<string> Deleting =
        [WorkPhases.CheckingEntries, WorkPhases.DeletingEntries];

    public static readonly IReadOnlyList<string> PuttingIntoArchived = [WorkPhases.MovingEntries];
    public static readonly IReadOnlyList<string> DeletingForGood = [WorkPhases.DeletingEntries];

    public static readonly IReadOnlyList<string> Renaming =
        [WorkPhases.CheckingEntries, WorkPhases.RenamingEntry];

    public static readonly IReadOnlyList<string> ChangingItems = [WorkPhases.CheckingEntries, WorkPhases.PlacingEntries];

    public static readonly IReadOnlyList<string> TurningOff =
        [WorkPhases.ZippingInside, WorkPhases.Unzipping, WorkPhases.Placing, WorkPhases.MovingBack];
}
