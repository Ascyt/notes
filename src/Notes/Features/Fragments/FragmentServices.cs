using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notes.Features.EntryActions;

namespace Notes.Features.Fragments;

public static class FragmentServices
{
    /// <summary>What answers <c>?fragment=</c>, which the features fill with <see cref="AddFragment{TFragment}"/>.</summary>
    public static IServiceCollection AddFragments(this IServiceCollection services)
    {
        services.TryAddSingleton<Components.Modal.DialogTexts>();
        _ = services.AddSingleton<FragmentAnswers>();
        _ = services.AddSingleton<AppFragmentFilter>();
        // On every page, also those of the site, whose layout may have the same parts (docs/library.md)
        _ = services.Configure<MvcOptions>(options => options.Filters.AddService<AppFragmentFilter>());
        return services.AddEntryAction<FragmentHandler>();
    }

    /// <summary>Registers a fragment, of the app (<see cref="IAppFragment"/>) or of an entry (<see cref="IEntryFragment"/>).</summary>
    public static IServiceCollection AddFragment<TFragment>(this IServiceCollection services) where TFragment : class, IFragment
        => typeof(IAppFragment).IsAssignableFrom(typeof(TFragment))
            ? services.AddSingleton(typeof(IAppFragment), typeof(TFragment))
            : services.AddSingleton(typeof(IEntryFragment), typeof(TFragment));
}
