using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Auth.Locking;
using Notes.Features.EntrySettings;
using Notes.Features.Helpers;

namespace Notes.Features.ZippedFolders.Problems;

/// <summary>
/// Makes what the page of an archived folder says about its problems (<see cref="_FolderProblems"/>), by what its reader may know: which
/// problem it is, for who may read it; which files it is about and the ways out, for admins.
/// </summary>
public sealed class ProblemPages(ArchivedFolders archives, FolderProblemFinder problemFinder, UnzippedCopies copies,
    FolderPasswords folderPasswords, ProblemsForUsers forUsers, AccessTree tree, LockedUsers lockedUsers, ArchiveSettingsResolver resolver,
    ProblemTexts texts, SettingsInUseReader settingsInUse, ILogger<ProblemPages> logger)
{
    /// <summary>How many entries next to an archive are named.</summary>
    private const int MaxNamed = 20;

    /// <summary>Up to how many bytes they are compared with the folder by the page itself; more only when asked for.</summary>
    private const long MaxComparedBytes = 64L << 20;

    /// <summary>What the page of the directory (its physical path, or that of its unzipped copy) shows, or null if it has no problem.</summary>
    /// <param name="looksAgain">Whether the disk is looked at now; otherwise it was just before.</param>
    public _FolderProblems? Of(ClaimsPrincipal user, string physicalDirectory, bool looksAgain = true)
    {
        string folder = archives.OuterOf(physicalDirectory);
        IReadOnlyList<FolderProblem> problems = looksAgain ? problemFinder.LookForProblems(folder) : problemFinder.ProblemsOf(folder);
        if (problems.Count == 0)
            return null;

        bool canSolve = tree.CanManageConfiguration(user) && !lockedUsers.IsLocked(user);
        bool isClosed = problems.Any(problem => problem.KeepsItClosed);
        string display = forUsers.VirtualPathOf(folder);
        return new _FolderProblems
        {
            Display = display,
            Address = VirtualPaths.ToAddress(display),
            CanSolve = canSolve,
            IsWholePage = isClosed,
            SettingsInUse = settingsInUse.Of(user, folder, isDirectory: true),
            // (What keeps it closed first)
            Problems = [.. problems.OrderByDescending(problem => problem.KeepsItClosed)
                .Select(problem => canSolve ? ForAdmin(folder, problem, isClosed) : ForReader(user, problem))]
        };
    }

    private ShownProblem General(FolderProblem problem) => new(problem.Kind, texts.Name(problem.Kind), texts.What(problem.Kind));

    private ShownProblem ForReader(ClaimsPrincipal user, FolderProblem problem)
        => General(problem) with { Solutions = user.Identity?.IsAuthenticated == true && !lockedUsers.IsLocked(user) ? ForAnyone(problem.Kind) : [] };

    /// <summary>The ways out for whoever may read the folder: unlocking it, and zipping it again as the button of the toolbar does.</summary>
    private List<ShownSolution> ForAnyone(FolderProblemKind kind) => kind switch
    {
        FolderProblemKind.NeedsPassword => [Way(ProblemSolution.Unlock)],
        FolderProblemKind.LastZippingFailed => [new ShownSolution(null, texts.ZipAgain)],
        _ => []
    };

    private ShownSolution Way(ProblemSolution way, bool usesPassword = false, string address = "")
        => new(way, texts.Label(way), texts.Question(way, address), Deletes: way is ProblemSolution.DeleteFiles or ProblemSolution.DeleteArchive
            or ProblemSolution.DeleteDirectory or ProblemSolution.KeepArchive, usesPassword);

    private ShownSolution KeepArchive(string folder, string address)
    {
        ShownSolution way = Way(ProblemSolution.KeepArchive, address: address);
        return copies.ArchivesOfCopy(folder) is { Count: > 0 } replaced ? way with { Question = way.Question + texts.ReplacedArchives(replaced) } : way;
    }

    private ShownProblem ForAdmin(string folder, FolderProblem problem, bool isClosed)
    {
        ShownProblem general = General(problem) with { Solutions = ForAnyone(problem.Kind) };
        string address = forUsers.AddressOf(folder);
        try
        {
            ShownProblem shown = general with { Found = ProblemSolver.FingerprintOf(folder, problem.Kind) };
            switch (problem.Kind)
            {
                case FolderProblemKind.FilesNextToArchive:
                    IReadOnlyList<EntryNextToArchive> entries = NextToArchive.Read(folder).Entries;
                    List<ShownDetail> named = [.. entries.Take(MaxNamed).Select(entry => new ShownDetail(
                        texts.EntryNextToIt(entry.Name, entry.IsDirectory, entry.Files, ByteSizes.Format(entry.Bytes), entry.ModifiedUtc), entry.Name))];
                    if (entries.Count > MaxNamed)
                        named.Add(new ShownDetail(texts.MoreEntries(entries.Count - MaxNamed)));
                    return shown with
                    {
                        Details = named,
                        ComparesContents = !isClosed && entries.Sum(entry => entry.Bytes) <= MaxComparedBytes,
                        OffersToCompare = !isClosed && entries.Sum(entry => entry.Bytes) > MaxComparedBytes,
                        // (Into one that can't be opened nothing can be put)
                        Solutions = [.. isClosed ? Array.Empty<ShownSolution>() : [Way(ProblemSolution.PutIn)], Way(ProblemSolution.DeleteFiles, address: address)]
                    };

                case FolderProblemKind.ArchiveNotTurnedOn:
                    bool isEncrypted = folderPasswords.IsArchiveEncrypted(folder);
                    return shown with
                    {
                        Details = ArchivesIn(folder),
                        Solutions =
                        [
                            Way(ProblemSolution.UnzipHere, usesPassword: isEncrypted),
                            // (With a password it needs more than being turned on: the configuration page asks for it)
                            isEncrypted
                                ? new ShownSolution(null, texts.TurnOnInConfiguration) { Href = VirtualPaths.ToAddress(forUsers.VirtualPathOf(folder)) + "?config" }
                                : Way(ProblemSolution.TurnOn),
                            Way(ProblemSolution.DeleteArchive, address: address)
                        ]
                    };

                case FolderProblemKind.WrongPassword:
                    return shown with
                    {
                        Details = ArchivesIn(folder),
                        Note = resolver.SettingsOf(folder) is { Encrypted: true } ? texts.WillBeEncrypted : texts.WontBeEncrypted,
                        Solutions = [Way(ProblemSolution.OpenWithPassword, usesPassword: true)]
                    };

                case FolderProblemKind.UnreadableArchive:
                    string above = forUsers.VirtualPathOf(folder) is var path && path.LastIndexOf('/') is >= 0 and var last ? path[..last] : "";
                    return shown with
                    {
                        Details = ArchivesIn(folder),
                        Solutions = [Way(ProblemSolution.TryToOpen),
                            Way(ProblemSolution.DeleteDirectory, address: address) with { ThenAddress = VirtualPaths.ToAddress(above) }]
                    };

                case FolderProblemKind.ArchiveChanged:
                    return shown with
                    {
                        Details = ArchivesIn(folder),
                        Solutions = [Way(ProblemSolution.KeepCopy, address: address), KeepArchive(folder, address)]
                    };

                case FolderProblemKind.CopyGone:
                    return shown with { Solutions = [Way(ProblemSolution.Confirm)] };

                case FolderProblemKind.LastZippingFailed:
                    return shown with { Note = problem.Reason is { } reason ? texts.ZippingFailedBecause(reason) : null };

                default:
                    return shown;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // (Changed this moment, or not readable: the page says what is known)
            logger.LogWarning(e, "Could not look at what the problem of {folder} is about", folder);
            return general;
        }
    }

    private List<ShownDetail> ArchivesIn(string folder)
        => [.. KnownArchives.In(folder).Select(archive
            => new ShownDetail(texts.ArchiveNow(archive.Name, ByteSizes.Format(archive.Size), archive.ModifiedUtc)))];
}
