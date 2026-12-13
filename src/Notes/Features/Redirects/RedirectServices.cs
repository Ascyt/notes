using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Notes.Features.Redirects;

public static class RedirectServices
{
    /// <summary>Following the redirects in addresses (docs/preferences/redirects.md); its texts are the site's to replace.</summary>
    public static IServiceCollection AddRedirects(this IServiceCollection services)
    {
        services.TryAddSingleton<RedirectTexts>();
        _ = services.AddSingleton<RedirectChecks>();
        _ = services.AddSingleton<RedirectListing>();
        return services.AddSingleton<RedirectFollower>();
    }
}
