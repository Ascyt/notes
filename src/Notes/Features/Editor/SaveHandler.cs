using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.History;
using Notes.Features.Live;
using Notes.Features.Live.Tabs;

namespace Notes.Features.Editor;

/// <summary>
/// Answers the editor's save: a POST whose body is the new contents of the file. Needs write access to the file. The body is read first, as
/// the client may send it slowly; <see cref="FileContentsWriter"/> then checks again and writes it. The save names the version of the text it
/// was made on (<see cref="FileVersions.Header"/>): if the file is at another one by then, someone else saved it meanwhile, and it is refused
/// (412) rather than overwriting that. One that names none (a script, a page from before this check) is written as it is, and logged. A file
/// that is edited live (<see cref="Live.LiveDocuments"/>) takes the save as one more change of it instead, which its pages get at once.
/// </summary>
public sealed class SaveHandler(Config config, AccessTree tree, FileContentsWriter writer, Live.LiveDocuments liveDocuments, OpenTabs openTabs,
    EditorTexts texts, EntryTexts entryTexts, ILogger<SaveHandler> logger)
    : IEntryPostAction
{
    /// <summary>Refuses what isn't UTF-8 instead of replacing it with U+FFFD.</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>The POST of the file itself, without a parameter.</summary>
    public string? Parameter => null;
    public AccessNeeded Needs => AccessNeeded.Known;

    public async Task<IActionResult> PostAsync(EntryRequest request)
    {
        (ClaimsPrincipal user, string physicalPath, Stream body) = (request.User, request.PhysicalPath, request.Request.Body);
        // Asked before the body is read, so that it isn't read in vain (and again below, where it counts)
        if (!File.Exists(physicalPath))
            return new NotFoundObjectResult(entryTexts.FileNotFound);
        if (!tree.GetAccess(user, physicalPath).CanWrite)
            return Forbidden();

        byte[]? bytes = await TextFiles.ReadAtMostAsync(body, config.Limits.MaxTextBytes);
        if (bytes is null)
            return new ObjectResult(texts.TooLongToSave(ByteSizes.Format(config.Limits.MaxTextBytes))) { StatusCode = StatusCodes.Status413PayloadTooLarge };
        if (DecodeOrNull(bytes) is not { } contents)
            return new BadRequestObjectResult(texts.NotUtf8);

        uint? version = FileVersions.OfRequest(request.Request);
        if (version is null)
            logger.LogInformation("A save of {path} names no version it was made on: it is written without checking for changes made meanwhile",
                request.VirtualPath);

        // (The tab that saved it changed something, for the list of open tabs)
        Guid? page = LiveConnection.PageOf(request.Request);
        switch (await liveDocuments.TakeSaveAsync(physicalPath, contents, user, version))
        {
            case Live.LiveSaveOutcome.Taken:
                openTabs.RecordChange(user, page);
                return new OkResult();
            case Live.LiveSaveOutcome.Changed:
                return Changed();
        }

        Func<Task<bool>>? isAtVersion = version is { } expected
            ? async () => await FileVersions.OfFileAsync(physicalPath, config.Limits.MaxTextBytes) == expected
            : null;
        FileWriteOutcome outcome = await writer.WriteAsync(physicalPath, bytes, contents, [user], () => tree.GetAccess(user, physicalPath).CanWrite,
            isAtVersion);
        if (outcome == FileWriteOutcome.Written)
            openTabs.RecordChange(user, page);
        return outcome switch
        {
            FileWriteOutcome.Written => new OkResult(),
            FileWriteOutcome.Gone => new NotFoundObjectResult(texts.GoneWhileSaving),
            FileWriteOutcome.Forbidden => Forbidden(),
            FileWriteOutcome.Changed => Changed(),
            _ => new ConflictObjectResult(texts.InUse)
        };
    }

    /// <summary>The file is no longer at the version the save was made on (the page says so with a link to the current state).</summary>
    private ObjectResult Changed()
        => new(texts.ChangedMeanwhile) { StatusCode = StatusCodes.Status412PreconditionFailed };

    private ObjectResult Forbidden()
        => new(texts.CantChange) { StatusCode = StatusCodes.Status403Forbidden };

    /// <summary>The bytes as UTF-8 text, or null if they aren't valid UTF-8.</summary>
    public static string? DecodeOrNull(byte[] bytes)
    {
        try
        {
            return StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }
}
