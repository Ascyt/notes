namespace Notes.Features.Components.Loading;

/// <summary>
/// The texts of what is loaded after the page (<see cref="_LoadingExtra"/>). A site with texts of its own derives from this class and registers
/// it in place of this one, as for <see cref="Toolbar.ToolbarTexts"/>.
/// </summary>
public class LoadingTexts
{
    public virtual string Loading(string what) => $"Loading: {what}";
}
