using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Helpers;
using Notes.Features.Markdown.Titles;
using Notes.Features.Media;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;
using Notes.Features.ZippedFolders;

namespace Notes.Features.Markdown.Cards;

/// <summary>
/// Which entries have a card (docs/usage/references.md, The card), for everything that shows one: references, listings, the runner, and the
/// answer with the card itself (<see cref="ReferenceCardHandler"/>).
/// </summary>
public sealed class EntryCards(EntryOptions options, ArchivedFolders archives, IPathService paths, AccessTree tree)
{
    /// <summary>
    /// Whether there is something to see of the entry (physical path), and the user hasn't switched its card off (<c>showInCard</c>). Whether they
    /// may open it is not asked.
    /// </summary>
    public bool HasCard(ClaimsPrincipal user, string physicalPath, bool isDirectory)
        => (isDirectory ? archives.ArchiveStateOf(physicalPath) is null or ArchiveState.Unzipped : IsOfShownKind(physicalPath))
           && options.SettingFor(user, physicalPath, isDirectory, OptionSettings.ShowInCard).Value?.GetValue<bool>() != false;

    /// <summary>The same for an entry by its virtual path, which may be gone, or none the user may open: then it has none.</summary>
    public bool HasCardAt(ClaimsPrincipal user, string virtualPath)
    {
        if (paths.ToPhysicalPath(virtualPath) is not { } physicalPath)
            return false;
        bool isDirectory = Directory.Exists(physicalPath);
        return (isDirectory || File.Exists(physicalPath)) && tree.CanOpen(user, physicalPath) && HasCard(user, physicalPath, isDirectory);
    }

    private static bool IsOfShownKind(string file) => MarkdownTitles.IsMarkdown(file) || MediaTypes.KindOf(file) is MediaKind.Image or MediaKind.Video;
}
