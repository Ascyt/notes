using Notes.Features.Configuration;
using Notes.Features.OwnFiles;

namespace Notes.Features.Lists;

/// <summary>What a valid <c>.listdef.json</c> says: fields of its own, or the directory of the list whose fields it takes. Never both.</summary>
/// <param name="FieldsFrom">As it is written: from the root, or from the directory of the file.</param>
public sealed record WrittenDefinition(ListDefinition? Own, string? FieldsFrom);

/// <summary>What the <c>.listdef.json</c> of a directory says, if it can be used.</summary>
/// <param name="Written">Null if there is none, or it isn't valid.</param>
public sealed record WrittenDefinitionState(WrittenDefinition? Written, IReadOnlyList<string> Errors)
{
    public static WrittenDefinitionState Missing { get; } = new(null, []);
}

/// <summary>The files alone. Which fields a list has, wherever they are from, is up to <see cref="ListDefinitionStore"/>.</summary>
public sealed class WrittenDefinitions(OwnFileStore files, ListDefinitionReader reader, ListTexts texts, ILogger<WrittenDefinitions> logger)
    : OwnFileStates<WrittenDefinitionState>(files, OwnFile.ListDefinition, logger)
{
    protected override WrittenDefinitionState Missing => WrittenDefinitionState.Missing;

    protected override WrittenDefinitionState Unreadable => new(null, [texts.CantBeRead]);

    protected override WrittenDefinitionState Parse(string text, string path)
    {
        ParseResult<WrittenDefinition> read = reader.Read(text);
        if (!read.IsValid)
            logger.LogWarning("{path} is invalid, so its directory is shown as an ordinary one:\n{errors}", path, string.Join('\n', read.Errors));
        return new WrittenDefinitionState(read.Value, read.Errors);
    }
}
