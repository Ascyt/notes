namespace Notes.Features.Helpers;

/// <summary>
/// Comparing paths on the disk the way the app does: in any case, full, and without a separator at the end. (Whether an entry is inside another
/// one is for <see cref="Bridges.EntryLocations.IsSameOrInside"/>, as a bridge isn't inside its directory on disk.)
/// </summary>
public static class PhysicalPaths
{
    public static string Normalize(string path)
        => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    public static bool IsSame(string a, string b)
        => string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the path is somewhere below the other one.</summary>
    public static bool IsInside(string inner, string outer)
        => Normalize(inner).StartsWith(Normalize(outer) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public static bool IsSameOrInside(string inner, string outer)
        => IsSame(inner, outer) || IsInside(inner, outer);
}
