using Microsoft.Extensions.DependencyInjection.Extensions;
using Notes.Features.Components.Assets;
using Notes.Features.Fragments;

namespace Notes.Features.Preview;

public static class PreviewServices
{
    /// <summary>The preview of a page over another one.</summary>
    public static IServiceCollection AddPreview(this IServiceCollection services)
    {
        services.TryAddSingleton<PreviewTexts>();
        return services.AddComponentStyles(_PreviewModal.Styles).AddFragment<PreviewDialog>();
    }
}
