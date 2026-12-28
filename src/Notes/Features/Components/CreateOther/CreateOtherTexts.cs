using Notes.Features.Components.Create;

namespace Notes.Features.Components.CreateOther;

/// <summary>
/// The texts of <b>Create other...</b> (<see cref="_CreateOtherModal"/>), and of creating a redirect and a list. A site with texts of its own
/// derives from this class and registers it in place of this one, as for <see cref="Toolbar.ToolbarTexts"/>.
/// </summary>
public class CreateOtherTexts
{
    public virtual string CreateOther => "Create other...";
    public virtual string Cancel => "Cancel";
    public virtual string Back => "Back";
    public virtual string Create => "Create";

    // A redirect

    public virtual string RedirectTo => "Redirect to...";
    public virtual string Target => "Path or address";
    public virtual string TargetHelp => "From the root (/a/b), from this directory (b, ../c), or an address (https://…)";
    public virtual string ShortName => "Name";
    public virtual string OnlyForMe => "Only for me";

    /// <summary>Beside the ticked box, which can't be unticked. Also the server's answer to a redirect for everyone.</summary>
    public virtual string OnlyForMeReason => "Insufficient permissions to change the configuration of this directory, which has the redirects for everyone.";

    public virtual string RedirectCreated => "Redirect created: {name}";

    /// <summary>The server's, where the short name leads somewhere already.</summary>
    public virtual string ShortNameTaken(string name) => $"'{name}' is a redirect in this directory already.";

    public virtual string LoginRequired => "Login required to create a redirect.";

    /// <summary>The server's, where the configuration that the redirect would go into can't be read.</summary>
    public virtual string ConfigurationInvalid => "The configuration of this directory is not valid. It has to be fixed first.";

    // A list

    public virtual string List => "List...";
    public virtual string FieldsFrom => "Take the fields from";
    public virtual string FieldsFromHelp => "The path of another list, from the root (/a/b) or from the new directory (..). Empty: its definition opens, to write the fields.";

    /// <summary>In a list, for whoever can only make one with the same fields.</summary>
    public virtual string OnlyFieldsFromAbove => "The fields of this list. Insufficient permissions to define others.";

    /// <summary>Why there can be no list at all. Also the server's answer.</summary>
    public virtual string CantDefineList => "Insufficient permissions to define a list here.";

    /// <summary>In place of what the server says, where it says nothing. As when something is created with the plus (<see cref="CreateTexts"/>).</summary>
    public virtual string CreateFailed => "Failed to create it ({status}).";
}
