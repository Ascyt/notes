using System.Text;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;

namespace Notes.Features.Configuration;

/// <summary>
/// What saving the configuration of an entry (<see cref="ConfigHandler"/>) and saving its permissions
/// (<see cref="Permissions.PermsHandler"/>) have in common: reading what was sent, and holding the lock while it is checked and written.
/// </summary>
public sealed class SettingsSaving(FolderConfigStore store, EntryLocks entryLocks, ConfigTexts texts, EntryTexts entryTexts,
    ILogger<SettingsSaving> logger)
{
    /// <param name="saveFolder">Saves the text for the folder at the path of the request.</param>
    /// <param name="saveFile">Saves the text for the file there (its entry without the name).</param>
    /// <param name="alsoLocked">Other directories (physical) that saving that of a folder changes something in.</param>
    public async Task<IActionResult> SaveAsync(EntryRequest request, Func<string, Task<IActionResult>> saveFolder, Func<string, IActionResult> saveFile,
        Func<IEnumerable<string>>? alsoLocked = null)
    {
        string physicalPath = request.PhysicalPath;
        (string? text, IActionResult? refusal) = await ReadAsync(request);
        if (text is null)
            return refusal!;

        // Entries are added and removed as files come and go, so what is read here and written back must not be changed in between. A folder's
        // decides for all that is below it (and may make it an archived folder): all of it; a file's is its entry in its folder's
        // configuration, whose path stands for its permissions too
        string[] locked = Directory.Exists(physicalPath)
            ? [physicalPath, .. alsoLocked?.Invoke() ?? []]
            : [physicalPath, store.ConfigPathOf(Path.GetDirectoryName(physicalPath)!)];
        using (await entryLocks.EnterOrRefuseAsync(locked))
        {
            try
            {
                if (Directory.Exists(physicalPath))
                    return await saveFolder(text);
                if (File.Exists(physicalPath))
                    return saveFile(text);

                return new NotFoundObjectResult(entryTexts.PathNotFound);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogError(e, "Could not save the settings for {path}", physicalPath);
                return Failed(StatusCodes.Status500InternalServerError, texts.CantBeWritten);
            }
        }
    }

    /// <summary>The text that was sent, or the answer that refuses it.</summary>
    public async Task<(string? Text, IActionResult? Refusal)> ReadAsync(EntryRequest request)
    {
        try
        {
            // The editor's lines end the way the browser's platform does. The file always has the same, so the entries that are added to it fit in.
            return await BodyText.ReadAsync(request.Request.Body, ConfigParser.MaxLength) is { } sent
                ? (sent.ReplaceLineEndings("\n"), null)
                : (null, Failed(StatusCodes.Status413PayloadTooLarge, texts.TooLong));
        }
        catch (DecoderFallbackException)
        {
            return (null, Failed(StatusCodes.Status400BadRequest, texts.NotUtf8));
        }
    }

    public static ContentResult Saved(string text)
        => new() { Content = text, ContentType = "text/plain; charset=utf-8" };

    public static ObjectResult Failed(int statusCode, string message)
        => new(message) { StatusCode = statusCode };
}
