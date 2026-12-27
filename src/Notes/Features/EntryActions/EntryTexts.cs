namespace Notes.Features.EntryActions;

/// <summary>
/// What the server answers about an entry in general, whichever action was asked for: what isn't there, a request that makes no sense, what
/// no action may do. A site with texts of its own derives from this class and registers it in place of this one, as for
/// <see cref="Components.Toolbar.ToolbarTexts"/>. (Messages that say what the server did are for whoever reads them, so they are texts too.)
/// </summary>
public class EntryTexts
{
    public virtual string PathNotFound => "Path not found.";
    public virtual string DirectoryNotFound => "Directory not found.";
    public virtual string FileNotFound => "File not found.";

    /// <summary>A request that no page of the app makes (a missing or unknown parameter).</summary>
    public virtual string InvalidRequest => "Invalid request.";

    public virtual string MoreThanOneAction => "More than one action is given in the address.";
    public virtual string NothingToBeDone => "No valid action is given in the address.";
    public virtual string RepeatedParameter => "A parameter of the address is given more than once.";
    public virtual string NoReadAccessToDirectory => "No read access to this directory.";
    public virtual string RootCantBeDeleted => "Cannot delete the root directory.";
    public virtual string RootCantBeRenamed => "Cannot rename the root directory.";
    public virtual string NameTaken => "A file or directory with that name already exists.";

    /// <summary>
    /// What was asked for has to wait for something that works on the same entries, longer than a request waits: which operation that is, if
    /// the user may see it.
    /// </summary>
    public virtual string Busy(string? operation)
        => (operation is null ? "Another operation is working on this now." : $"This has to wait for another operation ({operation}).")
           + " Nothing was changed; try again once it is done.";

    /// <summary>An archived folder that had to be zipped first couldn't be (something in it is open on the server).</summary>
    public virtual string InUse => "Something in it is in use right now. Nothing was changed; try again.";
}
