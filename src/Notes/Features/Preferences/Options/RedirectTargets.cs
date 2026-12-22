using System.Text;
using Notes.Features.Helpers;

namespace Notes.Features.Preferences.Options;

/// <summary>What a redirect's target is (docs/preferences/redirects.md, Short names and targets).</summary>
public enum RedirectTargetKind
{
    /// <summary>A path from the root: <c>/catPictures/2026</c>.</summary>
    FromRoot,

    /// <summary>A path from the directory the short name is in: <c>longB</c>, <c>../other</c>.</summary>
    FromDirectory,

    /// <summary>An address of another site: <c>http</c>, <c>https</c> or <c>mailto</c>.</summary>
    OtherSite
}

/// <summary>Checks the short names and targets of redirects.</summary>
public static class RedirectTargets
{
    /// <summary>The longest address of another site, in characters.</summary>
    public const int MaxExternalLength = 2048;

    /// <summary>The longest query after a path of the app, in characters, with its "?".</summary>
    public const int MaxQueryLength = 2048;

    /// <summary>The most redirects one block may have.</summary>
    public const int MaxPerBlock = 1000;

    private static readonly string[] ExternalSchemes = ["http://", "https://", "mailto:"];

    /// <summary>Whether the short name is one: a name a new entry may have.</summary>
    public static bool IsShortName(string shortName) => NewNames.Check(shortName, out _) is null;

    /// <summary>
    /// What the target is, or null if it isn't one. A path is checked name by name (each one that could be looked up, <c>..</c> only in a path from
    /// the directory), and against <paramref name="maxPathBytes"/> where it is given. A query after it only has to be one: what it asks for is
    /// up to the address it leads to.
    /// </summary>
    public static RedirectTargetKind? KindOf(string target, int? maxPathBytes = null)
    {
        if (ExternalSchemes.Any(scheme => target.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)))
            return IsExternal(target) ? RedirectTargetKind.OtherSite : null;

        (target, string query) = Split(target);
        if (query.Length > MaxQueryLength || query.Contains('#') || HasSpacesOrInvisible(query))
            return null;
        bool fromRoot = target.StartsWith('/');
        if (maxPathBytes is { } max && Encoding.UTF8.GetByteCount(target) > max)
            return null;
        // The root itself
        if (target == "/")
            return RedirectTargetKind.FromRoot;

        string[] names = (fromRoot ? target[1..] : target).Split('/');
        foreach (string name in names)
            if (!(PathService.IsValid(name) || (!fromRoot && name == "..")))
                return null;
        return fromRoot ? RedirectTargetKind.FromRoot : RedirectTargetKind.FromDirectory;
    }

    /// <summary>The path of a target in the app, and its query from the "?" on ("" where it has none).</summary>
    private static (string Path, string Query) Split(string target)
        => target.IndexOf('?') is var start and >= 0 ? (target[..start], target[start..]) : (target, "");

    /// <summary>The query of a target in the app, from the "?" on, or "" where it has none.</summary>
    public static string QueryOf(string target) => Split(target).Query;

    /// <summary>
    /// The names of the path of the app that a target (a path, as <see cref="KindOf"/> took it) leads to from the directory with the
    /// short name (its names; empty for the root), or null where it goes above the root.
    /// </summary>
    public static List<string>? PathOf(string target, IEnumerable<string> directoryNames)
    {
        List<string> names = target.StartsWith('/') ? [] : [.. directoryNames];
        foreach (string part in Split(target).Path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part != "..")
                names.Add(part);
            else if (names.Count == 0)
                return null;
            else
                names.RemoveAt(names.Count - 1);
        }

        return names;
    }

    /// <summary>
    /// An address of another site: short enough, without spaces or control characters, and one <see cref="Uri"/> reads as an absolute address
    /// of its scheme (so <c>javascript:</c> and the like are never one).
    /// </summary>
    private static bool IsExternal(string target)
        => target.Length <= MaxExternalLength
           && !HasSpacesOrInvisible(target)
           && Uri.TryCreate(target, UriKind.Absolute, out Uri? uri)
           && uri.Scheme is "http" or "https" or "mailto"
           && (uri.Scheme == "mailto" || uri.Host.Length > 0);

    private static bool HasSpacesOrInvisible(string text)
        => text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || NewNames.IsInvisibleOrControl(c));
}
