using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Components.OptionChanges;
using Notes.Features.Configuration;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.Preferences;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;
using Notes.Features.Redirects;
using Notes.Features.ZippedFolders;

namespace Notes.Features.Components.CreateOther;

/// <summary>Body of <c>?create=redirect</c>.</summary>
public sealed record NewRedirectRequest([property: JsonRequired] string? ShortName, [property: JsonRequired] string? To,
    [property: JsonRequired] bool OnlyForMe);

/// <summary>
/// Adds a listed redirect to a directory (docs/preferences/redirects.md, Without writing JSON): to the <c>options</c> of its configuration, for
/// everyone, or to the user's own preferences.
/// </summary>
public sealed class RedirectCreator(AccessTree tree, EntryLocks entryLocks, NewEntryLocks newEntryLocks, ArchivedFolders archives,
    FolderConfigStore configs, OptionWriter writer, EntryOptions entryOptions,
    RedirectChecks checks, LimitsConfig limits, CreateOtherTexts texts, PreferencesTexts optionTexts, NameTexts nameTexts, EntryTexts entryTexts)
{
    public async Task<IActionResult> CreateAsync(EntryRequest request)
    {
        ClaimsPrincipal user = request.User;
        if (UserClaims.IdOf(user) is null)
            return Failed(StatusCodes.Status403Forbidden, texts.LoginRequired);
        if (await request.ReadJsonAsync<NewRedirectRequest>() is not { ShortName: { } sentName, To: { } to } sent)
            return Failed(StatusCodes.Status400BadRequest, entryTexts.InvalidRequest);

        // As for a new entry, so that no entry gets the name meanwhile
        using (await entryLocks.EnterOrRefuseAsync(newEntryLocks.PathFor(request.PhysicalPath)))
        {
            string directory = archives.WhereItIsNow(request.PhysicalPath);
            if (!Directory.Exists(directory))
                return Failed(StatusCodes.Status404NotFound, entryTexts.DirectoryNotFound);
            // Which names are taken in it is told
            if (!tree.CanOpen(user, directory))
                return Failed(StatusCodes.Status403Forbidden, entryTexts.NoReadAccessToDirectory);
            if (!sent.OnlyForMe && tree.GetConfigAccess(user, directory) != ConfigAccess.ReadAndWrite)
                return Failed(StatusCodes.Status403Forbidden, texts.OnlyForMeReason);
            if (sent.OnlyForMe && entryOptions.WhyNotSavedForUser(user) is { } notForUser)
                return Failed(StatusCodes.Status409Conflict, notForUser);

            List<string> problems = [.. new[] { ProblemOfTarget(to, request.VirtualPath),
                ProblemOfShortName(user, directory, sentName, request.VirtualPath, out string shortName) }.OfType<string>()];
            if (problems.Count > 0)
                return Failed(StatusCodes.Status400BadRequest, string.Join("\n", problems));

            Redirect redirect = new(to, Listed: true);
            if (OptionEdit.HasNoRoomFor(sent.OnlyForMe ? entryOptions.PreferencesOf(user)?.OptionsOf(request.VirtualPath)
                    : configs.Get(directory).Config?.Options, [shortName]))
                return Failed(StatusCodes.Status400BadRequest, optionTexts.TooManyRedirects(OptionSettings.Redirects, RedirectTargets.MaxPerBlock));

            OptionEdit edit = writer.NewEdit();
            if (sent.OnlyForMe)
                edit.SetOwnRedirect(request.VirtualPath, shortName, redirect);
            else if (!edit.AddRedirect(directory, shortName, redirect))
                return Failed(StatusCodes.Status409Conflict, texts.ConfigurationInvalid);
            return writer.Write(user, edit, texts.ConfigurationInvalid).Problem is { } notSaved
                ? Failed(StatusCodes.Status409Conflict, notSaved) : new NoContentResult();
        }
    }

    private string? ProblemOfTarget(string to, string virtualDirectory)
    {
        if (RedirectTargets.KindOf(to, limits.MaxPathBytes) is not null)
            return checks.ProblemOfTarget(to, virtualDirectory, texts.Target);
        // (Only too long, or no target at all)
        return RedirectTargets.KindOf(to) is RedirectTargetKind.FromRoot or RedirectTargetKind.FromDirectory
            ? optionTexts.TargetPathTooLong(texts.Target)
            : optionTexts.NotARedirectTarget(texts.Target, RedirectTargets.MaxExternalLength);
    }

    /// <param name="shortName">As it is stored, like the name of a new entry.</param>
    private string? ProblemOfShortName(ClaimsPrincipal user, string directory, string sent, string virtualDirectory, out string shortName)
        => NewNames.Check(sent, out shortName) is { } problem ? nameTexts.Problem(problem)
            : entryOptions.IsShortNameIn(user, directory, shortName) ? texts.ShortNameTaken(shortName)
            : checks.ProblemOfShortName(shortName, virtualDirectory, texts.ShortName);

    private static ObjectResult Failed(int statusCode, string message) => new(message) { StatusCode = statusCode };
}
