using Microsoft.Extensions.DependencyInjection.Extensions;
using Notes.Features.Components.Assets;
using Notes.Features.EntryActions;

namespace Notes.Features.Runner;

public static class RunnerServices
{
    /// <summary>The runner: where a query leads (<c>?runner=</c>), its texts (the site's to replace) and its styles.</summary>
    public static IServiceCollection AddRunner(this IServiceCollection services)
    {
        services.TryAddSingleton<RunnerTexts>();
        _ = services.AddSingleton<RunnerResolver>();
        _ = services.AddComponentStyles(_Runner.Styles);
        return services.AddEntryAction<RunnerHandler>();
    }
}
