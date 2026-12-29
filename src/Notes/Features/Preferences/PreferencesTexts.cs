using Notes.Features.Preferences.Options;

namespace Notes.Features.Preferences;

/// <summary>
/// The texts of preferences: what is wrong with a user's preferences (<see cref="Users.UserPreferencesParser"/>), besides what is wrong with
/// their options (<see cref="OptionTexts"/>, which this class derives from). A site with texts of its own derives from this class and registers
/// it in place of this one.
/// </summary>
public class PreferencesTexts : OptionTexts
{
    /// <summary>The texts of the app itself, for what has none of the site's at hand.</summary>
    public static new PreferencesTexts Default { get; } = new();

    public override string NotAnObject(string where) => where == "" ? "The preferences must be an object." : base.NotAnObject(where);
    public override string Empty => "The preferences are empty.";
    public override string TooLong => "The preferences are too long.";
    public virtual string NotUtf8 => "The preferences aren't valid UTF-8. Nothing was saved.";

    // What is wrong with a user's preferences

    public virtual string NotAVersion(string where) => $"{where}: must be a version like \"1.0.0\" (major.minor.patch).";

    public virtual string VersionTooNew(string version, string current)
        => $"version: {version} is newer than the {current} that this app reads, so it can't be used.";

    public virtual string NotAProfileName(string where, int maxLength)
        => $"{where}: must be a text of at most {maxLength} characters, not only spaces, without control or invisible characters; or null.";

    public virtual string NotAColor(string where) => $"{where}: must be a color like \"#3b82f6\", or null.";

    public virtual string NotAPath(string where)
        => $"{where}: must be a path from the root, starting with \"/\", of names an entry can have (\"/work/plan.md\").";

    public virtual string PathTooLong(string where) => $"{where}: the path is too long.";
    public virtual string PathTwice(string where) => $"{where}: there is an entry for this path already (case is ignored).";
    public virtual string TooManyEntries(string where, int max) => $"{where}: has more than {max} entries.";

    /// <summary><c>inherit</c> inside an entry's options, where it is the entry's own.</summary>
    public virtual string InheritOfEntry(string where, string entryWhere) => $"{where}: is written next to options ({entryWhere}), not in them.";

    // While the user has disabled their preferences (docs/preferences/editing.md, Disabling preferences)

    /// <summary>In the navbar of every page, with <see cref="DisabledHint"/> as its tooltip.</summary>
    public virtual string Disabled => "Preferences disabled";
    public virtual string DisabledHint
        => "Preferences are disabled: apart from the theme, none of them count. They can be enabled on the account page.";

    /// <summary>Above an editor of preferences.</summary>
    public virtual string DisabledWhileEditing
        => "Preferences are disabled: apart from the theme, nothing set here has an effect until they are enabled on the account page.";

    // What the schema of all preferences says about each part of the preferences

    public virtual string SchemaPreferences => "Your preferences: your profile, and options for paths of the app.";
    public virtual string SchemaVersion => "The version of this format. It is kept up to date automatically.";
    public virtual string SchemaEnabled
        => "Whether your preferences count, also those saved in the browser. false: none of them but the theme. Without it: true.";
    public virtual string SchemaProfile => "About you, shown to others.";
    public virtual string SchemaDisplayName => "Shown to others in place of your user name, which stays in its tooltip. null: your user name.";
    public virtual string SchemaColor => "Marks your cursor and your name where others see you, like \"#3b82f6\". null: picked from your id.";
    public virtual string SchemaEntries => "Options for paths of the app, as in a configuration. A path need not exist.";
    public virtual string SchemaPath => "The path from the root, like \"/work/plan.md\". Case is ignored.";
    public virtual string SchemaEntryOptions => "The options for this path, and for what is in it.";

    /// <summary>The user's preferences file is there, but not valid (edited on the server by hand), so none of it counts.</summary>
    public virtual string SavedIsInvalid => "The saved preferences are not valid, so none of them count until they are fixed.";
}
