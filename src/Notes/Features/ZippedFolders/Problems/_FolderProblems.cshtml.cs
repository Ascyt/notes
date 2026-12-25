using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.EntrySettings;

namespace Notes.Features.ZippedFolders.Problems;

/// <summary>A button of a problem: one of its ways out.</summary>
/// <param name="Way">What it asks for (<see cref="ProblemHandler"/>), or null for a button that does something else.</param>
/// <param name="Question">What is asked before it is done, or null to do it at once.</param>
/// <param name="Deletes">Whether it deletes something (a red button).</param>
/// <param name="UsesPassword">Whether it sends what is typed into the problem's password field.</param>
public sealed record ShownSolution(ProblemSolution? Way, string Label, string? Question = null, bool Deletes = false, bool UsesPassword = false)
{
    /// <summary>For one that leads somewhere (the configuration): where.</summary>
    public string? Href { get; init; }

    /// <summary>Where the page goes once it worked, or null to load it again.</summary>
    public string? ThenAddress { get; init; }
}

/// <summary>A problem of a folder, as its page shows it.</summary>
/// <param name="Name">What it is, in a few words.</param>
/// <param name="What">What that means for the folder.</param>
public sealed record ShownProblem(FolderProblemKind Kind, string Name, string What)
{
    /// <summary>For admins: which files it is about, and more.</summary>
    public IReadOnlyList<ShownDetail> Details { get; init; } = [];

    /// <summary>For admins: what else there is to know before one of the ways is chosen.</summary>
    public string? Note { get; init; }

    /// <summary>What the page shows (<see cref="ProblemSolver.FingerprintOf"/>), which each way out sends back.</summary>
    public string Found { get; init; } = "";

    public IReadOnlyList<ShownSolution> Solutions { get; init; } = [];

    public bool IsRed => Kind is FolderProblemKind.WrongPassword or FolderProblemKind.UnreadableArchive;

    /// <summary>Whether the page asks which of the <see cref="Details"/> are in the folder with the same contents.</summary>
    public bool ComparesContents { get; init; }

    /// <summary>Whether a button does (there is much to read).</summary>
    public bool OffersToCompare { get; init; }
}

/// <param name="EntryName">The name of the entry next to the archive, or null for another detail.</param>
public sealed record ShownDetail(string Text, string? EntryName = null);

/// <summary>
/// What is wrong with an archived folder and what can be done about it, above what is in it, or instead of it where it can't be opened
/// (<see cref="IsWholePage"/>). Made by <see cref="ProblemPages"/>.
/// </summary>
public class _FolderProblems : PageModel
{
    public const string Styles = "Features/ZippedFolders/Problems/_FolderProblems.css";
    public const string Script = "Features/ZippedFolders/Problems/_FolderProblems.js";

    /// <summary>The virtual path of the folder, without slashes at either end.</summary>
    public string Display { get; init; } = "";

    public string Address { get; init; } = "";

    public IReadOnlyList<ShownProblem> Problems { get; init; } = [];

    /// <summary>Whether the user may solve them (an admin).</summary>
    public bool CanSolve { get; init; }

    public bool IsWholePage { get; init; }

    /// <summary>Which of its settings have anything set, for the color of the buttons that lead there.</summary>
    public SettingsInUse SettingsInUse { get; init; } = SettingsInUse.None;
}
