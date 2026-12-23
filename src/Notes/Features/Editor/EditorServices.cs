using Microsoft.Extensions.DependencyInjection.Extensions;
using Notes.Features.Components.Assets;
using Notes.Features.Editor.EditorHelp;
using Notes.Features.Editor.EditorToolbar;
using Notes.Features.Editor.InsertMedia;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Pages.Editor;

namespace Notes.Features.Editor;

public static class EditorServices
{
    /// <summary>
    /// Saving a file from the editor (the POST of the file itself, and live with auto-save), and the page of a file with its editors: its texts (the site's to replace,
    /// see <see cref="EditorTexts"/>) and styles.
    /// </summary>
    public static IServiceCollection AddEditor(this IServiceCollection services)
    {
        services.TryAddSingleton<EditorTexts>();
        services.TryAddSingleton<InsertMediaTexts>();
        services.TryAddSingleton<EditorToolbarTexts>();
        services.TryAddSingleton<EditorHelpTexts>();
        _ = services.AddSingleton<MarkdownTools>();
        // Files edited live (auto-save), which write what is pending when the app stops
        _ = services.AddSingleton<FileContentsWriter>();
        _ = services.AddSingleton<Live.LiveDocuments>();
        _ = services.AddHostedService(provider => provider.GetRequiredService<Live.LiveDocuments>());
        _ = services.AddHostedService<Live.DocumentEditorsLiveUpdates>();
        return services
            .AddComponentStyles(FileView.Styles, FileView.BinaryStyles, _InsertMedia.Styles, _EditorToolbar.Styles)
            .AddEntryAction<SaveHandler>()
            .AddFragment<InsertMediaDialog>()
            .AddFragment<EditorHelpDialog>();
    }
}
