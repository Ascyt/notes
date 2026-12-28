using System.Collections.Concurrent;
using Notes.Features.Bridges;
using Notes.Features.Helpers;
using Notes.Features.Keywords;
using Notes.Features.Markdown.Titles;
using Notes.Features.OwnFiles;

namespace Notes.Features.Lists;

/// <summary>What the directories say about being lists, with the fields they have themselves or take from another list.</summary>
public sealed class ListDefinitionStore(WrittenDefinitions definitions, OwnFileStore files, IPathService paths, EntryLocations locations, ListTexts texts)
{
    /// <summary>The lists that take their fields from others, as they were worked out while the files had a version.</summary>
    private sealed record Known(long Version, ConcurrentDictionary<string, ListDefinitionState> States);

    private volatile Known _known = new(-1, []);

    public ListDefinitionState Get(string physicalDirectory)
    {
        long version = files.Version; // (before the files are looked at: a change in between makes it old at once)
        WrittenDefinitionState state = definitions.Get(physicalDirectory);
        if (state.Written is not { } written)
            return state.Errors.Count == 0 ? ListDefinitionState.Missing : new ListDefinitionState(null, state.Errors);
        if (written.Own is { } own)
            return new ListDefinitionState(own, []);

        Known known = _known;
        if (known.Version != version)
            _known = known = new Known(version, new(StringComparer.OrdinalIgnoreCase));
        if (known.States.TryGetValue(physicalDirectory, out ListDefinitionState? worked))
            return worked;
        Trail trail = Follow(physicalDirectory, written);
        worked = trail.Definition is { } definition ? new ListDefinitionState(definition, [])
            : new ListDefinitionState(null, [texts.FieldsNotFound(ListDefinitionReader.FieldsFromKey, written.FieldsFrom!)]);
        // (Where the app isn't told what becomes of the files, they are looked at each time)
        if (files.Knows(physicalDirectory) && trail.Directories.All(files.Knows))
            known.States[physicalDirectory] = worked;
        return worked;
    }

    /// <summary>The definition that counts for the file, or that would if it were there: only the Markdown files of a list are its items.</summary>
    public ListDefinition? ForItem(string physicalPath)
        => MarkdownTitles.IsMarkdown(physicalPath) && Path.GetDirectoryName(physicalPath) is { } directory ? Get(directory).Definition : null;

    /// <summary>What the file of the directory says itself, or null if it has none that is valid.</summary>
    public WrittenDefinition? WrittenIn(string physicalDirectory) => definitions.Get(physicalDirectory).Written;

    /// <summary>The definition that the directory would have with this file, or null if the fields can't be found.</summary>
    public ListDefinition? DefinitionWith(string physicalDirectory, WrittenDefinition written) => Follow(physicalDirectory, written).Definition;

    /// <summary>The directory that the file, which is or would be in the directory, names as the one of its fields; null if it isn't there.</summary>
    public string? SourceOf(string physicalDirectory, WrittenDefinition written)
        => written.FieldsFrom is { } from && KeywordSources.PathOf(from, locations.ToVirtualPath(physicalDirectory)) is { } path
            && paths.ToPhysicalPath(path) is { } source && Directory.Exists(source) ? source : null;

    /// <summary>The other lists (physical paths) that have the fields of this one, directly or through others.</summary>
    public IReadOnlyList<string> UsersOf(string physicalDirectory)
    {
        string used = locations.ToVirtualPath(physicalDirectory);
        // (By their virtual paths, as the index has an archived directory where its archive is, not where its items are now)
        return [.. files.Index.With(OwnFile.ListDefinition)
            .Where(directory => definitions.Get(directory).Written?.FieldsFrom is not null)
            .Select(locations.ToVirtualPath).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(paths.ToPhysicalPath).OfType<string>()
            .Where(directory => WrittenIn(directory) is { } written && !IsSame(locations.ToVirtualPath(directory), used)
                && Follow(directory, written) is { Definition: not null } trail && trail.Directories.Any(passed => IsSame(locations.ToVirtualPath(passed), used)))
            .Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The way from a list to its fields.</summary>
    /// <param name="Definition">Null if it leads nowhere, or in a circle.</param>
    /// <param name="Directories">The directories it goes through (physical), without the one it starts at.</param>
    private sealed record Trail(ListDefinition? Definition, IReadOnlyList<string> Directories);

    private Trail Follow(string physicalDirectory, WrittenDefinition written)
    {
        List<string> passed = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase) { locations.ToVirtualPath(physicalDirectory) };
        while (written.Own is null)
        {
            if (SourceOf(physicalDirectory, written) is not { } source)
                return new Trail(null, passed);
            passed.Add(source);
            if (!seen.Add(locations.ToVirtualPath(source)) || WrittenIn(source) is not { } next)
                return new Trail(null, passed);
            (physicalDirectory, written) = (source, next);
        }
        return new Trail(written.Own, passed);
    }

    private static bool IsSame(string virtualPath, string other) => string.Equals(virtualPath, other, StringComparison.OrdinalIgnoreCase);
}
