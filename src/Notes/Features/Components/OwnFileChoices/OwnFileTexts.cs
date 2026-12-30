using Notes.Features.OwnFiles;

namespace Notes.Features.Components.OwnFileChoices;

/// <summary>
/// The texts of what archives say about their directories (the app's own files in them): the boxes for it in the dialogs of an upload and of a
/// download, and why some of it can't come in. A site with texts of its own derives from this class and registers it in place of this one, as
/// for <see cref="Toolbar.ToolbarTexts"/>.
/// </summary>
public class OwnFileTexts
{
    /// <summary>The name of the box for that kind of file.</summary>
    public virtual string NameOf(OwnFile file)
        => file == OwnFile.Permissions ? "Permissions"
            : file == OwnFile.Keywords ? "Keywords"
            : file == OwnFile.ListDefinition ? "Definitions of lists"
            : "Configurations";

    // The dialog of an upload
    public virtual string InUpload => "Also bring in what the archives say about their directories";

    /// <summary>What to know before ticking the box of the kind, or null.</summary>
    public virtual string? InUploadHintOf(OwnFile file)
        => file == OwnFile.Configuration ? "They hold passwords, options and redirects: only tick this for archives you trust."
            : file == OwnFile.Permissions ? "They decide who may do what: only tick this for archives you trust."
            : null;

    // The dialog of a download
    public virtual string InDownload => "Also put in what is set for the directories";

    /// <summary>Where directories in the download are zipped now, whose files aren't known.</summary>
    public virtual string InDownloadMaybe => "What there is in the directories that are zipped now is only known once they are unzipped.";

    /// <summary>For everyone but admins, whether there is any or not.</summary>
    public virtual string InDownloadLeftOut
        => "Keywords and configurations that you may not open are left out, if there are any. Permissions are for admins only.";

    // Why a kind can't be brought in
    public virtual string PermissionsAreForAdmins => "Only admins can bring in permissions.";
    public virtual string MayNotChangeKeywords => "You may not change the keywords of this directory.";
    public virtual string MayNotChangeConfiguration => "You may not change the configuration of this directory.";

    /// <summary>The answer to an upload that is to bring in what the user may not.</summary>
    public virtual string MayNotComeIn(string why, string fileName) => $"{why} Untick '{fileName}' to upload the archive without it.";

    // What is wrong with one in an archive

    /// <summary>A file (its path in the archive) that decides who may do what isn't valid, so nothing is unzipped.</summary>
    public virtual string NotValid(string path, string errors)
        => $"'{path}' in the archive can't come in as it is, so nothing was unzipped. Correct it, or upload the archive without such files.\n{errors}";

    /// <summary>A file that was left out, as it isn't valid.</summary>
    public virtual string LeftOutNotValid(string path, string errors) => $"'{path}' was left out, as it isn't valid: {errors}";

    /// <summary>The definition of a list that was left out: one answer for a list that isn't there and one the user can't open.</summary>
    public virtual string LeftOutWithoutList(string path, string fieldsFrom)
        => $"'{path}' was left out: there is no list to take its fields from at '{fieldsFrom}', or you can't open it.";

    /// <summary>A configuration from before permissions and keywords had files of their own, which weren't chosen.</summary>
    public virtual string LeftOutOfOldConfiguration(string path, string kind) => $"The {kind.ToLowerInvariant()} in '{path}', which is of an older version, were left out.";

    /// <summary>After the first few of the messages above.</summary>
    public virtual string AndMore(int count) => $"… and {count} more.";

    public virtual string TooLong(string maxSize) => $"It is larger than {maxSize}.";
    public virtual string NotText => "It isn't text in UTF-8.";
}
