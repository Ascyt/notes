using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Configuration;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.History;

namespace Notes.Features.OwnFiles;

/// <summary>
/// Saves and deletes one of the app's own files for a user, which the history then knows. Whether the user may do it, and whether the text is
/// valid, is checked before.
/// </summary>
public sealed class OwnFileChanges(OwnFileStore files, HistoryService history, EntryLocks entryLocks, ConfigTexts texts,
    ILogger<OwnFileChanges> logger)
{
    /// <summary>For whoever holds the lock of the directory already, as within <see cref="SettingsSaving.SaveAsync"/>.</summary>
    public void Save(ClaimsPrincipal user, string physicalDirectory, OwnFile file, string text)
    {
        string path = files.PathOf(physicalDirectory, file);
        history.BeforeChange(user, [path], text);
        files.Write(physicalDirectory, file, text);
        history.AfterChange(user, [path], HistoryChangeKind.Save);
    }

    /// <summary>Deletes the file of the directory at the path of the request, and answers it.</summary>
    /// <param name="noneThere">What is answered (with a 404) if there is none.</param>
    public async Task<IActionResult> DeleteAsync(EntryRequest request, OwnFile file, string noneThere)
    {
        string directory = request.PhysicalPath;
        using (await entryLocks.EnterOrRefuseAsync(directory))
        {
            string path = files.PathOf(directory, file);
            if (!File.Exists(path))
                return new NotFoundObjectResult(noneThere);
            try
            {
                history.BeforeChange(request.User, [path]);
                files.Delete(directory, file);
                history.AfterChange(request.User, [path], HistoryChangeKind.Change);
                return new NoContentResult();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogError(e, "Could not delete {path}", path);
                return SettingsSaving.Failed(StatusCodes.Status500InternalServerError, texts.CantBeWritten);
            }
        }
    }
}
