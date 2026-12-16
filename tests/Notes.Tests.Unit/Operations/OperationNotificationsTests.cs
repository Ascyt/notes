using Notes.Features.Operations;

namespace Notes.Tests.Unit.Operations;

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

    private static string Ended(OperationEnd end, bool isForAdmin = false)
        => new OperationTexts().Ended("Zipping /a", end, isCancelledByReader: false, isForAdmin);

    [Fact]
    public void A_toast_says_what_came_of_it()
    {
        Assert.Equal("Zipping /a: done, 2 KiB to 512 B", Ended(new OperationEnd(OperationOutcome.Done) { BytesBefore = 2048, BytesAfter = 512 }));
        Assert.Equal("Zipping /a: done, 2 KiB", Ended(new OperationEnd(OperationOutcome.Done) { BytesAfter = 2048 }));
        Assert.Equal("Zipping /a: done, 3 entries", Ended(new OperationEnd(OperationOutcome.Done) { Entries = 3 }));
        Assert.Equal("Zipping /a: done", Ended(new OperationEnd(OperationOutcome.Done)));
        Assert.Equal("Zipping 3 directories: 1 done, 1 stopped, 1 failed", new OperationTexts().ManyEnded("Zipping 3 directories",
            [new(OperationOutcome.Failed), new(OperationOutcome.Done), new(OperationOutcome.Stopped)]));
    }

    [Fact]
    public void Why_it_failed_is_told_to_admins_where_it_is_about_the_server()
    {
        OperationEnd noSpace = new(OperationOutcome.Failed, OperationReason.NoSpace);
        Assert.Equal("Zipping /a: failed", Ended(noSpace));
        Assert.Equal("Zipping /a: failed, as there is no space left on the disk", Ended(noSpace, isForAdmin: true));
        Assert.Equal("Zipping /a: failed. The log says why.", Ended(new OperationEnd(OperationOutcome.Failed), isForAdmin: true));
        // Told where it was asked for, and not in the log
        Assert.Equal("Zipping /a: failed", Ended(new OperationEnd(OperationOutcome.Failed, OperationReason.ToldElsewhere), isForAdmin: true));
        Assert.Equal("Zipping /a: failed, as something in it is in use", Ended(new OperationEnd(OperationOutcome.Failed, OperationReason.InUse)));
    }

    [Fact]
    public void A_full_disk_and_a_file_in_use_are_known_by_the_systems_error()
    {
        (int full, int? inUse) = OperatingSystem.IsWindows() ? (unchecked((int)0x80070070), unchecked((int)0x80070020)) : (28, (int?)null);
        Assert.Equal(OperationReason.NoSpace, OperationEnd.ReasonOf(new IOException("", full)));
        if (inUse is { } code)
            Assert.Equal(OperationReason.InUse, OperationEnd.ReasonOf(new IOException("", code)));
        Assert.Equal(OperationReason.Unknown, OperationEnd.ReasonOf(new IOException("")));
    }
}
