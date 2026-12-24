using Microsoft.Extensions.DependencyInjection.Extensions;
using Notes.Features.Fragments;

namespace Notes.Features.Information;

public static class InformationServices
{
    /// <summary>What there is to know about an entry (<c>?fragment=information</c>), with its texts (the site's to replace).</summary>
    public static IServiceCollection AddInformation(this IServiceCollection services)
    {
        services.TryAddSingleton<InformationTexts>();
        _ = services.AddSingleton<EntryInformationReader>();
        return services.AddFragment<InformationDialog>();
    }
}
