using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;

namespace Notes.Features.Components.Selection;

/// <summary>The dialog that asks before the selection is deleted.</summary>
public class _SelectionDeleteModal : PageModel
{
    public required long Version { get; init; }
    public required int Directories { get; init; }
    public required int Files { get; init; }
    public required int Redirects { get; init; }

    /// <summary>What is selected: "2 redirects, 2 directories and 1 file".</summary>
    public string What(SelectionTexts texts)
    {
        string directories = Directories == 1 ? texts.OneDirectory : texts.ManyDirectories.Replace("{count}", Directories.ToString());
        string files = Files == 1 ? texts.OneFile : texts.ManyFiles.Replace("{count}", Files.ToString());
        string redirects = Redirects == 1 ? texts.OneRedirect : texts.ManyRedirects.Replace("{count}", Redirects.ToString());
        if (Directories > 0 && Files > 0)
            return (Redirects == 0 ? texts.DirectoriesAndFiles : texts.RedirectsDirectoriesAndFiles.Replace("{redirects}", redirects))
                .Replace("{directories}", directories).Replace("{files}", files);
        string entries = Files == 0 ? directories : files;
        return Redirects == 0 ? entries
            : Directories + Files == 0 ? redirects
            : texts.RedirectsAndEntries.Replace("{redirects}", redirects).Replace("{entries}", entries);
    }

    /// <summary>That what is inside the directories is deleted too; nothing where none is selected.</summary>
    public string Inside(SelectionTexts texts)
        => Directories == 0 ? "" : Directories == 1 ? texts.InsideOneDirectory : texts.InsideManyDirectories;
}

/// <summary><c>?fragment=selection-delete</c>, for whoever has something selected.</summary>
public sealed class SelectionDeleteDialog(ISelectionService selections) : IEntryFragment
{
    public string Name => "selection-delete";

    public FragmentView? ViewFor(EntryRequest request)
    {
        if (SelectionHandler.UserIdOf(request.User) is not { } userId || selections.Get(userId) is not { IsEmpty: false } selection)
            return null;
        return new FragmentView("/Features/Components/Selection/_SelectionDeleteModal.cshtml", new _SelectionDeleteModal
        {
            Version = selection.Version,
            Directories = selection.DirectoryCount,
            Files = selection.Paths.Count - selection.DirectoryCount,
            Redirects = selection.Redirects.Count
        });
    }
}
