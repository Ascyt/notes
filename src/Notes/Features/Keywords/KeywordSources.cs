using System.Security.Claims;
using System.Text;
using Notes.Features.Auth;
using Notes.Features.Configuration;
using Notes.Features.Helpers;

namespace Notes.Features.Keywords;

/// <summary>The directories that <c>useKeywordsFrom</c> lists: how they are written, and what saving them checks.</summary>
public sealed class KeywordSources(IPathService paths, AccessTree tree, ConfigTexts texts)
{
    /// <summary>
    /// Whether the text is a path as they are written: from the root, or from the directory of the configuration. Whether it leads anywhere is
    /// another question (<see cref="PathOf"/>).
    /// </summary>
    internal static bool IsPath(string path, int? maxBytes = null)
    {
        if (path == "" || (maxBytes is { } max && Encoding.UTF8.GetByteCount(path) > max))
            return false;
        bool isFromRoot = path.StartsWith('/');
        return path == "/" || (isFromRoot ? path[1..] : path).Split('/').All(name => (!isFromRoot && name is "." or "..") || PathService.IsValid(name));
    }

    /// <summary>The virtual path a path as they are written leads to, from a directory ("" is the root for both); null above the root.</summary>
    internal static string? PathOf(string path, string virtualDirectory)
    {
        List<string> names = path.StartsWith('/') ? [] : [.. virtualDirectory.Split('/', StringSplitOptions.RemoveEmptyEntries)];
        foreach (string name in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (name == ".")
                continue;
            if (name != "..")
                names.Add(name);
            else if (names.Count == 0)
                return null;
            else
                names.RemoveAt(names.Count - 1);
        }
        return string.Join('/', names);
    }

    /// <summary>
    /// What is wrong with the directories that the user adds to the list of a directory (its virtual path): each has to be one they may open, and
    /// one that isn't there is answered the same. Those that were in the list before aren't looked at.
    /// </summary>
    public IReadOnlyList<string> ProblemsOf(ClaimsPrincipal user, string virtualDirectory, DirectoryKeywords sent, DirectoryKeywords? before)
    {
        HashSet<string> known = [.. (before?.UseFrom ?? []).Select(source => source.Path)];
        List<string> problems = [];
        foreach ((int index, KeywordSource source) in (sent.UseFrom ?? []).Index())
        {
            if (known.Contains(source.Path) || PathOf(source.Path, virtualDirectory) is { } path && MayUse(user, path, virtualDirectory))
                continue;
            problems.Add(texts.KeywordSourceNotFound($"{KeywordsParser.UseFromKey}[{index}].{KeywordsParser.PathKey}", source.Path));
        }
        return problems;
    }

    // (The directory itself is there, and whoever changes its configuration may open it)
    private bool MayUse(ClaimsPrincipal user, string virtualPath, string virtualDirectory)
        => string.Equals(virtualPath, virtualDirectory, StringComparison.OrdinalIgnoreCase)
            || (paths.FindEntries([virtualPath])[0] is DirectoryInfo directory && tree.CanOpen(user, directory));
}
