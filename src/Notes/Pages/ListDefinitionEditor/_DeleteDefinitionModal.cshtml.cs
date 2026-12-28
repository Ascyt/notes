using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Auth;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.Lists;

namespace Notes.Pages.ListDefinitionEditor;

/// <summary>The dialog that asks before the definition of a list is deleted.</summary>
public class _DeleteDefinitionModal : PageModel
{
    /// <summary>The other lists with its fields (virtual paths) that the user may open.</summary>
    public required IReadOnlyList<string> UsedBy { get; init; }
}

/// <summary><c>?fragment=delete-list-definition</c>, for whoever may delete it.</summary>
public sealed class DeleteDefinitionDialog(ListDefinitionHandler handler) : IEntryFragment
{
    public string Name => "delete-list-definition";

    public FragmentView? ViewFor(EntryRequest request)
        => handler.AccessOf(request.User, request.PhysicalPath) == ConfigAccess.ReadAndWrite
            ? new FragmentView("/Pages/ListDefinitionEditor/_DeleteDefinitionModal.cshtml", new _DeleteDefinitionModal
            {
                UsedBy = handler.UsersKnownTo(request.User, request.PhysicalPath)
            })
            : null;
}
