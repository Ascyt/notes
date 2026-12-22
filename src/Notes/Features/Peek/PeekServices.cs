using Microsoft.Extensions.DependencyInjection.Extensions;
using Notes.Features.Components.Assets;
using Notes.Features.Fragments;

namespace Notes.Features.Peek;

public static class PeekServices
{
    /// <summary>The peek of a page over another one.</summary>
    public static IServiceCollection AddPeek(this IServiceCollection services)
    {
        services.TryAddSingleton<PeekTexts>();
        return services.AddComponentStyles(_PeekModal.Styles).AddFragment<PeekDialog>();
    }
}
