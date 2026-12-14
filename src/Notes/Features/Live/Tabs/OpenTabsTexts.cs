namespace Notes.Features.Live.Tabs;

/// <summary>
/// The texts of the list of open tabs (<see cref="_OpenTabs"/>) and of a tab that was closed from another one. A site with texts of its own
/// derives from this class and registers it in place of this one, as for <see cref="Components.Toolbar.ToolbarTexts"/>.
/// </summary>
public class OpenTabsTexts
{
    /// <summary>The button in the navbar, and the title of the dialog.</summary>
    public virtual string Title => "Open tabs";

    public virtual string Close => "Close";

    /// <summary>The tab the dialog is open in.</summary>
    public virtual string ThisTab => "This tab";

    /// <summary>A tab that edits its entry live (auto-save on), next to the pencil.</summary>
    public virtual string Editing => "Editing";

    public virtual string Opened => "Opened {time}";
    public virtual string LastChange => "last change {time}";
    public virtual string NoChange => "no change yet";
    public virtual string ShowIp => "Click or hold Right Ctrl to show IP information";
    public virtual string Ip => "IP address: {ip}";
    public virtual string UnknownIp => "unknown";
    public virtual string CloseTab => "Close this tab";
    public virtual string CloseFailed => "The tab could not be closed.";
    public virtual string Admin => "admin";

    // Locking a user (admins, at the user's group; see Auth.Locking.LockedUsers)

    public virtual string Locked => "locked";
    public virtual string Lock => "Lock";
    public virtual string Unlock => "Unlock";
    public virtual string LockTitle => "Lock this user: they can still read everything, but not change anything";
    public virtual string UnlockTitle => "Unlock this user: they can change things again";
    public virtual string LockFailed => "That could not be done.";
    public virtual string NotKept => "This couldn't be saved in Keycloak: it only lasts until the app restarts.";

    // Who else has an entry open, next to it in the listing of its directory

    /// <summary>The tooltip of the names, with <c>{names}</c> where they go.</summary>
    public virtual string OpenBy => "Open by {names}";
    /// <summary>A user who edits it (or something in a folder) live, in the tooltip.</summary>
    public virtual string EditingName => "{name} (editing)";
    /// <summary>How many more users than the names shown, with <c>{count}</c>.</summary>
    public virtual string MoreUsers => "+{count}";

    // Who else has the entry of the page open, in a card at the bottom

    public virtual string AlsoHere => "Also here:";
    public virtual string EditingHere => "Editing here:";

    // Told to the user that was locked or unlocked, on their pages

    public virtual string YouWereLocked => "An admin locked your account: you can still read everything, but not change anything.";
    public virtual string YouWereUnlocked => "An admin unlocked your account: you can change things again.";
    public virtual string ReloadToSee => "Reload";

    // A tab that was closed from another one, over the whole page

    public virtual string ClosedByAnother => "Closed by another session";
    /// <summary>The title of the closed tab.</summary>
    public virtual string ClosedTitle => "(closed)";
    public virtual string Reload => "Reload";
}
