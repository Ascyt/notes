using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Runner;

/// <summary>What is listed under the field of the runner for a query (<see cref="RunnerHandler"/>).</summary>
public class _RunnerResults : PageModel
{
    /// <summary>
    /// What the last part matches, best first (the first is where the query leads), all in one directory; where it ends with <c>..</c> or
    /// <c>.</c>, the directory it goes to (as where it lists an empty directory). Never empty.
    /// </summary>
    public required IReadOnlyList<RunnerResultEntry> Results { get; init; }

    /// <summary>Whether it matches more than <see cref="RunnerHandler.MaxResults"/>, which aren't listed.</summary>
    public required bool HasMore { get; init; }

    /// <summary>The directory the results are in, as a path from the root; null for the root, which is in none.</summary>
    public string? Folder => Results[0].Path is "/" ? null
        : Results[0].Path.LastIndexOf('/') is var slash and > 0 ? Results[0].Path[..slash] : "/";
}

/// <param name="Address">Its address.</param>
/// <param name="Path">Its path as a query from the root (<c>/docs/usage</c>).</param>
/// <param name="Completion">What Tab puts in the field: the path, with a trailing <c>/</c> for a directory that can be gone into.</param>
/// <param name="Name">Its name.</param>
/// <param name="ShownName">The name the listing shows (a markdown file's title, otherwise its name).</param>
/// <param name="Icon">The icon of the listing (Font Awesome classes).</param>
/// <param name="PasswordLocked">Whether a password locks it (going there asks for it).</param>
/// <param name="HasCard">Whether it has a card, which the chosen one has at its right (reference-cards.ts).</param>
/// <param name="LeadsTo">For a redirect, its target as it is shown; null for an entry.</param>
public sealed record RunnerResultEntry(string Address, string Path, string Completion, string Name, string ShownName, string Icon, bool PasswordLocked,
    bool HasCard, string? LeadsTo = null)
{
    /// <summary>
    /// What is shown after the name: for a redirect where it leads, and where a title stands in for the file name, that name, which is what the
    /// address and Tab go by.
    /// </summary>
    public string? Detail => LeadsTo is not null ? "→ " + LeadsTo : ShownName != Name ? Name : null;
}
