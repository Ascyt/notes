using Notes.Features.Operations;

namespace Notes.Tests.Unit;

/// <summary>Which pages are told that an operation began or ended: those at, inside or above where it runs.</summary>
public sealed class OperationNotificationsTests
{
    [Theory]
    // At it
    [InlineData("docs/arch", "docs/arch", true)]
    [InlineData("Docs/Arch", "docs/arch", true)]
    // The page is inside it (the folder it is in is zipped, moved, deleted)
    [InlineData("docs/arch/note.md", "docs/arch", true)]
    // It is inside the page's folder
    [InlineData("docs", "docs/arch", true)]
    [InlineData("", "docs/arch", true)]
    [InlineData("docs/arch", "", true)]
    // Elsewhere, also a name that only starts the same
    [InlineData("team", "docs/arch", false)]
    [InlineData("docs/archive", "docs/arch", false)]
    [InlineData("docs/arch", "docs/archive", false)]
    public void A_page_is_told_of_one_at_inside_or_above_its_entry(string entry, string operationPath, bool told)
        => Assert.Equal(told, OperationNotifications.IsAtInsideOrAbove(entry, operationPath));
}
