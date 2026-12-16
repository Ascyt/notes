using Microsoft.AspNetCore.Mvc.Filters;

namespace Notes.Features.Fragments;

/// <summary>
/// Answers <c>?fragment=</c> for the fragments that are the same on every page (<see cref="IAppFragment"/>), in place of the page: after the
/// page's own check of who may open it, but before the page itself runs. A name it doesn't know is left to the page (that of the entries has
/// fragments of its own, see <see cref="FragmentHandler"/>).
/// </summary>
public sealed class AppFragmentFilter(IEnumerable<IAppFragment> fragments, FragmentAnswers answers) : IAsyncResourceFilter
{
    private readonly Dictionary<string, IAppFragment> _byName = fragments.ToDictionary(fragment => fragment.Name, StringComparer.Ordinal);

    public Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        HttpRequest request = context.HttpContext.Request;
        // (Named twice, it is left to the page, which refuses a repeated parameter)
        if (HttpMethods.IsGet(request.Method)
            && request.Query.TryGetValue(FragmentAnswers.Parameter, out var names) && names is [{ } name]
            && _byName.TryGetValue(name, out IAppFragment? fragment))
        {
            context.Result = answers.Of(context.HttpContext, fragment.ViewFor(context.HttpContext));
            return Task.CompletedTask;
        }
        return next();
    }
}
