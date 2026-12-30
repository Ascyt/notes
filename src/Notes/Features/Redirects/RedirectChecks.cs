using Notes.Features.Addresses;
using Notes.Features.Helpers;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Redirects;

/// <summary>
/// What saving redirects checks beyond their form, which needs to know where they are (docs/preferences/redirects.md): a short name may not be the
/// name of an entry in the directory, and a target may not lead above the root or to the app's own addresses.
/// </summary>
public sealed class RedirectChecks(IPathService paths, AppAddresses app, OptionTexts texts)
{
    /// <summary>What is wrong with the redirects of the block, set for the directory at the virtual path ("" for the root; need not exist).</summary>
    /// <param name="where">Where the block is, for the messages (<c>options</c>, <c>forcedOptions</c>, "" for a block alone).</param>
    public IReadOnlyList<string> ProblemsOf(OptionsBlock block, string virtualDirectory, string where)
    {
        List<string> problems = [];
        foreach ((string shortName, Redirect? redirect) in block.Redirects)
        {
            if (redirect is null)
                continue;
            string at = StrictJson.Join(StrictJson.Join(where, OptionSettings.Redirects), shortName);
            problems.AddRange(new[] { ProblemOfShortName(shortName, virtualDirectory, at), ProblemOfTarget(redirect.To, virtualDirectory, at) }
                .OfType<string>());
        }

        return problems;
    }

    /// <summary>What is wrong with the short name in the directory (as for <see cref="ProblemsOf"/>), or null.</summary>
    /// <param name="where">What the message calls it.</param>
    public string? ProblemOfShortName(string shortName, string virtualDirectory, string where)
        // The entry would never be reached by its address any more
        => paths.ToPhysicalPath(virtualDirectory == "" ? shortName : virtualDirectory + "/" + shortName) is not null
            ? ShortNameNamesEntry(where) : null;

    /// <summary>What is said of a short name that is the name of an entry.</summary>
    public string ShortNameNamesEntry(string where) => texts.ShortNameNamesEntry(where);

    /// <summary>What is wrong with a target (one that <see cref="RedirectTargets.KindOf"/> takes) in the directory, or null.</summary>
    /// <param name="where">What the message calls it.</param>
    public string? ProblemOfTarget(string target, string virtualDirectory, string where)
    {
        // (Another site's address leads nowhere in the app)
        if (RedirectTargets.KindOf(target) is RedirectTargetKind.OtherSite)
            return null;
        if (RedirectTargets.PathOf(target, virtualDirectory.Split('/', StringSplitOptions.RemoveEmptyEntries)) is not { } names)
            return texts.TargetAboveRoot(where);
        return names.Count > 0 && app.TakesPath(names[0]) ? texts.TargetIsAppAddress(where) : null;
    }
}
