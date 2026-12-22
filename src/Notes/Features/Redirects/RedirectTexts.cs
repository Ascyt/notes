namespace Notes.Features.Redirects;

/// <summary>
/// The texts of redirects (docs/preferences/redirects.md). A site with texts of its own derives from this class and registers it in place of
/// this one, as for <see cref="Components.Toolbar.ToolbarTexts"/>.
/// </summary>
public class RedirectTexts
{
    /// <summary>The message of a page that a redirect led to, with the address that was opened.</summary>
    public virtual string RedirectedFrom(string address) => $"Redirected from {address}";

    /// <summary>The tooltip of a listed redirect, with its target.</summary>
    public virtual string LeadsTo(string target) => $"Leads to {target}";

    /// <summary>The tooltip of a listed redirect that is shown by its title: with its short name too.</summary>
    public virtual string ShortNameLeadsTo(string shortName, string target) => $"{shortName} leads to {target}";
}
