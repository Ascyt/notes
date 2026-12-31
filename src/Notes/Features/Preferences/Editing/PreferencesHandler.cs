using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.EntryActions;
using Notes.Features.Helpers;
using Notes.Features.Markdown.Titles;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;
using Notes.Features.Preferences.Users;
using Notes.Pages.Preferences;

namespace Notes.Features.Preferences.Editing;

/// <summary>
/// The preferences of an entry (docs/preferences/editing.md): the page (<see cref="CreateView"/>, which the page of the entry shows for
/// <c>?preferences</c>) and saving the user's own block for its path (POST).
/// </summary>
/// <remarks>
/// Only the POST is an action: the GET is another view of the entry, as for the configuration. Anyone who may know of the entry may see it;
/// only a logged-in user saves, and only into their own preferences.
/// </remarks>
public sealed class PreferencesHandler(EntryOptions entryOptions, OptionResolver resolver, UserPreferencesStore store,
    AccessTree tree, MarkdownFileIndex titles, ShownTitles shownTitles, PreferencesTexts texts, PreferencesViewTexts viewTexts, Config config,
    Redirects.RedirectChecks redirectChecks)
    : IEntryPostAction
{
    public const string PreferencesParameter = "preferences";

    /// <summary>The most text the block of one path may have.</summary>
    public const int MaxLength = 64 * 1024;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, IndentSize = 4, NewLine = "\n" };

    public string Parameter => PreferencesParameter;
    public AccessNeeded Needs => AccessNeeded.Known;

    public async Task<PreferencesView> CreateViewAsync(HttpContext context, string virtualPath, string physicalPath)
    {
        bool isDirectory = Directory.Exists(physicalPath);
        string? userId = UserIdOf(context.User);

        // A file that isn't valid counts for nothing, and isn't changed here: what is in it would be lost (the editor of all preferences fixes it)
        string? warning = null;
        string own = "";
        if (userId is not null)
        {
            UserPreferencesState state = store.Get(userId);
            if (state.Preferences is { } preferences)
                own = TextOf(preferences.OptionsOf(virtualPath));
            else
                warning = texts.SavedIsInvalid + "\n" + string.Join("\n", state.Errors);
        }

        OptionsPlace place = isDirectory ? OptionsPlace.Directory : OptionsPlace.File;
        return new PreferencesView
        {
            VirtualPath = virtualPath,
            IsFile = !isDirectory,
            IsLoggedIn = userId is not null,
            Warning = warning,
            AreDisabled = !entryOptions.ArePreferencesEnabled(context.User),
            Options = new PreferencesPageOptions(
                MonacoPath: "",
                IsLoggedIn: userId is not null,
                CanSaveOwn: userId is not null && warning is null,
                OwnContents: own,
                UserSchema: OptionsSchema.Of(place, texts, viewTexts.UserLayer),
                LocalSchema: OptionsSchema.Of(OptionsPlace.Local, texts, viewTexts.LocalLayer),
                EntryPath: "/" + virtualPath,
                Paths: [.. resolver.PathsOf(physicalPath, isDirectory).Select(path => "/" + path)],
                Applies: await AppliesToAsync(context.User, physicalPath, isDirectory))
        };
    }

    /// <summary>Saves the block in the body as the user's own for the entry's path. Answers with it as saved, and with what applies now.</summary>
    public async Task<IActionResult> PostAsync(EntryRequest request)
    {
        HttpContext context = request.Context;
        if (UserIdOf(context.User) is not { } userId)
            return Failed(StatusCodes.Status403Forbidden, viewTexts.NotLoggedIn);

        string? sent;
        try
        {
            sent = await BodyText.ReadAsync(context.Request.Body, MaxLength);
        }
        catch (DecoderFallbackException)
        {
            return Failed(StatusCodes.Status400BadRequest, texts.NotUtf8);
        }
        if (sent is null)
            return Failed(StatusCodes.Status413PayloadTooLarge, texts.TooLong);

        // Checked completely before anything is written
        bool isDirectory = Directory.Exists(request.PhysicalPath);
        List<string> errors = [];
        OptionsBlock? block = null;
        using (JsonDocument? document = StrictJson.Open(sent, MaxLength, texts, errors))
        {
            if (document is not null)
                block = OptionsParser.Parse(document.RootElement, "", isDirectory ? OptionsPlace.Directory : OptionsPlace.File, texts, errors,
                    config.Limits.MaxPathBytes);
        }
        if (block is null || errors.Count > 0)
            return Failed(StatusCodes.Status400BadRequest, string.Join("\n", errors));
        if (redirectChecks.ProblemsOf(block, request.VirtualPath, "") is { Count: > 0 } redirectProblems)
            return Failed(StatusCodes.Status400BadRequest, string.Join("\n", redirectProblems));

        if (store.SetEntry(userId, request.VirtualPath, block) is { Count: > 0 } notSaved)
            return Failed(StatusCodes.Status409Conflict, string.Join("\n", notSaved));

        return new JsonResult(new { text = TextOf(block), applies = await AppliesToAsync(context.User, request.PhysicalPath, isDirectory) });
    }

    /// <summary>Every option as it applies to the entry for the user, as the server decides it.</summary>
    private async Task<AppliedOptions> AppliesToAsync(ClaimsPrincipal user, string physicalPath, bool isDirectory)
    {
        ResolvedOptions resolved = entryOptions.For(user, physicalPath, isDirectory);
        // Which directory's configuration sets a value is about how the site is set up: for admins only
        bool isAdmin = tree.CanManageConfiguration(user);
        // A title is what is in the file: only for those who may read it, as the listing has it
        string? title = !isDirectory && tree.CanOpen(user, physicalPath) ? await shownTitles.OfAsync(physicalPath, titles.TitleOf(physicalPath), user) : null;

        List<AppliedSetting> settings = [];
        foreach (OptionSetting setting in OptionSettings.All)
        {
            ResolvedSetting applied = resolved[setting.Name];
            settings.Add(new AppliedSetting(
                Name: setting.Name,
                Description: texts.Description(setting.Name),
                ParentDescription: setting.Parent is { } parent ? texts.Description(parent) : null,
                Values: texts.Values(setting.Name),
                Value: applied.Value?.DeepClone(),
                Inferred: applied.Automatic && setting.Name == OptionSettings.Title && title is not null ? JsonValue.Create(title) : null,
                Source: applied.Source.ToString().ToLowerInvariant(),
                Automatic: applied.Automatic,
                ConfigDirectory: isAdmin && applied.ConfigDirectory is { } directory ? "/" + directory : null,
                Locally: setting.Locally,
                EntryOnly: setting.Kind == OptionKind.EntryOnly,
                Implemented: setting.IsImplemented,
                Default: setting.Default?.DeepClone(),
                Type: setting.TypeName,
                Choices: setting.Choices,
                Min: setting.Min,
                Max: setting.Max,
                Step: setting.Step));
        }

        // The short names are about what is in a directory: a file has none
        List<AppliedRedirect>? redirects = isDirectory
            ? [.. RedirectsToldTo(user, physicalPath, isAdmin)
                .OrderBy(redirect => redirect.ShortName, StringComparer.OrdinalIgnoreCase)
                .Select(redirect => new AppliedRedirect(redirect.ShortName, redirect.Redirect.To, redirect.Redirect.Title, redirect.Redirect.Listed,
                    redirect.Redirect.Pinned, redirect.Source.ToString().ToLowerInvariant()))]
            : null;
        // (Said whether any are left out or not: otherwise it would tell that there are some)
        string redirectsDescription = texts.Description(OptionSettings.Redirects) + (isAdmin ? "" : " " + viewTexts.UnlistedRedirectsLeftOut);
        return new AppliedOptions(settings, redirects, redirectsDescription, texts.Values(OptionSettings.Redirects),
            OptionSettings.RedirectsImplemented, texts.NotImplementedYet);
    }

    /// <summary>
    /// The redirects of the directory that the user is told of (docs/preferences/redirects.md, What a redirect tells): their own, and of the
    /// configuration's only the listed ones, if they may see the listing. Admins are told of all.
    /// </summary>
    private IEnumerable<ResolvedRedirect> RedirectsToldTo(ClaimsPrincipal user, string physicalDirectory, bool isAdmin)
    {
        IEnumerable<ResolvedRedirect> redirects = entryOptions.RedirectsOf(user, physicalDirectory).Values;
        if (isAdmin)
            return redirects;

        bool seesListing = tree.CanOpen(user, physicalDirectory);
        return redirects.Where(redirect => redirect.Source == OptionSource.User || (redirect.Redirect.Listed && seesListing));
    }

    /// <summary>A block as the editor shows it: <c>inherit</c> where it is set, then the options.</summary>
    private static string TextOf(OptionsBlock? block)
    {
        JsonObject json = block is null ? [] : OptionsJson.ToJson(block);
        return json.Count == 0 ? "{}" : json.ToJsonString(Indented);
    }

    private static string? UserIdOf(ClaimsPrincipal user) => user.FindFirst(UserClaims.UserId)?.Value;

    private static ObjectResult Failed(int statusCode, string message) => new(message) { StatusCode = statusCode };
}
