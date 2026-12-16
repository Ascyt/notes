using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Notes.Features.Components.Loading;

/// <summary>Says that something the page doesn't wait for is loading, in the place where it will be.</summary>
public class _LoadingExtra : PageModel
{
    /// <summary>What is loading, as its own heading calls it.</summary>
    public required string What { get; init; }
}
