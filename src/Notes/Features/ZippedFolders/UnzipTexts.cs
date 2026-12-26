namespace Notes.Features.ZippedFolders;

/// <summary>
/// The texts of unzipping an archived folder: the page that waits for it (<see cref="_Unzipping"/>), the script that waits for it where a
/// request of a page needs it, what the server answers (<see cref="ArchiveGate"/>), and the archive button. A site with texts of its own
/// derives from this class and registers it in place of this one. The script's texts are properties, with what changes in braces.
/// </summary>
public class UnzipTexts
{
    public virtual string Unzipping => "Unzipping '{entry}'…";

    /// <summary>The icon after the name of an archived folder that is zipped now (in the listing and the breadcrumb).</summary>
    public virtual string Zipped => "Kept as an archive: zipped now, unzipped when it is opened";

    /// <summary>The icon after the name of an archived folder that is unzipped now.</summary>
    public virtual string Unzipped => "Kept as an archive: unzipped now, zipped again once it isn't used for a while";

    /// <summary>The shield after the name of an encrypted archived folder that is zipped now (in place of the zipper).</summary>
    public virtual string EncryptedZipped => "Kept as an encrypted archive: zipped now, unzipped with its password when it is opened";

    /// <summary>The shield after the name of an encrypted archived folder that is unzipped now.</summary>
    public virtual string EncryptedUnzipped => "Kept as an encrypted archive: unzipped now, zipped and encrypted again once it isn't used for a while";

    /// <summary>The bar after the name of an archived folder that is being zipped now (in the listing).</summary>
    public virtual string ZippingNow => "Being zipped: opening it stops that";

    /// <summary>Over the listing of a directory whose directories are encrypted, but which holds files itself.</summary>
    public virtual string FilesNotEncrypted
        => "The files directly in this directory aren't encrypted, only the directories in it are. Files in a directory of their own are encrypted.";

    /// <summary>The archive button of the navbar (<see cref="ZipHandler"/>).</summary>
    public virtual string ZipAll => "Zip the archived folders that are unzipped now";


    /// <summary>
    /// The page of a zipped archived folder for someone who isn't logged in, with <c>{login}</c> where the link to the login goes
    /// (<see cref="LoginLink"/>).
    /// </summary>
    public virtual string NeedsLogin => "'{entry}' is kept as an archive and zipped right now. It can be opened after {login}.";

    public virtual string LoginLink => "logging in";

    /// <summary>Why its breadcrumb can't rename it there.</summary>
    public virtual string NeedsLoginShort => "Login required";

    /// <summary>The server's, for anything but its page, for someone who isn't logged in.</summary>
    public virtual string LoginRequired => "Login required to open '{entry}', which is zipped right now.";

    /// <summary>The server's, where someone who isn't logged in asks to zip.</summary>
    public virtual string ZipLoginRequired => "Login required to zip archived directories.";

    public virtual string Failed => "Unzipping failed. Try again; if it keeps failing, the archive may be damaged.";
    public virtual string Cancelled => "Unzipping was cancelled.";
    public virtual string ConnectionLost => "Connection lost while unzipping.";

    /// <summary>Where the server says nothing about why.</summary>
    public virtual string FailedWithStatus => "Unzipping failed ({status}).";

    /// <summary>The server's, where an entry that isn't an archived folder is to be zipped.</summary>
    public virtual string NotArchived => "This is not an archived directory.";
}
