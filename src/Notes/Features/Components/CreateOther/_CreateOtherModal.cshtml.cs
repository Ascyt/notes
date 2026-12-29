using Notes.Features.Auth;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.HistoryViewing.Requests;
using Notes.Features.Lists;
using Notes.Features.Preferences.Resolution;

namespace Notes.Features.Components.CreateOther;

/// <summary>
/// The dialog of <b>Create other...</b> (docs/usage/organizing.md, Creating something else): the choice, and the fields of each, all of it from the
/// start.
/// </summary>
public sealed record _CreateOtherModal
{
    /// <summary>The script that opens it, by its path in the library (see <see cref="Assets.ComponentAssets"/>).</summary>
    public const string Script = "Features/Components/CreateOther/_CreateOtherModal.js";

    /// <summary>Whether a redirect can be made for everyone, and a list with any fields.</summary>
    public required bool CanChangeConfiguration { get; init; }

    /// <summary>Why no redirect can be made for the user alone, or null if one can.</summary>
    public required string? OnlyForMeDeniedReason { get; init; }

    /// <summary>Whether the new directory can take the fields of the list that it is in.</summary>
    public required bool IsInList { get; init; }

    /// <summary>Why no list can be made, or null if one can.</summary>
    public required string? ListDeniedReason { get; init; }
}

/// <summary><c>?fragment=create-other</c>, of a directory as it is now, for whoever is logged in.</summary>
public sealed class CreateOtherDialog(AccessTree tree, ListDefinitionStore lists, EntryOptions options, CreateOtherTexts texts) : IEntryFragment
{
    public string Name => "create-other";

    public FragmentView? ViewFor(EntryRequest request)
    {
        if (UserClaims.IdOf(request.User) is null || EarlierStateParameter.IsIn(request.Request.Query)
            || !Directory.Exists(request.PhysicalPath) || !tree.CanOpen(request.User, request.PhysicalPath))
            return null;

        bool canChangeConfiguration = tree.GetConfigAccess(request.User, request.PhysicalPath) == ConfigAccess.ReadAndWrite;
        bool isInList = lists.Get(request.PhysicalPath).Definition is not null;
        return new FragmentView("/Features/Components/CreateOther/_CreateOtherModal.cshtml", new _CreateOtherModal
        {
            CanChangeConfiguration = canChangeConfiguration,
            OnlyForMeDeniedReason = options.WhyNotSavedForUser(request.User),
            IsInList = isInList,
            ListDeniedReason = tree.CreateDeniedReason(request.User, request.PhysicalPath)
                               ?? (canChangeConfiguration || isInList ? null : texts.CantDefineList)
        });
    }
}
