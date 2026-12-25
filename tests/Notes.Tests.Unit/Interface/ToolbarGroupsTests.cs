using Notes.Features.Components.Toolbar;

namespace Notes.Tests.Unit.Interface;

/// <summary>How the toolbar puts its buttons into groups (<see cref="_Toolbar.Groups"/>).</summary>
public sealed class ToolbarGroupsTests
{
    [Fact]
    public void Buttons_next_to_each_other_of_the_same_group_are_together_and_keep_their_order()
    {
        ToolbarButtons buttons = new(new ToolbarTexts());
        _Toolbar toolbar = new()
        {
            Buttons = [buttons.Save(), buttons.ZoomIn(), buttons.Preferences(isInUse: false), buttons.Commits(), buttons.History(), buttons.Download(isFile: true), buttons.Edit()]
        };

        Assert.Equal(["save-button zoom-in-button", "preferences-button", "commits-button history-button", "download-button", "edit-button"],
            toolbar.Groups.Select(group => string.Join(' ', group.Select(button => button.Id))));
        Assert.Empty(new _Toolbar().Groups);
    }
}
