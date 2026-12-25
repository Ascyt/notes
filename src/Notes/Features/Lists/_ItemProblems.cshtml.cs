using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Auth;
using Notes.Features.Editor.Live;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.Markdown.Preview;

namespace Notes.Features.Lists;

/// <summary>The notice of why an item doesn't follow the definition of its list.</summary>
public class _ItemProblems : PageModel
{
    /// <summary>The styles and the script of the notice, by their paths in the library (see <see cref="Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Features/Lists/_ItemProblems.css";
    public const string Script = "Features/Lists/_ItemProblems.js";

    public const string ViewName = "/Features/Lists/_ItemProblems.cshtml";

    /// <summary>More than anyone looks through: the rest is only counted.</summary>
    private const int MostShown = 100;

    public required IReadOnlyList<ItemProblem> Problems { get; init; }

    public IEnumerable<ItemProblem> Shown => Problems.Take(MostShown);

    public int NotShown => Math.Max(0, Problems.Count - MostShown);

    /// <summary>The text, cut at its backticks: what is between two of them is code.</summary>
    public static IEnumerable<(string Text, bool IsCode)> PartsOf(string text)
        => text.Split('`').Select((part, index) => (part, index % 2 == 1)).Where(part => part.part != "");
}

/// <summary>
/// Answers <c>POST ?itemProblems</c>: the notice for the text in the body (<see cref="UnsavedMarkdown"/>), as it is in the editor. Nothing is
/// saved.
/// </summary>
public sealed class ItemProblemsHandler(UnsavedMarkdown unsaved, ItemChecker checker, FragmentAnswers answers) : IEntryPostAction
{
    public string Parameter => "itemProblems";
    public AccessNeeded Needs => AccessNeeded.Known;

    public async Task<IActionResult> PostAsync(EntryRequest request)
    {
        (string? text, IActionResult? refusal) = await unsaved.ReadAsync(request);
        return text is null ? refusal!
            // (No list any more: nothing is wrong with the file)
            : answers.Of(request.Context, new FragmentView(_ItemProblems.ViewName,
                new _ItemProblems { Problems = checker.ProblemsOf(request.PhysicalPath, text) ?? [] }));
    }
}

/// <summary><c>?fragment=item-problems</c>: the notice for the file as it is now, for whoever may change it.</summary>
public sealed class ItemProblemsFragment(AccessTree tree, LiveDocuments documents, ItemChecker checker) : IEntryFragment
{
    public string Name => "item-problems";

    public async Task<FragmentView?> ViewForAsync(EntryRequest request)
        => tree.GetAccess(request.User, request.PhysicalPath).CanWrite
           && await documents.CurrentTextOfAsync(request.PhysicalPath) is { } text
           && checker.ProblemsOf(request.PhysicalPath, text) is { } problems
            ? new FragmentView(_ItemProblems.ViewName, new _ItemProblems { Problems = problems })
            : null;
}
