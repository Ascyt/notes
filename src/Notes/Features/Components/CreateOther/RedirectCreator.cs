using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Configuration;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.Preferences;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;
using Notes.Features.Preferences.Users;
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
    FolderConfigStore configs, FolderConfigChanges configChanges, UserPreferencesStore preferences, EntryOptions entryOptions,
    RedirectChecks checks, LimitsConfig limits, CreateOtherTexts texts, PreferencesTexts optionTexts, NameTexts nameTexts, EntryTexts entryTexts)
{
    public async Task<IActionResult> CreateAsync(EntryRequest request)
    {
        ClaimsPrincipal user = request.User;
        if (UserClaims.IdOf(user) is not { } userId)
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

            List<string> problems = [.. new[] { ProblemOfTarget(to, request.VirtualPath),
                ProblemOfShortName(user, directory, sentName, request.VirtualPath, out string shortName) }.OfType<string>()];
            if (problems.Count > 0)
                return Failed(StatusCodes.Status400BadRequest, string.Join("\n", problems));

            Redirect redirect = new(to, Listed: true);
            ObjectResult? refusal = sent.OnlyForMe ? AddToPreferences(userId, request.VirtualPath, shortName, redirect)
                : AddToConfiguration(user, directory, shortName, redirect);
            return refusal is null ? new NoContentResult() : refusal;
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

    /// <summary>Null once it is saved, otherwise why not.</summary>
    private ObjectResult? AddToConfiguration(ClaimsPrincipal user, string directory, string shortName, Redirect redirect)
    {
        // (One that isn't valid closes the directory for most, and nothing can be added to what can't be read)
        if (configs.Get(directory).IsInvalid)
            return Failed(StatusCodes.Status409Conflict, texts.ConfigurationInvalid);
        IReadOnlyDictionary<string, Redirect?> known = configs.Get(directory).Config?.Options.Redirects ?? OptionsBlock.Empty.Redirects;
        if (IsFull(known, shortName))
            return Failed(StatusCodes.Status400BadRequest, TooMany);

        string? text = ConfigText.SetRedirect(configChanges.TextOf(directory), shortName, OptionsJson.TextOf(redirect),
            replaced: known.Keys.FirstOrDefault(name => string.Equals(name, shortName, StringComparison.OrdinalIgnoreCase)));
        // It must hold up as a whole, as nobody but admins would get into the directory otherwise
        if (text is null || !ConfigParser.ParseFolder(text, existingFiles: null).IsValid)
            return Failed(StatusCodes.Status409Conflict, texts.ConfigurationInvalid);
        configChanges.Write(user, directory, text);
        return null;
    }

    /// <summary>Null once it is saved, otherwise why not.</summary>
    private ObjectResult? AddToPreferences(string userId, string virtualDirectory, string shortName, Redirect redirect)
    {
        bool isFull = false;
        IReadOnlyList<string> notSaved = preferences.ChangeEntry(userId, virtualDirectory, block =>
        {
            isFull = IsFull(block.Redirects, shortName);
            // (A null of the same name, which took away one of the configuration, makes room for it)
            return isFull ? block : block with
            {
                Redirects = new Dictionary<string, Redirect?>(block.Redirects, StringComparer.OrdinalIgnoreCase) { [shortName] = redirect }
            };
        });
        return notSaved.Count > 0 ? Failed(StatusCodes.Status409Conflict, string.Join("\n", notSaved))
            : isFull ? Failed(StatusCodes.Status400BadRequest, TooMany) : null;
    }

    private static bool IsFull(IReadOnlyDictionary<string, Redirect?> redirects, string shortName)
        => redirects.Count >= RedirectTargets.MaxPerBlock && !redirects.ContainsKey(shortName);

    private string TooMany => optionTexts.TooManyRedirects(OptionSettings.Redirects, RedirectTargets.MaxPerBlock);

    private static ObjectResult Failed(int statusCode, string message) => new(message) { StatusCode = statusCode };
}
