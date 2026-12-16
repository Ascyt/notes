using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Auth;
using Notes.Features.Components.Selection;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;

namespace Notes.Features.Components.Archive;

/// <summary>The dialog that asks how to make an archive before it is downloaded (see <see cref="ArchiveHandler"/>).</summary>
public class _ArchiveModal : PageModel
{
    /// <summary>The script of the dialog, by its path in the library (see <see cref="Assets.ComponentAssets"/>).</summary>
    public const string Script = "Features/Components/Archive/_ArchiveModal.js";

    /// <summary>The archived folders in what is downloaded.</summary>
    public required IReadOnlyList<ArchivedFolderInDownload> Folders { get; init; }

    /// <summary>Whether the user may have them go in as they are kept (admins). For everyone else they are unzipped for it.</summary>
    public required bool MayKeepAsIs { get; init; }
}

/// <summary>
/// <c>?fragment=archive</c>: the dialog for the directory of the request, or with <c>&amp;of=selection</c> for the user's selection. For whoever
/// is logged in, as the archive is made for their id.
/// </summary>
public sealed class ArchiveDialog(ArchiveHandler archives) : IEntryFragment
{
    public string Name => "archive";

    public FragmentView? ViewFor(EntryRequest request)
    {
        bool ofSelection = request.Request.Query["of"] == "selection";
        if (SelectionHandler.UserIdOf(request.User) is not { } userId || (!ofSelection && !Directory.Exists(request.PhysicalPath)))
            return null;
        return new FragmentView("/Features/Components/Archive/_ArchiveModal.cshtml", new _ArchiveModal
        {
            Folders = archives.FoldersIn(request, userId, ofSelection),
            MayKeepAsIs = request.User.IsInRole(AppAccess.AdminRole)
        });
    }
}
