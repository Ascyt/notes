namespace Notes.Features.Components.Loading;

/// <summary>
/// The texts of what is loaded after the page (<see cref="_LoadingExtra"/>). A site with texts of its own derives from this class and registers
/// it in place of this one, as for <see cref="Toolbar.ToolbarTexts"/>.
/// </summary>
public class LoadingTexts
{
    public virtual string Loading(string what) => $"Loading: {what}";

    /// <summary>In place of that, where it couldn't be fetched.</summary>
    public virtual string NotLoaded(string what) => $"Not loaded: {what}. The server couldn't be reached, or refused it.";
}
