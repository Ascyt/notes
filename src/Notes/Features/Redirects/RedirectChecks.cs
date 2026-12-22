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
        string[] directoryNames = virtualDirectory.Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach ((string shortName, Redirect? redirect) in block.Redirects)
        {
            if (redirect is null)
                continue;
            string at = StrictJson.Join(StrictJson.Join(where, OptionSettings.Redirects), shortName);

            // The entry would never be reached by its address any more
            if (paths.ToPhysicalPath(virtualDirectory == "" ? shortName : virtualDirectory + "/" + shortName) is not null)
                problems.Add(texts.ShortNameNamesEntry(at));

            // (Another site's address leads nowhere in the app)
            if (RedirectTargets.KindOf(redirect.To) is RedirectTargetKind.OtherSite)
                continue;
            if (RedirectTargets.PathOf(redirect.To, directoryNames) is not { } target)
                problems.Add(texts.TargetAboveRoot(at));
            else if (target.Count > 0 && app.TakesPath(target[0]))
                problems.Add(texts.TargetIsAppAddress(at));
        }

        return problems;
    }
}
