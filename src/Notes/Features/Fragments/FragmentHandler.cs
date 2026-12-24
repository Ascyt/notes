using Microsoft.AspNetCore.Mvc;
using Notes.Features.EntryActions;

namespace Notes.Features.Fragments;

/// <summary>Answers <c>?fragment=</c> for the fragments of an entry (<see cref="IEntryFragment"/>).</summary>
public sealed class FragmentHandler(IEnumerable<IEntryFragment> fragments, FragmentAnswers answers) : IEntryGetAction
{
    private readonly Dictionary<string, IEntryFragment> _byName = fragments.ToDictionary(fragment => fragment.Name, StringComparer.Ordinal);

    public string? Parameter => FragmentAnswers.Parameter;

    // (What more one needs is asked by the fragment itself)
    public AccessNeeded Needs => AccessNeeded.Readable;

    public async Task<IActionResult> GetAsync(EntryRequest request)
        => answers.Of(request.Context, _byName.GetValueOrDefault(request.Value) is { } fragment ? await fragment.ViewForAsync(request) : null);
}
