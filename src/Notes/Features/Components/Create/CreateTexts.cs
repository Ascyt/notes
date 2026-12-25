namespace Notes.Features.Components.Create;

/// <summary>
/// The texts of the button that creates a file or directory (<see cref="_CreateButton"/>), and of creating by an address. A site with texts of its own derives from this
/// class and registers it in place of this one, as for <see cref="Toolbar.ToolbarTexts"/>.
/// </summary>
public class CreateTexts
{
    public virtual string Create(bool isFile) => isFile ? "Create file" : "Create directory";

    /// <summary>In a list, whose files are its items.</summary>
    public virtual string CreateItem => "Create item";

    /// <summary>What covers the page while its address has something created (<see cref="_CreateByAddress"/>).</summary>
    public virtual string Creating => "Creating…";

    /// <summary>Where the server says nothing about why.</summary>
    public virtual string CreateFailed => "Failed to create it ({status}).";

    /// <summary>The server's, where the user may not add entries to the directory.</summary>
    public virtual string CantCreateHere(bool isFile)
        => isFile ? "Insufficient permissions to create a file here." : "Insufficient permissions to create a directory here.";
}
