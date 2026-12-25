using Notes.Features.Configuration;
using Notes.Features.Markdown.Titles;
using Notes.Features.OwnFiles;

namespace Notes.Features.Lists;

/// <summary>What the directories say about being lists.</summary>
public sealed class ListDefinitionStore(OwnFileStore files, ListDefinitionReader reader, ListTexts texts, ILogger<ListDefinitionStore> logger)
    : OwnFileStates<ListDefinitionState>(files, OwnFile.ListDefinition, logger)
{
    protected override ListDefinitionState Missing => ListDefinitionState.Missing;

    protected override ListDefinitionState Unreadable => new(null, [texts.CantBeRead]);

    /// <summary>The definition that counts for the file, or that would if it were there: only the Markdown files of a list are its items.</summary>
    public ListDefinition? ForItem(string physicalPath)
        => MarkdownTitles.IsMarkdown(physicalPath) && Path.GetDirectoryName(physicalPath) is { } directory ? Get(directory).Definition : null;

    protected override ListDefinitionState Parse(string text, string path)
    {
        ParseResult<ListDefinition> read = reader.Read(text);
        if (!read.IsValid)
            logger.LogWarning("{path} is invalid, so its directory is shown as an ordinary one:\n{errors}", path, string.Join('\n', read.Errors));
        return new ListDefinitionState(read.Value, read.Errors);
    }
}
