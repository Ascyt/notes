using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.ZippedFolders;

namespace Notes.Features.Lists;

/// <summary>Which other lists have the fields of one (docs/administration/lists.md, The fields of another list).</summary>
public sealed class SharedDefinitions(ListDefinitionStore definitions, ArchivedFolders archives, AccessTree tree, EntryLocations locations)
{
    /// <summary>The list and the others (physical paths) whose items can follow a change of its definition: not those that are zipped.</summary>
    public IReadOnlyList<string> ListsToChangeWith(string physicalDirectory)
        => [physicalDirectory, .. definitions.UsersOf(physicalDirectory).Where(list => !archives.IsZipped(list))];

    /// <summary>The other lists that the user may open (virtual paths), and which of them are zipped.</summary>
    public IReadOnlyList<(string VirtualPath, bool IsZipped)> UsersKnownTo(ClaimsPrincipal user, string physicalDirectory)
        => [.. definitions.UsersOf(physicalDirectory).Where(list => tree.CanOpen(user, list))
            .Select(list => (locations.ToVirtualPath(list), archives.IsZipped(list)))];
}
