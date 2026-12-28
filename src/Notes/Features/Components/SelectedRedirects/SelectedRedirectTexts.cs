namespace Notes.Features.Components.SelectedRedirects;

/// <summary>
/// What the server says about selected redirects. A site with texts of its own derives from this class and registers it in place of this one, as
/// for <see cref="Toolbar.ToolbarTexts"/>.
/// </summary>
public class SelectedRedirectTexts
{
    /// <summary>Why redirects can't be pinned, moved or deleted. Also what the disabled buttons say.</summary>
    public virtual string Forced => "The configuration doesn't let some of the selected redirects be changed here.";
    public virtual string CantChange => "Insufficient permissions to change some of the selected redirects, which are there for everyone.";

    public virtual string CantAddForEveryone => "Insufficient permissions to add redirects for everyone to this directory.";
    public virtual string Gone(string shortName) => $"The redirect '{shortName}' was changed or removed in the meantime. Nothing was done.";
    public virtual string NameTaken(string shortName) => $"'{shortName}' already exists in this directory.";
    public virtual string TargetTooLong(string shortName) => $"The target of the redirect '{shortName}' would be too long in this directory.";
    public virtual string TooMany(int max) => $"This directory would have more than {max} redirects.";
    public virtual string ConfigurationInvalid => "The configuration of one of the directories is not valid. It has to be fixed first. Nothing was done.";
}
